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
using System.IO;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;

using Zongsoft.Common;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.Common;

partial class DataSession
{
	#region 读取保护
	internal static Func<DbColumn, Field> GetFieldConverter(DbDataReader reader) => (reader as SessionReader)?.FieldConverter;

	// 会话读取器在读取保护内完成架构查询和回退，避免在保护范围外访问原生列信息。
	internal static Task<ReadOnlyCollection<DbColumn>> GetColumnSchemaAsync(DbDataReader reader, CancellationToken cancellation) =>
		reader is SessionReader ? reader.GetColumnSchemaAsync(cancellation) : DataReaderExtension.GetSchemaAsync(reader, cancellation);

	// 扩展点可以使用读取器，但不能通过继承执行上下文取得跳过互斥检查的权限。
	internal static IDisposable GuardReader(DbDataReader reader) => (reader as SessionReader)?.Guard();

	// 模拟回填只接管仍在进行的共享读取，读取器和命令仍由返回值特性释放。
	internal static async ValueTask FinishReadAsync(DbDataReader reader, Exception cause = null)
	{
		if(reader is not SessionReader wrapped || wrapped.GetPendingRead() is not { } pending)
			return;

		try
		{
			await pending.ConfigureAwait(false);
		}
		catch(Exception exception) when(cause != null && !ReferenceEquals(cause, exception))
		{
			throw new AggregateException(cause, exception);
		}

		if(cause == null)
			throw new InvalidOperationException(Properties.Resources.DataSession_ReaderBusy_Message);
	}

	// 仅用于独立的异步读取方法，在方法退出时恢复调用方上下文。范围不可跨越 yield。
	internal struct Reading : IDisposable
	{
		private readonly DbDataReader _reader;
		private readonly IDisposable _scope;
		private SessionReader _owner;
		private readonly ConnectionLease _observer;
		private readonly SessionReader _measured;

		internal Reading(DbDataReader reader)
		{
			if(reader is SessionReader wrapped)
			{
				_scope = wrapped.BeginRead();
				_owner = _scope == null ? null : wrapped;
				_reader = wrapped.Inner;
				_observer = wrapped.Observer;
				_measured = wrapped.Interception == null ? null : wrapped;
			}
			else
				_reader = reader;
		}

		public Task<bool> ReadAsync(CancellationToken cancellation) =>
			_measured == null && _observer == null && _owner?.IsTracked != true ? _reader.ReadAsync(cancellation) : this.ReadAsync(false, cancellation);
		public Task<bool> NextResultAsync(CancellationToken cancellation) =>
			_measured == null && _observer == null && _owner?.IsTracked != true ? _reader.NextResultAsync(cancellation) : this.ReadAsync(true, cancellation);

		// 只认本连接的读取错误。填充器、分页回调等可能使用其他连接。
		private async Task<bool> ReadAsync(bool next, CancellationToken cancellation)
		{
			try
			{
				if(_measured != null)
					return await _measured.MoveAsync(next, cancellation).ConfigureAwait(false);

				var result = await (next ? _reader.NextResultAsync(cancellation) : _reader.ReadAsync(cancellation)).ConfigureAwait(false);
				_owner.SetPosition(!next && result);
				return result;
			}
			catch(DbException exception)
			{
				_observer?.Observe(exception);
				throw;
			}
		}

		public void Dispose()
		{
			var owner = _owner;

			if(owner == null)
				return;

			_owner = null;
			_scope.Dispose();
			owner.EndRead();
		}
	}
	#endregion

	private sealed class SessionReader : DbDataReader, IDbColumnSchemaGenerator
	{
		#region 成员字段
		// 空闲时为 null 或已完成的读取任务。READING 表示内部读取范围或尚未返回任务的提供程序调用。
		private static readonly object READING = new();
		private static readonly object CLOSING = new();
		private object _state;
		private readonly Scoper _activity = new();
		private TaskCompletionSource _disposal;
		private TaskCompletionSource<Task> _handoff;
		private ConnectionLease _lease;
		private DbDataReader _reader;
		private bool _positioned;
		private ExceptionDispatchInfo _bufferFailure;
		private readonly bool _borrowed;
		#endregion

