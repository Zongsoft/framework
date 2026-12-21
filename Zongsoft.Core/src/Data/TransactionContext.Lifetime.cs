/*
 *   _____                                ______
 *  /_   /  ____  ____  ____  _________  / __/ /_
 *    / /  / __ \/ __ \/ __ \/ ___/ __ \/ /_/ __/
 *   / /__/ /_/ / / / / /_/ /\_ \/ /_/ / __/ /_
 *  /____/\____/_/ /_/\__  /____/\____/_/  \__/
 *                   /____/
 *
 * Authors:
 *   钟峰(Popeye Zhong) <zongsoft@qq.com>
 *
 * Copyright (c) Zongsoft Studio. All rights reserved.
 *
 * Licensed under the MIT License (see LICENSE).
 */

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Common;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Data;

partial class TransactionContext
{
	#region 终结状态机
	private enum State : byte
	{
		Active,
		Completing,
		Completed,
	}

	private enum Signal : byte
	{
		Commit,
		Rollback,
		Dispose,
		Publish,
	}

	// Status 在通知之前确定，Completion 在报告之前形成，只有共享任务完成才允许父范围提交。
	private State GetState() => _completion switch
	{
		null => State.Active,
		{ Task.IsCompleted: false } => State.Completing,
		_ => State.Completed,
	};

	// 在登记锁内转换。首次请求与发布改变状态，预取消或重复请求保持当前状态。
	private bool Transition(Signal signal, Exception error = null, CancellationToken cancellation = default)
	{
		switch(this.GetState())
		{
			case State.Active when signal is Signal.Commit or Signal.Rollback or Signal.Dispose:
				if(signal == Signal.Commit)
				{
					if(cancellation.IsCancellationRequested)
						return false;

					if(_descendants != 0)
						throw new InvalidOperationException(Properties.Resources.Transaction_ActiveChildren_Message);

					if(this.Parent != null && !this.Parent.IsActive())
						throw new InvalidOperationException(Properties.Resources.Transaction_Inactive_Message);
				}
				else if(this.Parent != null && !this.Root.IsCompletionRequested)
					this.Root._rollbackOnly = 1;

				_completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
				return true;
			case State.Completing when signal == Signal.Publish:
				// 归还计数与唤醒等待者必须对父事务的提交检查同时可见。
				for(var ancestor = this.Parent; ancestor != null; ancestor = ancestor.Parent)
					ancestor._descendants--;

				if(error == null)
					_completion.TrySetResult(_result);
				else
					_completion.TrySetException(error);

				return true;
			case State.Completing or State.Completed when signal is Signal.Commit or Signal.Rollback or Signal.Dispose:
				return false;
			default:
				throw new InvalidOperationException();
		}
	}
	#endregion

	#region 终结执行
	// 保持同步入口，确保处置在调用方的环境中退出当前事务。
	private Task<TransactionCompletion> RequestAsync(Signal signal, Exception exception = null, CancellationToken cancellation = default)
	{
		bool rollbackOnly;

		lock(_enlistments)
		{
			if(_termination.IsEntered)
				return Task.FromException<TransactionCompletion>(new InvalidOperationException(Properties.Resources.Transaction_SelfWait_Message));

			if(signal == Signal.Dispose)
				this.Exit();

			// 只有首次提交预取消时没有可复用的任务。
			if(!this.Transition(signal, cancellation: cancellation))
				return _completion?.Task ?? Task.FromCanceled<TransactionCompletion>(cancellation);

			rollbackOnly = this.IsRollbackOnly;
		}

		_ = this.CompleteCoreAsync(signal, exception, rollbackOnly);
		return _completion.Task;
	}

	// 显式调用检查自己的请求。处置只等待共享任务，不重新传播操作异常。
	private async Task<TransactionCompletion> CompleteAsync(Signal signal, Exception exception, CancellationToken cancellation)
	{
		var result = await this.RequestAsync(signal, exception, cancellation).ConfigureAwait(false);
		result.Error?.Throw();

		var phase = signal == Signal.Commit ? EnlistmentPhase.Commit : EnlistmentPhase.Rollback;
		if(phase != result.RequestedPhase)
			throw result.Conflict(phase);

		return result;
	}

