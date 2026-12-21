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
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

using Zongsoft.Data.Transactions;

namespace Zongsoft.Data.Common;

partial class DataSession
{
	#region 枚举定义
	private enum State : byte
	{
		Active,
		Draining,
		Completing,
		Completed,
	}

	private enum Signal : byte
	{
		None,
		Commit,
		Rollback,
		Dispose,
		Release,
		Publish,
	}

	internal enum LeaseKind
	{
		External,
		Owned,
		Session,
		SessionReader,
		Native,
		Import,
	}
	#endregion

	#region 成员字段
	private TaskCompletionSource _drained;
	private ExceptionDispatchInfo _error;
	private int _reading;
	private int _activities;
	private volatile Signal _completion;
	private readonly object _synchrolock;
	private readonly TaskCompletionSource<EnlistmentResult> _completionSource;
	private volatile EnlistmentResult _result;
	#endregion

	#region 会话状态
	private static EnlistmentPhase GetPhase(Signal signal) => signal == Signal.Commit ? EnlistmentPhase.Commit : EnlistmentPhase.Rollback;

	private bool IsAmbientClosing()
	{
		if(_ambient == null)
			return false;

		var current = TransactionContext.Current;
		return DataAccessContextUtility.IsClosing(_ambient) ||
			(!ReferenceEquals(current, _ambient) && ReferenceEquals(current?.Root, _ambient.Root) && DataAccessContextUtility.IsClosing(current));
	}

	// 仅在会话锁内判断。最后一个共享活动归还后等待信号仍可能存在，以活动数为准。
	private State GetState()
	{
		if(!this.IsCompletionRequested)
			return State.Active;

		if(_activities != 0)
			return State.Draining;

		return this.IsCompleted ? State.Completed : State.Completing;
	}

	// 仅在会话锁内转换。返回 true 表示状态改变，调用方在锁外启动终结、唤醒等待者或报告故障。
	private bool Transition(Signal signal, EnlistmentResult result = null, CancellationToken cancellation = default)
	{
		switch(this.GetState())
		{
			case State.Active when signal == Signal.Release:
				_activities--;
				return false;
			case State.Active when signal is Signal.Commit or Signal.Rollback or Signal.Dispose:
				if(signal == Signal.Commit)
					cancellation.ThrowIfCancellationRequested();

				// 有活动时进入 Draining，否则直接进入 Completing。
				if(_activities != 0)
					_drained = new(TaskCreationOptions.RunContinuationsAsynchronously);

				_completion = signal;
				return true;
			case State.Draining when signal == Signal.Release:
				// 只有最后一个活动能从 Draining 进入 Completing。
				return --_activities == 0;
			case State.Completing when signal == Signal.Publish:
				_result = result;
				return true;
			case State.Draining or State.Completing or State.Completed when signal is Signal.Commit or Signal.Rollback or Signal.Dispose:
				return false;
			default:
				throw new InvalidOperationException();
		}
	}

	// 准入与登记必须在同一临界区。独立和外部连接只检查准入，不计入共享活动。
	private LeaseKind Reserve(LeaseKind kind, SessionCommand command = null, IDataAccessContext owner = null, bool write = false)
	{
		lock(_synchrolock)
		{
			switch(this.GetState())
			{
				case State.Active when !this.IsAmbientClosing():
					break;
				case State.Active or State.Draining when kind == LeaseKind.Session && this.IsContinuing(command, owner):
					// 根可能已经关闭登记，但尚未通知本会话。只有已登记操作自身能继续加载或写入。
					break;
				case State.Completed when _ambient == null && kind == LeaseKind.SessionReader && !write:
					return LeaseKind.Owned;
				default:
					throw new DataException(Properties.Resources.DataSession_Completed_Message);
			}

			switch(kind)
			{
				case LeaseKind.Owned or LeaseKind.External:
					return kind;
				case LeaseKind.SessionReader when !_ShareConnectionSupported_ && _reading > 0:
					if(write && _TransactionSupported_)
						throw new DataException(Properties.Resources.DataSession_ActiveReader_Message);
					return LeaseKind.Owned;
				case LeaseKind.Import when _import != null:
					throw new InvalidOperationException(Properties.Resources.DataSession_ConnectionBusy_Message);
			}

			// 导入准备本身不占用连接。持有原生租约的复合操作只允许自己的写入命令进入。
			if(_isAborted != null && _TransactionSupported_)
			{
				var active = _activities - (_import == null ? 0 : 1);

				if(active > _borrowers || (kind == LeaseKind.Session && owner != null && _borrowers != 0) || (_owner != null && !ReferenceEquals(_owner, command?.Owner)))
					throw new InvalidOperationException(Properties.Resources.DataSession_ConnectionBusy_Message);
			}

			if(kind == LeaseKind.SessionReader)
				_reading++;
			else if(kind == LeaseKind.Import)
				_import = owner;

			_activities++;
			return kind;
		}
	}