		#region 构造函数
		internal SessionReader(DbDataReader reader, ConnectionLease lease, Func<DbColumn, Field> converter, bool borrowed = false)
		{
			this.FieldConverter = converter;
			_borrowed = borrowed;
			_reader = reader ?? throw new ArgumentNullException(nameof(reader));
			_lease = lease ?? throw new ArgumentNullException(nameof(lease));
		}
		#endregion

		#region 内部方法
		internal DbDataReader Inner => _reader;
		internal Func<DbColumn, Field> FieldConverter { get; }
		internal Interception Interception { get; init; }
		internal bool Scalar { get; init; }
		internal Interception.Measurement Measure() => _reader is BufferedReader ? default : this.Interception?.Measure(!this.Scalar) ?? default;
		internal bool IsTracked => !_borrowed && _lease?.Session?.InTransaction == true;
		internal void SetPosition(bool positioned) => _positioned = positioned;

		internal async ValueTask BufferAsync(CancellationToken cancellation)
		{
			cancellation.ThrowIfCancellationRequested();
			using var scope = this.BeginRead();

			try
			{
				if(_reader is BufferedReader)
					return;

				var source = _reader;

				try
				{
					_reader = await BufferedReader.CreateAsync(source, _positioned, this, cancellation).ConfigureAwait(false);
				}
				catch(Exception error)
				{
					_bufferFailure = ExceptionDispatchInfo.Capture(error);
					_lease.Observe(error);
					_lease.Session.Invalidate(error);
					throw;
				}

				try
				{
					using var measurement = this.Interception?.Measure(!this.Scalar) ?? default;
					await source.DisposeAsync().ConfigureAwait(false);
				}
				catch(Exception error)
				{
					_lease.Session.Invalidate(error);
					throw;
				}
				finally
				{
					_lease.Session.Detach(this, false);
					await _lease.DisposeAsync().ConfigureAwait(false);
				}
			}
			finally { this.EndRead(); }
		}

		internal async Task<bool> MoveAsync(bool next, CancellationToken cancellation)
		{
			bool result;

			using(this.Measure())
				result = await (next ? _reader.NextResultAsync(cancellation) : _reader.ReadAsync(cancellation)).ConfigureAwait(false);

			if(!this.Scalar)
				this.Interception?.Record(next, result);

			_positioned = !next && result;
			return result;
		}
		internal ConnectionLease Observer => _lease?.ObservesTransaction == true ? _lease : null;
		internal AggregateException InputFailure { get; set; }
		internal AggregateException CleanupFailure { get; private set; }
		internal Exception DrainFailure { get; private set; }
		private bool RequiresTracking => _lease is not { Session: null } || Volatile.Read(ref _state) == CLOSING || this.Interception != null;

		internal IDisposable Guard() => _lease?.Session?.Enter(_activity);

		internal IDisposable BeginRead() => this.Acquire()?.Enter(_activity);

		private DataSession Acquire()
		{
			var lease = _lease;
			ObjectDisposedException.ThrowIf(lease == null, this);
			_bufferFailure?.Throw();

			if(lease.Session == null)
			{
				ObjectDisposedException.ThrowIf(Volatile.Read(ref _state) == CLOSING, this);
				return null;
			}

			if(!this.TryEnter(READING))
			{
				ObjectDisposedException.ThrowIf(Volatile.Read(ref _state) == CLOSING, this);
				throw new InvalidOperationException(Properties.Resources.DataSession_ReaderBusy_Message);
			}

			return lease.Session;
		}

		private bool TryEnter(object value)
		{
			var state = Interlocked.CompareExchange(ref _state, value, null);
			return state == null || state is Task { IsCompleted: true } && Interlocked.CompareExchange(ref _state, value, state) == state;
		}

