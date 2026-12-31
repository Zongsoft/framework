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
	private enum Decision : byte
	{
		None,
		Commit,
		Rollback,
		Dispose,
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
	private int _reading;
	private int _activities;
	private volatile Decision _completion;
	private ExceptionDispatchInfo _failure;
	private readonly object _synchrolock = new();
	private readonly TaskCompletionSource<EnlistmentResult> _completionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
	#endregion

	#region 会话状态
	private static bool IsClosing(TransactionContext context)
	{
		for(; context != null; context = context.Parent)
		{
			if(context.IsCompletionRequested)
				return true;
		}

		return false;
	}

	private bool IsAmbientClosing() => _ambient != null && (_ambient.IsCompletionRequested ||
		TransactionContext.Current is { } current && current.Root == _ambient && IsClosing(current));

	// 准入与登记必须在同一临界区。独立和外部连接只检查准入，不计入共享活动。
	private LeaseKind Reserve(LeaseKind kind, SessionCommand command = null, IDataAccessContext owner = null)
	{
		lock(_synchrolock)
		{
			if(this.IsCompletionRequested || this.IsAmbientClosing())
			{
				// 独立会话终结后，延迟查询只能另开只读连接。
				if(_ambient == null && this.IsCompleted && kind == LeaseKind.SessionReader && !command.IsWriting)
					return LeaseKind.Owned;

				// 关闭登记后，只有已持有共享活动的导入或复合写入可以继续。
				if(kind != LeaseKind.Session || !this.IsContinuing(command, owner))
					throw new DataException(Properties.Resources.DataSession_Completed_Message);
			}

			switch(kind)
			{
				case LeaseKind.Owned or LeaseKind.External:
					return kind;
				case LeaseKind.Session or LeaseKind.SessionReader when _ambient != null && _reading > 0:
					throw new InvalidOperationException(Properties.Resources.DataSession_ReaderBusy_Message);
				case LeaseKind.SessionReader when !_shareConnectionSupported && _reading > 0:
					if(command.IsWriting && _transactionSupported)
						throw new DataException(Properties.Resources.DataSession_ActiveReader_Message);
					return LeaseKind.Owned;
				case LeaseKind.Import when _import != null:
					throw new InvalidOperationException(Properties.Resources.DataSession_ConnectionBusy_Message);
			}

			// 导入准备本身不占用连接。持有原生租约的复合操作只允许自己的写入命令进入。
			if(_isAborted != null && _transactionSupported)
			{
				var active = _activities - (_import == null ? 0 : 1);

				if(active > _borrowers || (kind == LeaseKind.Session && owner != null && _borrowers != 0) || (_owner != null && !ReferenceEquals(_owner, command?.Owner)))
					throw new InvalidOperationException(Properties.Resources.DataSession_ConnectionBusy_Message);
			}

			_activity ??= _participant?.Enter();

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

	// 物理租约和未结束的枚举共用一次登记。缓冲归还连接，枚举仍占用根事务。
	private void ExitIfIdle()
	{
		if(_activities != 0 || _readers?.Count > 0)
			return;

		_activity?.Dispose();
		_activity = null;
	}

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

			if(--_activities != 0)
				return ValueTask.CompletedTask;

			this.ExitIfIdle();

			if(_drained == null)
				return ValueTask.CompletedTask;
		}

		// 最后一个租约只通知活动清空，终结仍由接受决议的异步流程执行。
		_drained.TrySetResult();
		return _ambient == null ? new(_completionSource.Task) : ValueTask.CompletedTask;
	}

	private ValueTask<EnlistmentResult> RequestCompletionAsync(Decision completion, CancellationToken cancellation = default)
	{
		// 操作、处置和环境事务登记均不得反向等待调用链中的会话。
		if(_executing.IsEntered)
			return ValueTask.FromException<EnlistmentResult>(new InvalidOperationException(Properties.Resources.DataSession_SelfWait_Message));

		lock(_synchrolock)
		{
			if(this.IsCompletionRequested)
				return new(_completionSource.Task);

			if(completion == Decision.Commit)
				cancellation.ThrowIfCancellationRequested();

			if(_activities > 0)
				_drained = new(TaskCreationOptions.RunContinuationsAsynchronously);

			_completion = completion;
		}

		_ = this.FinishAsync();
		return new(_completionSource.Task);
	}
	#endregion

	#region 完成管理
	private async ValueTask CompleteAsync(Decision completion, CancellationToken cancellation)
	{
		await this.RequestCompletionAsync(completion, cancellation).ConfigureAwait(false);
		_failure?.Throw();

		if((completion == Decision.Commit) != (_completion == Decision.Commit))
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
			var data = new { Source = _sourceName, RootIdentifier = _ambient?.Identifier, Phase = _completion.ToString(), Activities = activities, Readers = readers };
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
		EnlistmentResult result;

		try
		{
			if(_drained != null)
			{
				_ = this.ObserveLeasesAsync(_drained.Task);
				await _drained.Task.ConfigureAwait(false);
			}

			using var scope = this.Enter(_finishing);

			if(_completion == Decision.Dispose && _ambient != null && !ReferenceEquals(TransactionContext.Current?.Root, _ambient))
			{
				result = default;
				await TransactionContext.SuppressAsync(async () => result = await this.FinishCoreAsync().ConfigureAwait(false)).ConfigureAwait(false);
			}
			else
				result = await this.FinishCoreAsync().ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			result = new(TransactionStatus.Undetermined, exception);
		}

		if(_completion == Decision.Dispose && _ambient == null && result.Exception != null)
			await this.ReportAsync(result.Exception, nameof(DbTransaction.RollbackAsync)).ConfigureAwait(false);

		if(result.Exception != null)
			_failure = ExceptionDispatchInfo.Capture(result.Exception);

		_completionSource.TrySetResult(result);
	}

	private async ValueTask<EnlistmentResult> FinishCoreAsync()
	{
		var transaction = Interlocked.Exchange(ref _transaction, null);
		var connection = Interlocked.Exchange(ref _connection, null);
		var commit = _completion == Decision.Commit;
		Exception error = null;

		try
		{
			if(commit)
			{
				try { await this.ValidateCommitAsync(transaction).ConfigureAwait(false); }
				catch(Exception exception)
				{
					commit = false;
					error = await this.MapFailureAsync(exception).ConfigureAwait(false);
				}
			}

			if(transaction != null)
			{
				try
				{
					if(commit)
						await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
					else
						await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
				}
				catch(Exception exception)
				{
					// 发出提交后不能推断结果，更不能用第二次决议覆盖它。
					var failure = commit ? await this.MapFailureAsync(exception).ConfigureAwait(false) : Normalize(exception);
					return new(TransactionStatus.Undetermined, error == null ? failure : new AggregateException(error, failure));
				}
			}

			return new(commit ? TransactionStatus.Committed : TransactionStatus.Aborted, error);
		}
		finally
		{
			if(transaction != null)
				await this.DisposeResourceAsync(transaction, nameof(DbTransaction)).ConfigureAwait(false);
			if(connection != null)
				await this.DisposeResourceAsync(connection, nameof(DbConnection)).ConfigureAwait(false);

			_semaphore.Dispose();
		}
	}

	private async ValueTask ValidateCommitAsync(DbTransaction transaction)
	{
		// 不支持物理事务的会话也可能在缓冲过程中失效。
		Volatile.Read(ref _transactionFailure)?.Throw();

		if(transaction == null)
			return;

		if(_savepoint != null)
			await this.CheckTransactionAsync(transaction, false).ConfigureAwait(false);

		// 提交前检查属于驱动，数据源的本地特性不能替代或屏蔽它。
		var validator = _source.Driver.Features?.Get<Zongsoft.Common.IValidator<DbTransaction>>();

		if(validator != null && !await validator.ValidateAsync(transaction, cancellation: CancellationToken.None).ConfigureAwait(false))
			throw new DataException(Properties.Resources.DataProvider_ExecutionFailed_Message);
	}

	private async ValueTask DisposeResourceAsync(IAsyncDisposable resource, string source)
	{
		try { await resource.DisposeAsync().ConfigureAwait(false); }
		catch(Exception error) { await this.ReportAsync(error, source).ConfigureAwait(false); }
	}

	private static Exception Normalize(Exception error) => error is OperationCanceledException ?
		new DataException(Properties.Resources.DataProvider_ExecutionFailed_Message, error) : error;

	private async ValueTask<Exception> MapFailureAsync(Exception exception)
	{
		if(exception is DbException)
		{
			try
			{
				var mapped = await _source.Driver.OnErrorAsync(null, exception, CancellationToken.None).ConfigureAwait(false);

				if(mapped is DataAccessException && ReferenceEquals(mapped.InnerException, exception))
					return mapped;
			}
			catch(Exception mapping)
			{
				if(!ReferenceEquals(mapping, exception))
					await this.ReportAsync(mapping, nameof(IDataDriver)).ConfigureAwait(false);
			}
		}

		return Normalize(exception);
	}

	private ValueTask ReportAsync(Exception error, string source) => TransactionContext.SuppressAsync(async () =>
	{
		try
		{
			var data = new { Source = _sourceName, RootIdentifier = _ambient?.Identifier, Phase = _completion.ToString(), Resource = source };
			await Diagnostics.Logging.GetLogging("Zongsoft.Data.Transactions").ErrorAsync(error, data, CancellationToken.None).ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			this.TraceFailure(exception);
		}
	});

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
		var sessionCommand = command as SessionCommand;
		var interception = sessionCommand?.TakeInterception();
		var previous = sessionCommand?.ExecutionFailure?.Match(cause);

		if(cause is AggregateException group && (ReferenceEquals(group, (reader as SessionReader)?.InputFailure) ||
			ReferenceEquals(group, previous?.Group)))
			failures = [.. group.InnerExceptions];
		else if(cause != null)
			failures = [cause];

		if(reader != null)
		{
			if(interception != null && cause == null)
			{
				try { await interception.FetchedAsync().ConfigureAwait(false); }
				catch(Exception error) { AddFailure(ref failures, error); }
			}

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
							AddFailure(ref failures, new InvalidOperationException(Properties.Resources.DataSession_ReaderBusy_Message));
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

		if(interception != null)
		{
			if(reader != null && sessionCommand.IsWriting && failures == null)
			{
				try
				{
					var count = reader.RecordsAffected;

					if(count >= 0)
						interception.Affected = count;
				}
				catch(NotSupportedException) { }
				catch(InvalidOperationException) { }
				catch(Exception error) { AddFailure(ref failures, error); }
			}

			failures = await interception.CompleteAsync(failures).ConfigureAwait(false);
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
			var previous = execution?.ExecutionFailure?.Match(cause) ?? (command as SessionCommand)?.ExecutionFailure?.Match(cause);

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

	#region 事务登记
	private sealed class Enlistment(DataSession session) : IEnlistment
	{
		public ValueTask<EnlistmentResult> CommitAsync() => session.RequestCompletionAsync(Decision.Commit);
		public async ValueTask<EnlistmentResult> RollbackAsync()
		{
			// 即使会话已在自行处置并等待租约，也必须收回根事务持有的读取器。
			await session.ReclaimReadersAsync().ConfigureAwait(false);
			return await session.RequestCompletionAsync(Decision.Rollback).ConfigureAwait(false);
		}
	}
	#endregion
}
