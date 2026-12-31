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
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

using Zongsoft.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Exploring;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Data.Common;

/// <summary>表示数据操作的会话类。</summary>
public partial class DataSession : IAsyncDisposable
{
	#region 静态字段
	private static readonly ConditionalWeakTable<TransactionContext, StrongBox<DataSession>> _sessions = new();
	#endregion

	#region 成员字段
	private readonly bool _transactionSupported;
	private readonly bool _shareConnectionSupported;
	private readonly SemaphoreSlim _semaphore = new(1, 1);

	// 共享操作阻止反向等待会话及其根事务。单个资源只需识别自身的调用流。
	private readonly EnlistmentContext _participant;
	private IDisposable _activity;
	private readonly Scoper _executing = new();
	private readonly Scoper _finishing = new();
	private readonly Scoper _connecting = new();

	private readonly IDataSource _source;
	private readonly string _sourceName;
	private readonly DataConnector _connector;
	private volatile DbConnection _connection;
	private volatile DbTransaction _transaction;
	private readonly Func<DbTransaction, DbException, bool> _isAborted;
	private readonly Func<DbColumn, Field> _fieldConverter;
	private ExceptionDispatchInfo _transactionFailure;
	private string _savepoint;
	private int _borrowers;
	private IDataAccessContext _owner;
	private IDataAccessContext _import;
	private readonly TransactionContext _ambient;
	private readonly bool _independent;
	private TaskCompletionSource _disposal;
	#endregion

	#region 构造函数
	/// <summary>为指定的数据源创建会话。</summary>
	/// <param name="source">会话使用的数据源。</param>
	/// <param name="ambient">会话要登记的环境事务上下文，为 <c>null</c> 时由会话自行终结。</param>
	public DataSession(IDataSource source, TransactionContext ambient = null) : this(source, ambient, false) { }

	internal DataSession(IDataSource source, TransactionContext ambient, bool independent)
	{
		_independent = independent;
		_source = source ?? throw new ArgumentNullException(nameof(source));
		_sourceName = source.Name;
		_connector = DataConnectorManager.GetConnector(source);
		_ambient = ambient?.Root;

		var features = source.Features;
		_transactionSupported = features.Get<ITransactionFeature>()?.Suppressed != true;
		_shareConnectionSupported = features.Get<IConnectionSharingFeature>()?.CanShare(source) == true;
		_fieldConverter = features.Get<Func<DbColumn, Field>>();
		_isAborted = source.Driver?.Features?.Get<Func<DbTransaction, DbException, bool>>();

		if(ambient != null && !ambient.Enlist(new Enlistment(this), out _participant))
		{
			_semaphore.Dispose();
			throw new DataException(Properties.Resources.DataSession_AmbientTransactionCompleted_Message);
		}
	}
	#endregion

	#region 会话获取
	/// <summary>为当前操作取得会话。活动事务中的所有操作必须与首次选定的数据源兼容。</summary>
	/// <param name="context">当前数据访问上下文。</param>
	/// <returns>返回新建的会话或根事务已登记的会话。</returns>
	/// <exception cref="DataException">当前操作无法使用事务已选定的数据源。</exception>
	/// <exception cref="ObjectDisposedException">取得提供程序之前数据访问器已被处置。</exception>
	internal static DataSession GetSession(IDataAccessContext context)
	{
		var provider = context.Provider;
		ObjectDisposedException.ThrowIf(provider == null, context.DataAccess);

		var multiplexer = provider.Multiplexer;
		var current = TransactionContext.Current;
		var ambient = current?.Root;

		if(IsClosing(current))
			throw new DataException(Properties.Resources.DataSession_AmbientTransactionCompleted_Message);

		if(ambient == null || context is DataImportContext { TransactionSuppressed: true })
			return new DataSession(multiplexer.GetSource(context), null, ambient != null);

		// 只共享根事务的私有会话。弱表工厂可并发执行，登记必须在同一个锁内完成。
		var slot = _sessions.GetOrCreateValue(ambient);

		lock(slot)
		{
			if(slot.Value is not { } session)
			{
				var source = multiplexer.GetSource(context);
				EnsureSupported(context, source);
				return slot.Value = new DataSession(source, ambient);
			}

			if(!DataProvider.CanUse(multiplexer, context, session.Source))
				throw new DataException(Properties.Resources.DataProvider_SourceNotMatched_Message);

			EnsureSupported(context, session.Source);
			return session;
		}

		static void EnsureSupported(IDataAccessContext context, IDataSource source)
		{
			if(DataSourceSelector.IsWriting(context) && source.Features.Get<ITransactionFeature>()?.Suppressed == true)
				throw new NotSupportedException();
		}
	}
	#endregion