		internal void EndRead(Task read = null)
		{
			// 读取与收回并发时，收回方持有 _activity，负责安装一次性的任务交接信号。
			if(Interlocked.CompareExchange(ref _state, read is { IsCompleted: false } ? read : null, READING) != READING)
			{
				lock(_activity)
				{
					_handoff.SetResult(read ?? Task.CompletedTask);
					_handoff = null;
				}
			}
		}

		internal Task GetPendingRead()
		{
			lock(_activity)
				return this.TakeRead(false);
		}

		// 在 _activity 内调用。借用读取器时用交接任务保持忙状态，直到原任务完成。
		private Task TakeRead(bool closing)
		{
			var state = closing ? Interlocked.Exchange(ref _state, CLOSING) : Volatile.Read(ref _state);
			if(state == READING)
			{
				var handoff = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
				var pending = handoff.Task.Unwrap();

				if(closing || (state = Interlocked.CompareExchange(ref _state, pending, READING)) == READING)
				{
					_handoff = handoff;
					return pending;
				}
			}

			return state is Task { IsCompleted: false } read ? read : null;
		}
		#endregion

		#region 重写属性
		public override object this[int ordinal] => _reader[ordinal];
		public override object this[string name] => _reader[name];
		public override int Depth => _reader.Depth;
		public override int FieldCount => _reader.FieldCount;
		public override bool HasRows
		{
			get
			{
				// MySqlConnector 可能在 HasRows 中同步读取第一行。
				if(this.Observer is not { } observer)
					return _reader.HasRows;

				using var scope = this.BeginRead();

				try
				{
					return _reader.HasRows;
				}
				catch(DbException exception)
				{
					observer.Observe(exception);
					throw;
				}
				finally { this.EndRead(); }
			}
		}
		public override bool IsClosed => _reader.IsClosed;
		public override int RecordsAffected => _reader.RecordsAffected;
		public override int VisibleFieldCount => _reader.VisibleFieldCount;
		#endregion

		#region 重写方法
		public override DataTable GetSchemaTable()
		{
			using var scope = new Reading(this);
			return _reader.GetSchemaTable();
		}

		public override Task<DataTable> GetSchemaTableAsync(CancellationToken cancellation = default) =>
			this.RequiresTracking ? this.ReadCoreAsync(0, static (reader, _, token) => reader.GetSchemaTableAsync(token), cancellation) :
				_reader.GetSchemaTableAsync(cancellation);

		public ReadOnlyCollection<DbColumn> GetColumnSchema()
		{
			using var scope = new Reading(this);

			try { return _reader.GetColumnSchema(); }
			catch(NotSupportedException) { return DataReaderExtension.GetBasicSchema(_reader); }
		}

		public override Task<ReadOnlyCollection<DbColumn>> GetColumnSchemaAsync(CancellationToken cancellation = default) =>
			this.RequiresTracking ? this.ReadCoreAsync(0, static (reader, _, token) => DataReaderExtension.GetSchemaAsync(reader, token), cancellation) :
				DataReaderExtension.GetSchemaAsync(_reader, cancellation);

