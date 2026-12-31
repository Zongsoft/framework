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

using Zongsoft.Common;

namespace Zongsoft.Data.Common;

partial class DataSession
{
	// 只展开本次命令合并的异常。单独的清理错误即使是 AggregateException 也必须保留其原始结构。
	internal sealed class CommandFailure
	{
		#region 构造函数
		public CommandFailure(Exception error) => this.Error = error;

		public CommandFailure(AggregateException group, Exception original)
		{
			this.Error = this.Group = group;
			this.Original = original;
		}
		#endregion

		#region 公共属性
		public Exception Error { get; }
		public AggregateException Group { get; }
		public Exception Original { get; }
		#endregion

		#region 公共方法
		public CommandFailure Match(Exception error) => ReferenceEquals(this.Error, error) ? this : null;
		#endregion
	}

	private sealed class SessionCommand : DbCommand
	{
		#region 成员字段
		private readonly Scoper _activity = new();
		private TaskCompletionSource _disposal;
		private readonly DataSession _session;
		private readonly DbCommand _command;
		private readonly IDataAccessContextBase _context;
		private Interception _interception;
		private bool _shared;
		#endregion

		#region 构造函数
		internal SessionCommand(DataSession session, DbCommand command, bool write, IDataAccessContextBase context)
		{
			_session = session ?? throw new ArgumentNullException(nameof(session));
			_command = command ?? throw new ArgumentNullException(nameof(command));
			_context = context;
			this.IsWriting = write;
		}
		#endregion

		#region 内部成员
		internal bool IsWriting { get; }
		internal bool Managed { get; init; }
		internal Interception Interception => _interception;
		internal Interception TakeInterception() => _interception == null ? null : Interlocked.Exchange(ref _interception, null);
		private bool Intercepted => _context?.DataAccess != null && (DataEnvironment.Interceptors.Count != 0 || _context.DataAccess.Interceptors.Count != 0);
		internal IDataMutateContext Owner { get; init; }

		// 将标量读取和打开读取器的错误归属交给外层命令。
		internal CommandFailure ExecutionFailure { get; set; }

		// 独立读取器归还连接后，命令上残留的连接不属于调用方。
		internal DbConnection BoundConnection { get; private set; }

		internal void Bind(ConnectionLease lease)
		{
			_command.Connection = lease.Connection;
			this.BoundConnection = lease.Connection;
			_shared = lease.Session != null;
			_command.Transaction = lease.Transaction;
		}
		#endregion

		#region 重写属性
		public override string CommandText
		{
			get => _command.CommandText;
			set => _command.CommandText = value;
		}

		public override CommandType CommandType
		{
			get => _command.CommandType;
			set => _command.CommandType = value;
		}

		public override int CommandTimeout
		{
			get => _command.CommandTimeout;
			set => _command.CommandTimeout = value;
		}

		protected override DbConnection DbConnection
		{
			get => _command.Connection;
			set
			{
				// 显式指定的主连接也受会话终结约束，即使命令尚未执行。
				var shared = value != null && ReferenceEquals(value, _session._connection);
				if(value != null && !shared && _session.InTransaction)
					throw new DataException(Properties.Resources.DataProvider_SourceNotMatched_Message);

				_command.Connection = value;

				if(shared)
				{
					this.BoundConnection = value;
					_shared = true;
				}
			}
		}

		protected override DbTransaction DbTransaction
		{
			get => _command.Transaction;
			set => _command.Transaction = value;
		}

		protected override DbParameterCollection DbParameterCollection
		{
			get => _command.Parameters;
		}

		public override bool DesignTimeVisible
		{
			get => _command.DesignTimeVisible;
			set => _command.DesignTimeVisible = value;
		}

		public override UpdateRowSource UpdatedRowSource
		{
			get => _command.UpdatedRowSource;
			set => _command.UpdatedRowSource = value;
		}
		#endregion