	private bool IsContinuing(SessionCommand command, IDataAccessContext owner) =>
		_import != null && ReferenceEquals(_import, owner) ||
		_owner != null && ReferenceEquals(_owner, command?.Owner);

	private ValueTask ReleaseAsync(LeaseKind kind)
	{
		lock(_synchrolock)
		{
			if(kind == LeaseKind.SessionReader)
				_reading--;
			else if(kind == LeaseKind.Native)
			{
				_owner = null;
				_borrowers--;
			}
			else if(kind == LeaseKind.Import)
				_import = null;

			if(!this.Transition(Signal.Release))
				return ValueTask.CompletedTask;
		}

		// 最后一个租约只通知活动清空，终结仍由接受决议的异步流程执行。
		_drained.TrySetResult();
		return new(_completionSource.Task);
	}

	private ValueTask<EnlistmentResult> RequestCompletionAsync(Signal completion, CancellationToken cancellation = default)
	{
		// 操作、处置和环境事务登记均不得反向等待调用链中的会话。
		if(_executing.IsEntered)
			return ValueTask.FromException<EnlistmentResult>(new InvalidOperationException(Properties.Resources.DataSession_SelfWait_Message));

		lock(_synchrolock)
		{
			if(!this.Transition(completion, cancellation: cancellation))
				return new(_completionSource.Task);
		}

		_ = this.FinishAsync();
		return new(_completionSource.Task);
	}
	#endregion

	#region 完成管理
	private async ValueTask CompleteAsync(Signal completion, CancellationToken cancellation)
	{
		var result = await this.RequestCompletionAsync(completion, cancellation).ConfigureAwait(false);
		_error?.Throw();

		if(result.Phase != GetPhase(completion))
			throw new DataException(Properties.Resources.DataSession_Completed_Message);
	}

	// 每次终结只检查一次，诊断不参与终结，也不能强制归还租约。
	private async Task ObserveLeasesAsync(Task drained)
	{
		const int SECONDS = 30;

		try
		{
			await drained.WaitAsync(TimeSpan.FromSeconds(SECONDS)).ConfigureAwait(false);
			return;
		}
		catch(TimeoutException) { }
		catch { return; }

		int activities, readers;

		lock(_synchrolock)
		{
			activities = _activities;
			readers = _reading;
		}

		if(activities == 0)
			return;

		await TransactionContext.SuppressAsync(() => this.WarnAsync(SECONDS, activities, readers)).ConfigureAwait(false);
	}

	private async ValueTask WarnAsync(int seconds, int activities, int readers)
	{
		try
		{
			var message = string.Format(Properties.Resources.DataSession_WaitingForLeases_Message, _sourceName, seconds, activities);
			var data = new { Source = _sourceName, RootIdentifier = _ambient?.Root.Identifier, Phase = GetPhase(_completion).ToString(), Activities = activities, Readers = readers };
			await Diagnostics.Logging.GetLogging("Zongsoft.Data.Transactions").WarnAsync(message, data, CancellationToken.None).ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			this.TraceFailure(exception);
		}
	}
	#endregion