		public override bool GetBoolean(int ordinal) => _reader.GetBoolean(ordinal);
		public override byte GetByte(int ordinal) => _reader.GetByte(ordinal);
		public override long GetBytes(int ordinal, long offset, byte[] buffer, int bufferOffset, int length) => _reader.GetBytes(ordinal, offset, buffer, bufferOffset, length);
		public override char GetChar(int ordinal) => _reader.GetChar(ordinal);
		public override long GetChars(int ordinal, long offset, char[] buffer, int bufferOffset, int length) => _reader.GetChars(ordinal, offset, buffer, bufferOffset, length);
		public override DateTime GetDateTime(int ordinal) => _reader.GetDateTime(ordinal);
		public override decimal GetDecimal(int ordinal) => _reader.GetDecimal(ordinal);
		public override double GetDouble(int ordinal) => _reader.GetDouble(ordinal);
		public override float GetFloat(int ordinal) => _reader.GetFloat(ordinal);
		public override Guid GetGuid(int ordinal) => _reader.GetGuid(ordinal);
		public override short GetInt16(int ordinal) => _reader.GetInt16(ordinal);
		public override int GetInt32(int ordinal) => _reader.GetInt32(ordinal);
		public override long GetInt64(int ordinal) => _reader.GetInt64(ordinal);
		public override string GetString(int ordinal) => _reader.GetString(ordinal);
		public override Stream GetStream(int ordinal) => _reader.GetStream(ordinal);
		public override object GetValue(int ordinal) => _reader.GetValue(ordinal);
		public override int GetValues(object[] values) => _reader.GetValues(values);
		public override string GetName(int ordinal) => _reader.GetName(ordinal);
		public override int GetOrdinal(string name) => _reader.GetOrdinal(name);
		public override string GetDataTypeName(int ordinal) => _reader.GetDataTypeName(ordinal);
		public override Type GetFieldType(int ordinal) => _reader.GetFieldType(ordinal);
		public override T GetFieldValue<T>(int ordinal) => _reader.GetFieldValue<T>(ordinal);

		public override Task<T> GetFieldValueAsync<T>(int ordinal, CancellationToken cancellationToken) =>
			this.RequiresTracking ? this.ReadCoreAsync(ordinal, static (reader, index, token) => reader.GetFieldValueAsync<T>(index, token), cancellationToken) :
				_reader.GetFieldValueAsync<T>(ordinal, cancellationToken);

		public override TextReader GetTextReader(int ordinal) => _reader.GetTextReader(ordinal);
		public override IEnumerator GetEnumerator() => throw new NotSupportedException();
		public override bool IsDBNull(int ordinal) => _reader.IsDBNull(ordinal);
		public override bool NextResult() => throw new NotSupportedException();

		public override Task<bool> NextResultAsync(CancellationToken cancellation) =>
			this.RequiresTracking ? this.ReadCoreAsync(0, (reader, _, token) => this.MoveAsync(true, token), cancellation) :
			_reader.NextResultAsync(cancellation);

		public override bool Read() => throw new NotSupportedException();

		public override Task<bool> ReadAsync(CancellationToken cancellation) =>
			this.RequiresTracking ? this.ReadCoreAsync(0, (reader, _, token) => this.MoveAsync(false, token), cancellation) :
			_reader.ReadAsync(cancellation);

		public override Task<bool> IsDBNullAsync(int ordinal, CancellationToken cancellation) =>
			this.RequiresTracking ? this.ReadCoreAsync(ordinal, static (reader, index, token) => reader.IsDBNullAsync(index, token), cancellation) : _reader.IsDBNullAsync(ordinal, cancellation);

		private Task<T> ReadCoreAsync<T>(int ordinal, Func<DbDataReader, int, CancellationToken, Task<T>> read, CancellationToken cancellation)
		{
			DataSession session;

			try
			{
				session = this.Acquire();
			}
			catch(Exception exception)
			{
				return Task.FromException<T>(exception);
			}

			// 发布扩展点实际取得的任务。框架接管尚未完成的读取时直接等待同一个任务。
			var task = InvokeAsync(this, session, ordinal, read, cancellation);
			if(session != null)
				this.EndRead(task);

			return task;

			static async Task<T> InvokeAsync(SessionReader owner, DataSession session, int ordinal, Func<DbDataReader, int, CancellationToken, Task<T>> read, CancellationToken cancellation)
			{
				using var scope = session?.Enter(owner._activity);

				try
				{
					return await read(owner._reader, ordinal, cancellation).ConfigureAwait(false);
				}
				catch(Exception exception)
				{
					if(!owner.Scalar && owner.Interception is { Managed: false } interception)
						interception.Fail(exception);

					if(session != null)
						owner._lease.Observe(exception);

					throw;
				}
			}
		}
		#endregion