	#region 公共属性
	/// <summary>获取当前数据会话的数据源对象。</summary>
	public IDataSource Source => _source;

	/// <summary>获取当前数据会话所属数据源的共享连接器。</summary>
	/// <remarks>注意：通过该连接器建立的连接为独立连接，不会自动加入当前数据会话的事务，也不属于当前数据会话的生命周期。</remarks>
	public DataConnector Connector => _connector;

	/// <summary>获取当前数据会话的主连接对象。</summary>
	public IDbConnection Connection => _connection;

	/// <summary>获取当前数据会话关联的数据事务。</summary>
	public IDbTransaction Transaction => _transaction;

	/// <summary>获取一个值，指示当前数据会话是否位于环境事务中。</summary>
	public bool InTransaction => _ambient != null;

	/// <summary>获取一个值，指示当前会话是否已接受提交或回滚决议。</summary>
	/// <remarks>决议接受后仍可能等待共享租约归还及资源释放。可通过 <see cref="IsCompleted" /> 判断是否已形成结果。</remarks>
	public bool IsCompletionRequested => _completion != Decision.None;

	/// <summary>获取一个值，指示会话是否已完成数据库操作和资源释放。</summary>
	public bool IsCompleted => _completionSource.Task.IsCompleted;

	/// <summary>获取数据库终结结果。终结前的状态为 Active。</summary>
	public EnlistmentResult Completion => _completionSource.Task.IsCompletedSuccessfully ? _completionSource.Task.Result : default;
	#endregion

	#region 公共方法
	/// <summary>创建语句对应的 <see cref="DbCommand" /> 数据命令。</summary>
	/// <param name="context">指定的数据访问上下文。</param>
	/// <param name="statement">指定要创建命令的语句。</param>
	/// <returns>返回创建的数据命令对象。</returns>
	public DbCommand Build(IDataAccessContextBase context, Expressions.IStatementBase statement) =>
		this.BuildCommand(context, statement, managed: false);

	// 仅返回值特性收到的普通写入回调可以代表该操作复用原生租约。
	internal DbCommand BuildCommand(IDataAccessContextBase context, Expressions.IStatementBase statement, bool returning = false, bool managed = true)
	{
		var write = statement is Expressions.IMutateStatement || context is IDataMutateContextBase ||
			statement is Expressions.ExecutionStatement { Command.Mutability: not Metadata.DataCommandMutability.None };

		if(write && _ambient != null && !_transactionSupported)
			throw new NotSupportedException();

		return new SessionCommand(this, _source.Driver.CreateCommand(context, statement), write, context)
		{
			Managed = managed,
			Owner = returning && _isAborted != null ? context as IDataMutateContext : null,
		};
	}

	// 租约工厂绑定发起操作的上下文，供导入和返回值处理使用。
	internal async ValueTask<ConnectionLease> AcquireLeaseAsync(IDataAccessContext owner, bool transactionSuppressed, CancellationToken cancellation)
	{
		if(_ambient != null && !_transactionSupported && !transactionSuppressed)
			throw new NotSupportedException();

		// 同一导入不能在成员发现或输入回调后切换事务归属。
		var shared = this.UsesSessionLease(transactionSuppressed);
		if(owner is DataImportContext { CapturedOptions: { } options } && shared != this.UsesSessionLease(options.TransactionSuppressed))
			throw new ArgumentException(null, nameof(transactionSuppressed));

		if(!shared)
		{
			this.Reserve(LeaseKind.Owned);
			return await this.CreateIndependentLeaseAsync(null, cancellation).ConfigureAwait(false);
		}

		await this.BufferReaderAsync(cancellation).ConfigureAwait(false);
		return await this.CreateSessionLeaseAsync(this.Reserve(LeaseKind.Session, owner: owner), native: true, owner: owner, cancellation: cancellation).ConfigureAwait(false);
	}