	#region 资源终结
	private async Task FinishAsync()
	{
		try
		{
			if(_drained != null)
			{
				_ = this.ObserveLeasesAsync(_drained.Task);
				await _drained.Task.ConfigureAwait(false);
			}

			using var scope = this.Enter(_finishing);
			var result = _completion == Signal.Dispose && _ambient != null && !ReferenceEquals(TransactionContext.Current?.Root, _ambient.Root) ?
				await this.FinishIsolatedAsync().ConfigureAwait(false) :
				await this.FinishCoreAsync().ConfigureAwait(false);

			lock(_synchrolock)
				this.Transition(Signal.Publish, result);

			if(_ambient == null && _result.HasFailures)
				await TransactionContext.SuppressAsync(() => this.ReportAsync(_result)).ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			_completionSource.TrySetException(exception);
			return;
		}

		// 唤醒共享任务的等待者前，先结束回调范围，避免派生调用流误判重入。
		_completionSource.TrySetResult(_result);
	}

	// 提前处置时不把其它根事务传给驱动，也不重新引入已被抑制的环境事务。
	private async ValueTask<EnlistmentResult> FinishIsolatedAsync()
	{
		EnlistmentResult result = null;
		await TransactionContext.SuppressAsync(async () => result = await this.FinishCoreAsync().ConfigureAwait(false)).ConfigureAwait(false);
		return result;
	}

	private async ValueTask<EnlistmentResult> FinishCoreAsync()
	{
		var transaction = Interlocked.Exchange(ref _transaction, null);
		var connection = Interlocked.Exchange(ref _connection, null);
		var phase = GetPhase(_completion);
		List<TransactionFailure> failures = null;
		TransactionStatus? status = null;

		try
		{
			if(transaction != null)
			{
				// 等待全部租约归还后才验证。仅在尚未调用提供程序提交时，验证失败才允许改为显式回滚。
				var commit = phase == EnlistmentPhase.Commit;

				if(commit)
				{
					try
					{
						await this.ValidateCommitAsync(transaction).ConfigureAwait(false);
					}
					catch(Exception exception)
					{
						commit = false;
						await this.RecordFailureAsync(failures ??= [], true, exception).ConfigureAwait(false);
					}
				}

				try
				{
					if(commit)
						await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
					else
						await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);

					status = commit ? TransactionStatus.Committed : TransactionStatus.Aborted;
				}
				catch(Exception exception)
				{
					status = TransactionStatus.Undetermined;
					await this.RecordFailureAsync(failures ??= [], commit, exception).ConfigureAwait(false);
				}
			}
		}
		finally
		{
			if(transaction != null)
				failures = await DisposeResourceAsync(transaction, nameof(DbTransaction), failures).ConfigureAwait(false);

			if(connection != null)
				failures = await DisposeResourceAsync(connection, nameof(DbConnection), failures).ConfigureAwait(false);

			try
			{
				_semaphore.Dispose();
			}
			catch(Exception exception)
			{
				(failures ??= []).Add(new(TransactionFailureKind.Cleanup, exception, nameof(SemaphoreSlim)));
			}
		}

