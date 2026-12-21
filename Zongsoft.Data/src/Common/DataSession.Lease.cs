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
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

using Zongsoft.Common;

namespace Zongsoft.Data.Common;

partial class DataSession
{
	/// <summary>表示一次数据操作实际使用的数据连接及其关联事务的租约。</summary>
	/// <remarks>释放租约会归还其独占连接或关联的会话活动。</remarks>
	public sealed class ConnectionLease : IAsyncDisposable
	{
		#region 成员字段
		private readonly Scoper _activity = new();
		private TaskCompletionSource _disposal;
		private readonly LeaseKind _kind;
		private readonly DataSession _session;
		#endregion

		#region 构造函数
		internal ConnectionLease(DbConnection connection)
		{
			_kind = LeaseKind.Owned;
			this.Connection = connection ?? throw new ArgumentNullException(nameof(connection));
		}

		internal ConnectionLease(DbConnection connection, DbTransaction transaction)
		{
			_kind = LeaseKind.External;
			this.Connection = connection ?? throw new ArgumentNullException(nameof(connection));
			this.Transaction = transaction;
		}

		internal ConnectionLease(DataSession session, DbConnection connection, DbTransaction transaction, LeaseKind kind)
		{
			_session = session ?? throw new ArgumentNullException(nameof(session));
			_kind = kind;
			this.Connection = connection ?? throw new ArgumentNullException(nameof(connection));
			this.Transaction = transaction;
		}
		#endregion

		#region 公共属性
		/// <summary>获取本次数据操作实际使用的数据连接。</summary>
		public DbConnection Connection { get; }

		/// <summary>获取本次数据操作关联的数据事务。</summary>
		public DbTransaction Transaction { get; }
		#endregion

		#region 内部属性
		internal DataSession Session => _session;
		internal bool ObservesTransaction => this.Transaction != null && _session?.ObservesTransaction == true;
		internal bool IsOperationLease => _kind == LeaseKind.Native && _session._owner != null && Volatile.Read(ref _disposal) == null;
		#endregion

		#region 内部方法
		// 在归还活动计数之前记录故障。终结可能已经在等待最后一个租约。
		internal void Observe(Exception exception)
		{
			if(exception is not DbException error || !this.ObservesTransaction)
				return;

			try
			{
				if(_session._isAborted(this.Transaction, error))
					_session.Invalidate(error);
			}
			catch(Exception failure)
			{
				// 判定失败也不能中断资源释放或放行提交。
				_session.Invalidate(ReferenceEquals(error, failure) ? error : new AggregateException(error, failure));
			}
		}

		internal IDisposable Guard(bool releasing = false) => _session != null ? _session.Enter(_activity) : releasing ? _activity.Enter() : null;
		#endregion

		#region 释放资源
		// 最后一个租约及其读取器会等待会话终结，提供程序回调不能再等它们释放。
		internal static ValueTask WaitForDisposalAsync(ConnectionLease lease, Task disposal) =>
			!disposal.IsCompleted && lease != null && (lease._activity.IsEntered || lease._session?._finishing.IsEntered == true) ?
				ValueTask.FromException(new InvalidOperationException(Properties.Resources.DataSession_SelfWait_Message)) :
				new(disposal);

		/// <summary>释放独占连接或归还共享租约，保留外部提供的连接和事务。</summary>
		/// <returns>表示租约释放的异步任务。终结期间归还最后一个共享租约时，此任务还会等待会话终结。</returns>
		public ValueTask DisposeAsync()
		{
			TaskCompletionSource disposal;

			lock(_activity)
			{
				if(_disposal != null)
					return WaitForDisposalAsync(this, _disposal.Task);

				_disposal = disposal = new(TaskCreationOptions.RunContinuationsAsynchronously);
			}

			_ = this.DisposeCoreAsync(disposal);
			return new ValueTask(disposal.Task);
		}

		private async Task DisposeCoreAsync(TaskCompletionSource disposal)
		{
			try
			{
				if(_kind == LeaseKind.Owned)
				{
					using var scope = this.Guard(releasing: true);
					await this.Connection.DisposeAsync().ConfigureAwait(false);
				}
				else if(_session != null)
					await _session.ReleaseAsync(_kind).ConfigureAwait(false);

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