	/// <summary>提交当前会话事务。</summary>
	/// <param name="cancellation">仅在提交决议被接受前响应的取消令牌；提交开始后不可取消。</param>
	/// <returns>表示会话提交操作的异步任务；位于环境事务中时不执行提交。</returns>
	public ValueTask CommitAsync(CancellationToken cancellation = default) =>
		_ambient == null ? this.CompleteAsync(Decision.Commit, cancellation) : ValueTask.CompletedTask;

	/// <summary>回滚当前会话事务。</summary>
	/// <param name="cancellation">保留用于兼容现有调用；回滚属于资源清理操作，不响应此取消标记。</param>
	/// <returns>表示会话回滚操作的异步任务；位于环境事务中时不执行回滚。</returns>
	/// <remarks>回滚会等待最后一个共享租约归还。已接受其他决议的独立会话不会重新执行回滚。</remarks>
	public ValueTask RollbackAsync(CancellationToken cancellation = default) =>
		_ambient == null ? this.CompleteAsync(Decision.Rollback, CancellationToken.None) : ValueTask.CompletedTask;
	#endregion

	#region 释放资源
	/// <summary>异步释放数据会话。尚未接受终结决议时发起回滚。</summary>
	/// <returns>表示会话释放的异步任务。</returns>
	/// <remarks>会话等待已接受的决议执行完毕。数据库操作和清理故障可通过 <see cref="Completion" /> 查看。</remarks>
	public ValueTask DisposeAsync()
	{
		if(_executing.IsEntered)
			return ValueTask.FromException(new InvalidOperationException(Properties.Resources.DataSession_SelfWait_Message));

		TaskCompletionSource disposal;

		lock(_synchrolock)
		{
			if(_disposal != null)
				return new ValueTask(_disposal.Task);

			_disposal = disposal = new(TaskCreationOptions.RunContinuationsAsynchronously);
		}

		_ = this.DisposeCoreAsync(disposal);
		return new ValueTask(disposal.Task);
	}

	private async Task DisposeCoreAsync(TaskCompletionSource disposal)
	{
		try
		{
			await this.DisposeAsync(true).ConfigureAwait(false);
			GC.SuppressFinalize(this);
			disposal.TrySetResult();
		}
		catch(Exception exception)
		{
			disposal.TrySetException(exception);
		}
	}

	/// <summary>按会话的终结决议释放资源。</summary>
	/// <param name="disposing">指示是否释放托管资源。为 <c>true</c> 时等待会话终结。</param>
	/// <returns>表示资源释放的异步任务。</returns>
	protected virtual async ValueTask DisposeAsync(bool disposing)
	{
		if(disposing)
			await this.RequestCompletionAsync(Decision.Dispose).ConfigureAwait(false);
	}
	#endregion

	#region 连接准备
	internal bool ObservesTransaction => _isAborted != null;
	private bool UsesSessionLease(bool transactionSuppressed) => _transactionSupported && ((_ambient == null && !_independent) || !transactionSuppressed);

	// 仅处理驱动在自身原生租约内直接收到的提供程序故障，不能从上层回调的异常推断。
	internal static void Observe(ConnectionLease lease, DbException error)
	{
		if(lease.IsOperationLease)
			lease.Observe(error);
	}

	internal static DbDataReader BorrowReader(ConnectionLease lease, DbDataReader reader) =>
		lease.IsOperationLease ? new SessionReader(reader, lease, lease.Session._fieldConverter, borrowed: true) : reader;