		#region 关闭方法
		public override void Close()
		{
			if(_disposal?.Task.IsCompletedSuccessfully != true)
				throw new NotSupportedException();
		}

		public override Task CloseAsync() => this.DisposeAsync().AsTask();

		protected override void Dispose(bool disposing)
		{
			if(disposing)
				this.Close();

			base.Dispose(false);
		}

		public override ValueTask DisposeAsync() => this.CloseAsync(false, out _);

		internal ValueTask CloseAsync(bool reclaim, out Task<Exception> readResult)
		{
			TaskCompletionSource disposal;
			Task pending = null;
			readResult = null;

			lock(_activity)
			{
				if(!reclaim && _activity.IsEntered && _disposal?.Task.IsCompleted != true)
					return ValueTask.FromException(new InvalidOperationException(Properties.Resources.DataSession_ReaderBusy_Message));

				if(_disposal != null)
					return ConnectionLease.WaitForDisposalAsync(_lease, _disposal.Task);

				if(reclaim)
					pending = this.TakeRead(true);
				else if(!this.TryEnter(CLOSING))
					return ValueTask.FromException(new InvalidOperationException(Properties.Resources.DataSession_ReaderBusy_Message));

				_disposal = disposal = new(TaskCreationOptions.RunContinuationsAsynchronously);
			}

			var completion = this.DisposeCoreAsync(disposal, pending);
			if(pending != null)
				readResult = completion;

			return new ValueTask(disposal.Task);
		}

		private async Task<Exception> DisposeCoreAsync(TaskCompletionSource disposal, Task pending)
		{
			// 单独交还遗留读取的结果，重复处置只共享资源清理的结果。
			Exception error = null;
			if(pending != null)
			{
				try
				{
					await pending.ConfigureAwait(false);
				}
				catch(Exception exception)
				{
					error = exception;
				}
			}

			List<Exception> failures = null;

			using(_lease.Guard(releasing: true))
			{
				using var measurement = this.Measure();
				// 有些提供程序在处置时会跳过剩余结果中的错误。即使首个结果转换失败，也必须观察事务中止。
				if(_lease.ObservesTransaction && _reader is not BufferedReader)
				{
					try
					{
						while(!_reader.IsClosed && await _reader.NextResultAsync(CancellationToken.None).ConfigureAwait(false))
						{
						}
					}
					catch(Exception exception)
					{
						// 切换结果集仍是执行过程的一部分，处置本身的异常不能冒充读取错误。
						this.DrainFailure = GetExecutionError(exception);
						_lease.Observe(exception);
						AddFailure(ref failures, exception);
					}
				}

				try
				{
					await _reader.DisposeAsync().ConfigureAwait(false);
				}
				catch(Exception exception)
				{
					_lease.Observe(exception);
					AddFailure(ref failures, exception);
				}
			}

			try
			{
				// 模拟返回值的原生租约仍由驱动持有，读取器关闭后还要在同一连接上清理临时表。
				if(!_borrowed && _reader is not BufferedReader)
					await _lease.DisposeAsync().ConfigureAwait(false);
			}
			catch(Exception exception)
			{
				AddFailure(ref failures, exception);
			}

			if(this.IsTracked)
				_lease.Session.Detach(this, true);

			lock(_activity)
				_lease = null;

			if(!this.Scalar && this.Interception is { Managed: false } interception)
			{
				using var scope = _activity.Enter();
				failures = await interception.CompleteAsync(failures).ConfigureAwait(false);
			}

			GC.SuppressFinalize(this);

			if(failures == null)
				disposal.TrySetResult();
			else if(failures.Count == 1)
				disposal.TrySetException(failures[0]);
			else
				disposal.TrySetException(this.CleanupFailure = new AggregateException(failures));

			return error;
		}
		#endregion
	}
}