		#region 重写方法
		public override void Cancel()
		{
			if(_command.Connection != null)
				_command.Cancel();
		}

		public override void Prepare() => throw new NotSupportedException();
		public override Task PrepareAsync(CancellationToken cancellation = default)
		{
			// 终结流程可能已取走共享连接，仍要识别原绑定。未绑定、外部和独立连接保持直接转发。
			var connection = _command.Connection;
			return connection != null && (_session.InTransaction || ReferenceEquals(connection, _session._connection) ||
				_shared && ReferenceEquals(connection, this.BoundConnection)) ?
				this.PrepareBoundAsync(cancellation) : _command.PrepareAsync(cancellation);
		}

		private async Task PrepareBoundAsync(CancellationToken cancellation)
		{
			await using var lease = await _session.PrepareCommandAsync(this, cancellation).ConfigureAwait(false);
			using var scope = lease.Guard();

			try
			{
				await _command.PrepareAsync(cancellation).ConfigureAwait(false);
			}
			catch(DbException exception)
			{
				lease.Observe(exception);
				throw;
			}
		}

		protected override DbParameter CreateDbParameter() => _command.CreateParameter();

		public override object ExecuteScalar() => throw new NotSupportedException();
		public override Task<object> ExecuteScalarAsync(CancellationToken cancellation) =>
			this.Intercepted ? this.InterceptAsync(this.ScalarAsync, cancellation) : this.ScalarAsync(cancellation);

		private Task<object> ScalarAsync(CancellationToken cancellation) => _session._isAborted == null ?
			this.ExecuteAsync(_command.ExecuteScalarAsync, cancellation) : this.ExecuteScalarCoreAsync(cancellation);

		private async Task<object> ExecuteScalarCoreAsync(CancellationToken cancellation)
		{
			var lease = await _session.PrepareCommandAsync(this, cancellation).ConfigureAwait(false);
			if(!lease.ObservesTransaction)
			{
				await using var external = lease;
				using var guard = lease.Guard();
				_interception?.Ready();
				using var measurement = _interception?.Measure() ?? default;
				return await _command.ExecuteScalarAsync(cancellation).ConfigureAwait(false);
			}

			// 标量转换失败时，提供程序的隐式处置可能吞掉后续语句的事务错误。
			this.ExecutionFailure = null;
			var reader = await this.OpenReaderAsync(ValueTask.FromResult(lease), CommandBehavior.Default, cancellation, true).ConfigureAwait(false);
			object value;

			try
			{
				using var scope = new Reading(reader);
				value = await scope.ReadAsync(cancellation).ConfigureAwait(false) ? reader.GetValue(0) : null;

				while(await scope.NextResultAsync(cancellation).ConfigureAwait(false))
				{
				}
			}
			catch(Exception exception)
			{
				await ReleaseReaderAsync(reader, null, exception, owner: this).ConfigureAwait(false);
				throw;
			}

			await ReleaseReaderAsync(reader, null, owner: this).ConfigureAwait(false);
			return value;
		}

		public override int ExecuteNonQuery() => throw new NotSupportedException();
		public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellation) =>
			this.Intercepted ? this.InterceptAsync(this.NonQueryAsync, cancellation, true) : this.NonQueryAsync(cancellation);

		private Task<int> NonQueryAsync(CancellationToken cancellation) => this.ExecuteAsync(_command.ExecuteNonQueryAsync, cancellation);

		protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();
		protected override Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellation)
		{
			this.ExecutionFailure = null;
			return this.Intercepted ? this.InterceptAsync(token => this.ReaderAsync(behavior, token), cancellation) : this.ReaderAsync(behavior, cancellation);
		}

		private Task<DbDataReader> ReaderAsync(CommandBehavior behavior, CancellationToken cancellation) =>
			this.OpenReaderAsync(_session.PrepareCommandAsync(this, cancellation, reader: true), behavior, cancellation);

		private async Task<T> InterceptAsync<T>(Func<CancellationToken, Task<T>> execute, CancellationToken cancellation, bool nonQuery = false)
		{
			this.ExecutionFailure = null;
			var interception = _interception = new Interception(_context, _session.Source.Driver.Name, this, cancellation);
			T result;

			try
			{
				await interception.EnterAsync().ConfigureAwait(false);
				result = await execute(cancellation).ConfigureAwait(false);

				if(nonQuery && result is int count && count >= 0)
					interception.Affected = count;
			}
			catch(Exception exception)
			{
				if(!this.Managed)
				{
					_interception = null;
					await interception.FinishAsync(exception).ConfigureAwait(false);
				}

				throw;
			}

			// 内置执行器在完成回填后统一通知。外部执行器直接使用会话命令，读取器接管自己的终结通知。
			if(!this.Managed)
			{
				_interception = null;

				if(result is not SessionReader)
					await interception.FinishAsync().ConfigureAwait(false);
			}

			return result;
		}

		private async Task<DbDataReader> OpenReaderAsync(ValueTask<ConnectionLease> pending, CommandBehavior behavior, CancellationToken cancellation, bool scalar = false)
		{
			var lease = await pending.ConfigureAwait(false);

			try
			{
				//构建会话数据读取器，由读取器接管连接租约
				using var scope = lease.Guard();
				_interception?.Ready();

				try
				{
					DbDataReader reader;

					using(_interception?.Measure() ?? default)
						reader = await _command.ExecuteReaderAsync(behavior & ~CommandBehavior.CloseConnection, cancellation).ConfigureAwait(false);

					var result = new SessionReader(reader, lease, _session._fieldConverter) { Interception = _interception, Scalar = scalar };

					if(lease.Session?._ambient != null)
					{
						try { _session.Attach(result); }
						catch(Exception error)
						{
							await ReleaseAfterFailureAsync(reader, error, this).ConfigureAwait(false);
							throw;
						}
					}

					return result;
				}
				catch(DbException exception)
				{
					// 驱动判定仍依赖当前租约，不能在回调中反向等待事务终结。
					lease.Observe(exception);
					throw;
				}
			}
			catch(Exception exception)
			{
				await ReleaseAfterFailureAsync(lease, exception, this).ConfigureAwait(false);
				throw;
			}
		}

		private async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> execute, CancellationToken cancellation)
		{
			await using var lease = await _session.PrepareCommandAsync(this, cancellation).ConfigureAwait(false);
			using var scope = lease.Guard();

			_interception?.Ready();

			try
			{
				using var measurement = _interception?.Measure() ?? default;
				return await execute(cancellation).ConfigureAwait(false);
			}
			catch(DbException exception)
			{
				lease.Observe(exception);
				throw;
			}
		}
		#endregion

		#region 处置方法
		protected override void Dispose(bool disposing)
		{
			if(disposing && _disposal?.Task.IsCompletedSuccessfully != true)
				throw new NotSupportedException();

			base.Dispose(false);
		}

		public override ValueTask DisposeAsync()
		{
			TaskCompletionSource disposal;

			lock(_activity)
			{
				if(_disposal != null)
				{
					if(!_disposal.Task.IsCompleted && _activity.IsEntered)
						return ValueTask.FromException(new InvalidOperationException(Properties.Resources.DataSession_SelfWait_Message));

					return new ValueTask(_disposal.Task);
				}

				_disposal = disposal = new(TaskCreationOptions.RunContinuationsAsynchronously);
			}

			_ = this.DisposeCoreAsync(disposal);
			return new ValueTask(disposal.Task);
		}

		private async Task DisposeCoreAsync(TaskCompletionSource disposal)
		{
			try
			{
				using var scope = _activity.Enter();
				await _command.DisposeAsync().ConfigureAwait(false);
				GC.SuppressFinalize(this);
				disposal.TrySetResult();
			}
			catch(Exception exception)
			{
				disposal.TrySetException(exception);
			}
		}
		#endregion
	}
}