	private async Task CompleteCoreAsync(Signal signal, Exception exception, bool rollbackOnly)
	{
		Exception error = null;

		try
		{
			// 只有事务自身的终结流程才重新绑定环境事务。
			_current.Value = this;
			//子范围的回调不能等待根条件，但仍允许它发起根回滚。
			using var scope = this.Parent == null ? _termination.Enter() : Scoper.Enter(_termination, this.Root._notifications);

			var requested = signal == Signal.Commit ? EnlistmentPhase.Commit : EnlistmentPhase.Rollback;
			var effective = this.Parent == null && rollbackOnly ? EnlistmentPhase.Rollback : requested;
			List<TransactionFailure> failures = null;

			// 根接受决议后登记入口已关闭，只有该终结流程消费队列。子范围只执行自身通知。
			var count = this.Parent == null ? _enlistments.Count : 0;
			var results = count == 0 ? [] : new EnlistmentResult[count];

			for(int i = 0; i < results.Length; i++)
			{
				var result = results[i] = await this.InvokeAsync(_enlistments.Dequeue(), effective).ConfigureAwait(false);

				foreach(var failure in result.Failures)
					(failures ??= []).Add(new(failure.Kind, failure.Exception, failure.Source ?? result.Source, i));

				// 已提前处置的会话可能已经完成相反的决议，必须保留其实际结果。
				var phase = result.Phase == EnlistmentPhase.Abort ? EnlistmentPhase.Rollback : result.Phase;

				if(phase != effective || (result.Status.HasValue && result.Status != ToStatus(effective) && !result.Failures.Any(failure => failure.IsPrimary)))
					(failures ??= []).Add(DecisionFailure(effective, result.Status ?? TransactionStatus.Undetermined, result.Source, i));
			}

			_status = GetStatus(effective, results);

			if(requested != effective)
				(failures ??= []).Add(DecisionFailure(requested, _status));

			this.OnFinalized();
			failures = await this.NotifyAsync(failures).ConfigureAwait(false);

			_result = new(this, requested, effective, rollbackOnly, exception, results, failures);

			if(_result.HasFailures)
				await this.ReportAsync(_result, signal == Signal.Dispose).ConfigureAwait(false);
		}
		catch(Exception failure)
		{
			// 协调器自身异常也必须唤醒条件等待者和所有终结等待者。
			if(_status == TransactionStatus.Active)
			{
				_status = TransactionStatus.Undetermined;
				this.OnFinalized();
			}

			error = failure;
		}

		lock(_enlistments)
			this.Transition(Signal.Publish, error);
	}

	private async ValueTask<EnlistmentResult> InvokeAsync(IEnlistment enlistment, EnlistmentPhase phase)
	{
		try
		{
			return await enlistment.OnEnlistAsync(new(this.Transaction, phase), CancellationToken.None).ConfigureAwait(false) ??
				throw new InvalidOperationException(Properties.Resources.Transaction_InvalidResult_Message);
		}
		catch(Exception exception)
		{
			var kind = phase == EnlistmentPhase.Commit ? TransactionFailureKind.Commit : TransactionFailureKind.Rollback;
			return new(phase, TransactionStatus.Undetermined, enlistment.GetType().FullName, [new(kind, exception)]);
		}
	}

	private async ValueTask<List<TransactionFailure>> NotifyAsync(List<TransactionFailure> failures)
	{
		var handlers = this.Completed?.GetInvocationList();

		if(handlers == null)
			return failures;

		for(int i = 0; i < handlers.Length; i++)
		{
			var handler = (Func<object, EventArgs, CancellationToken, ValueTask>)handlers[i];

			try
			{
				await handler(this, EventArgs.Empty, CancellationToken.None).ConfigureAwait(false);
			}
			catch(Exception exception)
			{
				(failures ??= []).Add(new(TransactionFailureKind.Notification, exception, handler.Method.Name, i));
			}
		}

		return failures;
	}
	#endregion

	#region 结果判定
	private static TransactionFailure DecisionFailure(EnlistmentPhase phase, TransactionStatus status, string source = null, int? index = null) =>
		new(TransactionFailureKind.Decision, new DataException(string.Format(Properties.Resources.Transaction_Decision_Message, phase, status)), source, index: index);

	private static TransactionStatus ToStatus(EnlistmentPhase phase) =>
		phase == EnlistmentPhase.Commit ? TransactionStatus.Committed : TransactionStatus.Aborted;

	private static TransactionStatus GetStatus(EnlistmentPhase phase, EnlistmentResult[] results)
	{
		bool committed = false, aborted = false, unknown = false, conflict = false;

		foreach(var result in results)
		{
			switch(result.Status)
			{
				case TransactionStatus.Partial:
					return TransactionStatus.Partial;
				case TransactionStatus.Committed:
					committed = true;
					break;
				case TransactionStatus.Aborted:
					aborted = true;
					break;
				case TransactionStatus.Undetermined:
					unknown = true;
					break;
				case null:
					conflict |= (result.Phase == EnlistmentPhase.Commit) != (phase == EnlistmentPhase.Commit) ||
						result.Failures.Any(failure => failure.IsPrimary);
					break;
			}
		}

		if(committed && aborted)
			return TransactionStatus.Partial;

		if(unknown)
			return TransactionStatus.Undetermined;

		if(committed)
			return TransactionStatus.Committed;

		if(aborted)
			return TransactionStatus.Aborted;

		// 空参与者没有实际事务，决议冲突仅在没有实际结果时影响逻辑状态。
		return conflict ? TransactionStatus.Undetermined : ToStatus(phase);
	}
	#endregion
}
