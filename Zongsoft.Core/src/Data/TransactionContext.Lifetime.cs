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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Transactions;

namespace Zongsoft.Data;

partial class TransactionContext
{
	#region 事务通知
	private List<Func<ValueTask>> _committed;
	private List<Func<ValueTask>> _rollbacked;
	private List<Func<TransactionStatus, ValueTask>> _completed;

	internal void OnCommitted(Func<ValueTask> callback) => this.Register(ref this.Root._committed, callback);
	internal void OnRollbacked(Func<ValueTask> callback) => this.Register(ref this.Root._rollbacked, callback);
	internal void OnCompleted(Func<TransactionStatus, ValueTask> callback) => this.Register(ref this.Root._completed, callback);

	private void Register<T>(ref List<T> callbacks, T callback) where T : Delegate
	{
		ArgumentNullException.ThrowIfNull(callback);

		lock(_gate)
		{
			this.EnsureActive();
			(callbacks ??= []).Add(callback);
		}
	}

	private async ValueTask NotifyAsync()
	{
		// 决议已关闭登记，直接倒序执行回滚补偿。
		var callbacks = _status switch
		{
			TransactionStatus.Committed => _committed,
			TransactionStatus.Aborted => _rollbacked,
			_ => null,
		};

		if(callbacks != null)
		{
			if(_status == TransactionStatus.Aborted)
				callbacks.Reverse();

			foreach(var callback in callbacks)
			{
				try { await callback().ConfigureAwait(false); }
				catch(Exception error) { await this.ReportAsync(error, callback.Method.Name).ConfigureAwait(false); }
			}
		}

		if(_completed != null)
		{
			foreach(var callback in _completed)
			{
				try { await callback(_status).ConfigureAwait(false); }
				catch(Exception error) { await this.ReportAsync(error, callback.Method.Name).ConfigureAwait(false); }
			}
		}
	}
	#endregion

	#region 终结入口
	internal Task CommitAsync(CancellationToken cancellation) => this.Request(true, false, null, cancellation);
	internal Task RollbackAsync(Exception reason = null) => this.Request(false, false, reason, default);
	internal ValueTask DisposeAsync() => new(this.Request(false, true, null, default));

	// 在调用方的执行上下文中接受决议并恢复环境。此入口不能改成异步方法。
	private Task Request(bool commit, bool disposing, Exception reason, CancellationToken cancellation)
	{
		TaskCompletionSource completion;

		lock(_gate)
		{
			// 必须在退出环境之前拒绝反向等待，避免驱动回调绕过正在终结的根事务。
			if(this.Parent == null && !this.IsCompleted && _termination.IsEntered)
				return Task.FromException(new InvalidOperationException(Properties.Resources.Transaction_SelfWait_Message));

			if(_completion != null)
			{
				this.Exit();

				if(disposing)
					return _completion.IsCompletedSuccessfully ? _completion : ObserveAsync(_completion);

				return _commit == commit ? _completion : Task.FromException(this.Conflict(commit));
			}

			if(commit && cancellation.IsCancellationRequested)
				return Task.FromCanceled(cancellation);

			if(!disposing && (_children?.Count > 0 || _activities > 0))
				return Task.FromException(new InvalidOperationException(Properties.Resources.Transaction_ActiveChildren_Message));

			if(this.Parent != null)
			{
				this.Parent._children.Remove(this);

				if(!commit)
					this.Root._rollbackOnly = true;

				this.EndScope(commit);
				this.Exit();
				return _completion;
			}

			_commit = commit;
			completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
			_completion = completion.Task;

			if(disposing)
				this.InvalidateChildren();

			this.Exit();
		}

		_ = this.FinishAsync(completion, disposing, reason);
		return completion.Task;
	}

	// 子范围没有独立的数据库操作和通知。
	private void EndScope(bool commit)
	{
		_commit = commit;
		_status = commit ? TransactionStatus.Committed : TransactionStatus.Aborted;
		_completion = Task.CompletedTask;

		if(!commit)
			this.InvalidateChildren();
	}

	private void InvalidateChildren()
	{
		if(_children == null)
			return;

		foreach(var child in _children)
			child.EndScope(false);

		_children.Clear();
	}

	private static async Task ObserveAsync(Task task)
	{
		// 显式终结的故障只由请求者接收，处置不重复抛出。
		await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}
	#endregion

	#region 根事务终结
	private async Task FinishAsync(TaskCompletionSource completion, bool disposing, Exception reason)
	{
		using var scope = _termination.Enter();
		var commit = _commit && !_rollbackOnly;
		EnlistmentResult result;

		try
		{
			// 在提供程序终结期间保留已封闭的环境，防止回调误用独立连接。
			_current.Value = this;

			if(_session == null)
				result = new(commit ? TransactionStatus.Committed : TransactionStatus.Aborted);
			else
				result = commit ? await _session.CommitAsync().ConfigureAwait(false) : await _session.RollbackAsync().ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			result = new(TransactionStatus.Undetermined, exception);
		}

		_current.Value = null;

		// 首次捕获和发布结果使用同一把锁，通知回调在锁外执行。
		lock(_gate)
		{
			_status = result.Status is TransactionStatus.Committed or TransactionStatus.Aborted ? result.Status : TransactionStatus.Undetermined;
			_decision?.SetResult(_status == TransactionStatus.Committed);
			_decision = null;
		}

		var error = result.Exception;

		if(error is OperationCanceledException)
			error = new TransactionException(_status, Properties.Resources.Transaction_InvalidResult_Message, error);

		if(error == null && _status != (_commit ? TransactionStatus.Committed : TransactionStatus.Aborted))
			error = this.Conflict(_commit);

		if(error != null && reason != null && !ReferenceEquals(reason, error))
			error = new AggregateException(reason, error);

		await this.NotifyAsync().ConfigureAwait(false);
		_session = null;
		_committed = _rollbacked = null;
		_completed = null;

		if(error != null && disposing)
			await this.ReportAsync(error, nameof(IEnlistment.RollbackAsync)).ConfigureAwait(false);

		if(error == null || disposing)
			completion.SetResult();
		else
			completion.SetException(error);
	}

	private TransactionException Conflict(bool commit) => new(_status, string.Format(
		Properties.Resources.Transaction_Decision_Message, commit ? "Commit" : "Rollback", _status));

	private async ValueTask ReportAsync(Exception error, string source)
	{
		try
		{
			var message = string.Format(Properties.Resources.Transaction_Failures_Message, this.Identifier, this.Status, 1);
			var data = new { this.Identifier, this.Status, this.IsRollbackOnly, Source = source };
			await Diagnostics.Logging.GetLogging("Zongsoft.Data.Transactions").ErrorAsync(message, error, data, CancellationToken.None).ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			try { System.Diagnostics.Trace.TraceError("Transaction {0}: {1}", this.Identifier, exception.GetType().FullName); }
			catch { }
		}
	}
	#endregion
}