	// 返回值特性可以在写入、回填及清理期间持续持有会话租约。
	internal IDisposable GuardReturning() => this.Enter();

	// 直接调用内置导入器与提供程序共用入口。准备输入时尚未取得连接，观察事务的驱动先登记导入活动。
	internal async ValueTask ImportAsync(DataImportContext context, DataImporterBase importer, CancellationToken cancellation)
	{
		// 提供程序经接口分派到基类时复用本次保护，不重复登记。独立导入没有共享作用域。
		if(importer != null && context.CapturedOptions is { } options && (!this.UsesSessionLease(options.TransactionSuppressed) || _executing.IsEntered))
		{
			await importer.ImportCoreAsync(context, cancellation).ConfigureAwait(false);
			return;
		}

		var suppressed = context.TransactionSuppressed;

		if(_ambient != null && !_transactionSupported && !suppressed)
			throw new NotSupportedException();

		if(!suppressed)
			await this.BufferReaderAsync(cancellation).ConfigureAwait(false);

		var shared = this.UsesSessionLease(suppressed);
		var reserve = shared && this.ObservesTransaction;
		using var activity = shared && !reserve ? _participant?.Enter() : null;

		if(reserve)
			this.Reserve(LeaseKind.Import, owner: context);

		try
		{
			using var scope = shared ? this.Enter() : null;
			if(reserve)
				Volatile.Read(ref _transactionFailure)?.Throw();

			// 保护范围和驱动借用连接必须依据同一次快照，成员发现和输入回调都可能修改选项。
			context.CapturedOptions = (suppressed, context.Options.ConstraintIgnored);

			if(importer == null)
				await _source.Driver.Importer.ImportAsync(context, cancellation).ConfigureAwait(false);
			else
				await importer.ImportCoreAsync(context, cancellation).ConfigureAwait(false);
		}
		catch
		{
			// 直接调用导入器时也不能将失败前的部分计数作为本次结果。
			context.Count = 0;
			throw;
		}
		finally
		{
			context.CapturedOptions = null;
			if(reserve)
				await this.ReleaseAsync(LeaseKind.Import).ConfigureAwait(false);
		}
	}

	private async ValueTask<ConnectionLease> PrepareCommandAsync(SessionCommand command, CancellationToken cancellation, bool reader = false)
	{
		// 驱动可能已经为原始命令绑定了连接，不能只在包装命令的属性赋值时检查。
		var connection = command.Connection;

		if(connection != null && connection != _connection && connection != command.BoundConnection)
		{
			if(this.InTransaction)
				throw new DataException(Properties.Resources.DataProvider_SourceNotMatched_Message);

			if(!reader)
			{
				this.Reserve(LeaseKind.External);
				await this.OpenConnectionAsync(connection, cancellation).ConfigureAwait(false);
				return new ConnectionLease(connection, command.Transaction);
			}
		}

		await this.BufferReaderAsync(cancellation).ConfigureAwait(false);
		var kind = this.Reserve(reader ? LeaseKind.SessionReader : LeaseKind.Session, command);
		var lease = kind == LeaseKind.Owned ?
			await this.CreateIndependentLeaseAsync(command, cancellation).ConfigureAwait(false) :
			await this.CreateSessionLeaseAsync(kind, cancellation: cancellation).ConfigureAwait(false);

		try
		{
			command.Bind(lease);
			return lease;
		}
		catch(Exception exception)
		{
			await ReleaseAfterFailureAsync(lease, exception, reader ? command : null).ConfigureAwait(false);
			throw;
		}
	}