		return new(phase, status, _sourceName, failures);
	}

	private async ValueTask ValidateCommitAsync(DbTransaction transaction)
	{
		Volatile.Read(ref _transactionFailure)?.Throw();
		if(_savepoint != null)
			await this.CheckTransactionAsync(transaction, false).ConfigureAwait(false);

		// 提交前检查属于驱动，数据源的本地特性不能替代或屏蔽它。
		var validator = _source.Driver.Features?.Get<Zongsoft.Common.IValidator<DbTransaction>>();

		if(validator != null && !await validator.ValidateAsync(transaction, cancellation: CancellationToken.None).ConfigureAwait(false))
			throw new DataException(Properties.Resources.DataProvider_ExecutionFailed_Message);
	}

	private static async ValueTask<List<TransactionFailure>> DisposeResourceAsync(IAsyncDisposable resource, string source, List<TransactionFailure> failures)
	{
		try
		{
			await resource.DisposeAsync().ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			(failures ??= []).Add(new(TransactionFailureKind.Cleanup, exception, source));
		}

		return failures;
	}
	#endregion

	#region 异常处理
	private async ValueTask RecordFailureAsync(List<TransactionFailure> failures, bool commit, Exception exception)
	{
		var error = exception;
		Exception mappingFailure = null;

		// 提交时可能才检查延迟约束。只接受保留提供程序原始异常的映射。
		if(commit && exception is DbException)
		{
			try
			{
				var mapped = await _source.Driver.OnErrorAsync(null, exception, CancellationToken.None).ConfigureAwait(false);
				if(mapped is DataAccessException && ReferenceEquals(mapped.InnerException, exception))
					error = mapped;
			}
			catch(Exception mapping)
			{
				if(!ReferenceEquals(mapping, exception))
					mappingFailure = mapping;
			}
		}

		failures.Add(new(commit ? TransactionFailureKind.Commit : TransactionFailureKind.Rollback, error, nameof(DbTransaction)));
		if(mappingFailure != null)
			failures.Add(new(TransactionFailureKind.Mapping, mappingFailure, nameof(IDataDriver)));

		if(_ambient == null)
		{
			if(error is OperationCanceledException)
				error = new DataException(Properties.Resources.DataProvider_ExecutionFailed_Message, error);

			_error = ExceptionDispatchInfo.Capture(_error == null ? error : new AggregateException(_error.SourceException, error));
		}
	}

	private async ValueTask ReportAsync(EnlistmentResult result)
	{
		try
		{
			var failures = result.Failures.Where(item => _completion == Signal.Dispose || item.Kind is TransactionFailureKind.Cleanup or TransactionFailureKind.Mapping).ToArray();
			if(failures.Length == 0)
				return;

			var error = failures.Length == 1 ? failures[0].Exception : new AggregateException(failures.Select(item => item.Exception));
			var data = new
			{
				result.Source,
				result.Phase,
				result.Status,
				IsImplicit = _completion == Signal.Dispose,
				Failures = failures.Select(item => new { item.Kind, item.Source }).ToArray(),
			};

			await Diagnostics.Logging.GetLogging("Zongsoft.Data.Transactions").ErrorAsync(error, data, CancellationToken.None).ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			this.TraceFailure(exception);
		}
	}

	private void TraceFailure(Exception exception)
	{
		try { System.Diagnostics.Trace.TraceError("DataSession {0}: {1}", _sourceName, exception.GetType().FullName); }
		catch { }
	}

	// 读取器先归还租约，输出参数仍需访问命令。每一阶段都应执行，并按发生顺序保留故障。
	internal static async ValueTask ReleaseReaderAsync(DbDataReader reader, DbCommand command, Exception cause = null, Expressions.ExecutionStatement outputs = null, DataExecuteContext execution = null, bool deferred = false, DbCommand owner = null, bool executing = true)
	{
		// 只展开当前资源本次生成的故障组，保留提供程序或扩展传入的聚合异常。
		List<Exception> failures = null;
		var previous = (command as SessionCommand)?.ExecutionFailure?.Match(cause);

		if(cause is AggregateException group && (ReferenceEquals(group, (reader as SessionReader)?.InputFailure) ||
			ReferenceEquals(group, previous?.Group)))
			failures = [.. group.InnerExceptions];
		else if(cause != null)
			failures = [cause];

		if(reader != null)
		{
			try
			{
				if(reader is SessionReader wrapped)
				{
					var closing = wrapped.CloseAsync(true, out var read);
					if(read != null)
					{
						var error = await read.ConfigureAwait(false);
						if(error != null)
							AddFailure(ref failures, error);
						else if(cause == null)
							failures = [new InvalidOperationException(Properties.Resources.DataSession_ReaderBusy_Message)];
					}

					await closing.ConfigureAwait(false);
				}
				else
					await reader.DisposeAsync().ConfigureAwait(false);
			}
			catch(Exception exception)
			{
				if(exception is AggregateException cleanup && ReferenceEquals(cleanup, (reader as SessionReader)?.CleanupFailure))
				{
					foreach(var error in cleanup.InnerExceptions)
						AddFailure(ref failures, error);
				}
				else
					AddFailure(ref failures, exception);
			}
		}

		if(outputs != null)
		{
			try
			{
				DataExecuteExecutor.SetOutputs(execution, outputs, command);
			}
			catch(Exception exception)
			{
				AddFailure(ref failures, exception);
			}
		}

		try
		{
			if(command != null)
				await command.DisposeAsync().ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			AddFailure(ref failures, exception);
		}

		if(failures == null)
			return;

		// 即时命令在回滚后由提供程序转换。延迟命令只转换首个执行错误，保留先前的取消及各项清理故障。
		var original = previous?.Original;
		if(previous == null && executing && cause != null)
			original = GetExecutionError(failures[0]);

		original ??= (reader as SessionReader)?.DrainFailure;

		if(deferred && original != null)
		{
			for(int i = 0; i < failures.Count; i++)
			{
				if(!ReferenceEquals(failures[i], original))
					continue;

				try
				{
					var mapped = await execution.Source.Driver.OnErrorAsync(execution, original, CancellationToken.None).ConfigureAwait(false);

					if(mapped != null && !failures.Contains(mapped, ReferenceEqualityComparer.Instance))
						failures[i] = mapped;
				}
				catch(Exception mapping)
				{
					AddFailure(ref failures, mapping);
				}

				break;
			}
		}

		var combined = failures.Count > 1 ? new AggregateException(failures) : null;
		if(!deferred && (execution != null || owner != null))
		{
			// 单独的执行错误沿用提供程序的正常转换路径。清理故障不参与转换。
			var failure = previous;
			if(combined != null)
				failure = new(combined, original);
			else if(original == null)
				failure = new(failures[0]);

			if(owner is SessionCommand scalar)
				scalar.ExecutionFailure = failure;

			if(execution != null)
				execution.ExecutionFailure = failure;
		}

		if(combined != null)
			throw combined;

		if(!ReferenceEquals(failures[0], cause))
			ExceptionDispatchInfo.Throw(failures[0]);
	}

	// 取消及提供程序自行合并的异常保持原状，不能替代后续结果集的执行错误。
	private static Exception GetExecutionError(Exception error) => error is OperationCanceledException or AggregateException ? null : error;

	// 读取、切换结果集和关闭可能观察到同一个失败任务。仅在当前资源的合并边界按引用排重。
	private static void AddFailure(ref List<Exception> failures, Exception exception)
	{
		if(failures == null || !failures.Contains(exception, ReferenceEqualityComparer.Instance))
			(failures ??= []).Add(exception);
	}

	internal static async ValueTask ReleaseAfterFailureAsync(IAsyncDisposable resource, Exception cause, DbCommand command = null, DataExecuteContext execution = null)
	{
		try
		{
			await resource.DisposeAsync().ConfigureAwait(false);
		}
		catch(Exception cleanup) when(!ReferenceEquals(cause, cleanup))
		{
			AggregateException failure;
			var previous = execution?.ExecutionFailure?.Match(cause);

			if(previous?.Group is { } group)
			{
				if(group.InnerExceptions.Contains(cleanup, ReferenceEqualityComparer.Instance))
					return;

				failure = new AggregateException(group.InnerExceptions.Append(cleanup));
			}
			else
				failure = new AggregateException(cause, cleanup);

			var original = previous != null ? previous.Original : GetExecutionError(cause);

			if(command is SessionCommand owner)
				owner.ExecutionFailure = new(failure, original);

			if(execution != null)
				execution.ExecutionFailure = new(failure, original);

			throw failure;
		}
	}

	internal static void ReleaseInputAfterFailure(IEnumerator input, Exception cause, DbDataReader reader = null)
	{
		try
		{
			(input as IDisposable)?.Dispose();
		}
		catch(Exception cleanup) when(!ReferenceEquals(cause, cleanup))
		{
			var failure = new AggregateException(cause, cleanup);
			if(reader is SessionReader owner)
				owner.InputFailure = failure;

			throw failure;
		}
	}
	#endregion
}