	private async ValueTask<ConnectionLease> CreateSessionLeaseAsync(LeaseKind kind, bool native = false, IDataAccessContext owner = null, CancellationToken cancellation = default)
	{
		try
		{
			if(_connecting.IsEntered)
				throw new InvalidOperationException(Properties.Resources.DataSession_SelfWait_Message);

			using var scope = this.Enter(_connecting);
			// 在同一连接器的回调中只能复用可以立即取得的会话。
			if(!await _semaphore.WaitAsync(_connector.IsConnecting ? 0 : Timeout.Infinite, cancellation).ConfigureAwait(false))
				throw new InvalidOperationException(Properties.Resources.DataSession_SelfWait_Message);

			try
			{
				Volatile.Read(ref _transactionFailure)?.Throw();
				var connection = this.EnsureConnection();
				await this.OpenConnectionAsync(connection, cancellation).ConfigureAwait(false);
				var transaction = await this.EnsureTransactionAsync(connection, cancellation).ConfigureAwait(false);

				if(_isAborted != null && transaction != null && (native || _savepoint != null))
				{
					// 已发出的保存点操作必须等到状态确定。只在稳定边界响应借用方的取消。
					cancellation.ThrowIfCancellationRequested();
					await this.CheckTransactionAsync(transaction, native || Volatile.Read(ref _borrowers) > 0).ConfigureAwait(false);
					cancellation.ThrowIfCancellationRequested();

					if(native)
					{
						lock(_synchrolock)
						{
							_owner = owner;
							_borrowers++;
							kind = LeaseKind.Native;
						}
					}
				}

				return new ConnectionLease(this, connection, transaction, kind);
			}
			finally
			{
				_semaphore.Release();
			}
		}
		catch
		{
			await this.ReleaseAsync(kind).ConfigureAwait(false);
			throw;
		}
	}

	private async ValueTask<ConnectionLease> CreateIndependentLeaseAsync(SessionCommand command, CancellationToken cancellation)
	{
		var connection = await _connector.ConnectAsync(command, cancellation).ConfigureAwait(false);
		return new ConnectionLease(connection);
	}
	#endregion

	#region 私有方法
	private IDisposable Enter() => _participant == null ? _executing.Enter() : Scoper.Enter(_executing, _participant.Execution);
	private IDisposable Enter(Scoper resource) => _participant == null ?
		Scoper.Enter(_executing, resource) :
		Scoper.Enter(_executing, resource, _participant.Execution);

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
	private Task OpenConnectionAsync(DbConnection connection, CancellationToken cancellation)
	{
		return connection.State == ConnectionState.Closed || connection.State == ConnectionState.Broken ?
			_connector.OpenAsync(connection, cancellation) : Task.CompletedTask;
	}

	private DbConnection EnsureConnection()
	{
		if(_connection == null)
		{
			_connection = _connector.CreateConnection();
		}

		return _connection;
	}

	// 原生租约允许直接调用提供程序，异常可能完全绕过引擎。借出前设置保存点，复用或提交前核实它仍存在。
	// 仅在持有连接初始化信号量或全部租约已归还时访问保存点。仍有借用者时必须继续保护下一次复用。
	private async ValueTask CheckTransactionAsync(DbTransaction transaction, bool protect)
	{
		try
		{
			if(_savepoint != null)
			{
				if(protect && _source.Driver.Features.Get<Func<DbTransaction, string, ValueTask>>() is { } renew)
				{
					await renew(transaction, _savepoint).ConfigureAwait(false);
					return;
				}

				await transaction.ReleaseAsync(_savepoint, CancellationToken.None).ConfigureAwait(false);
			}

			if(protect)
			{
				_savepoint ??= $"zs_{Guid.NewGuid():N}";
				await transaction.SaveAsync(_savepoint, CancellationToken.None).ConfigureAwait(false);
			}
			else
				_savepoint = null;
		}
		catch(Exception exception)
		{
			this.Invalidate(exception);
			throw;
		}
	}

	private void Invalidate(Exception exception) =>
		Interlocked.CompareExchange(ref _transactionFailure, ExceptionDispatchInfo.Capture(exception), null);

	private async ValueTask<DbTransaction> EnsureTransactionAsync(DbConnection connection, CancellationToken cancellation)
	{
		if(!_transactionSupported)
			return null;

		return _transaction ??= await connection.BeginTransactionAsync(_ambient?.IsolationLevel ?? IsolationLevel.Unspecified, cancellation).ConfigureAwait(false);
	}
	#endregion
}
