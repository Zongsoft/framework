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

/// <summary>管理指定数据源的数据连接及其连接故障保护。</summary>
public sealed partial class DataConnector
{
	#region 公共事件
	/// <summary>当真实物理连接建立失败时发生。</summary>
	/// <remarks>熔断期间被快速拒绝的连接请求不会重复触发该事件。</remarks>
	public event Func<object, DataConnectionFailureEventArgs, CancellationToken, ValueTask> Failed;
	#endregion

	#region 成员字段
	private readonly IDataSource _source;
	private readonly CircuitBreaker _breaker;
	private readonly SemaphoreSlim _semaphore;
	private readonly Scoper _connecting = new();
	#endregion

	#region 构造函数
	internal DataConnector(IDataSource source, CircuitBreakerOptions options = null, TimeProvider timeProvider = null)
	{
		_source = source ?? throw new ArgumentNullException(nameof(source));
		_breaker = new CircuitBreaker(source, options, timeProvider);
		_breaker.Failed += this.OnFailedAsync;

		/*
		 * 数据源发生故障时，高并发请求可能在首个失败结果返回前同时进入底层提供程序，
		 * 因此这里将连接建立串行化；首个失败会打开内部保护器，后续等待者不会再触发物理连接。
		 */
		_semaphore = new SemaphoreSlim(1, 1);
	}
	#endregion

	#region 公共属性
	/// <summary>获取当前连接器所属的数据源。</summary>
	public IDataSource Source => _source;
	#endregion

	#region 内部属性
	internal CircuitBreaker Breaker => _breaker;

	// 连接回调不能等待另一个已排队申请此连接器的会话。
	internal bool IsConnecting => _connecting.IsEntered;
	#endregion

	#region 内部方法
	internal DbConnection CreateConnection() => _source.Driver.CreateConnection(_source.ConnectionString);
	#endregion

	#region 公共方法
	/// <summary>异步创建并打开当前数据源的数据连接。</summary>
	/// <param name="cancellation">指定的取消标记。</param>
	/// <returns>返回表示异步操作的任务，其结果为已打开的数据连接。</returns>
	public Task<DbConnection> ConnectAsync(CancellationToken cancellation = default) => this.ConnectAsync(null, cancellation);
	internal async Task<DbConnection> ConnectAsync(DbCommand command, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();
		_breaker.EnsureAvailable();

		if(this.IsConnecting)
			throw new InvalidOperationException(Properties.Resources.DataSession_SelfWait_Message);

		var connection = this.CreateConnection();

		try
		{
			await this.OpenAsync(connection, cancellation).ConfigureAwait(false);
			return connection;
		}
		catch(Exception exception)
		{
			if(connection != null)
				await DataSession.ReleaseAfterFailureAsync(connection, exception, command).ConfigureAwait(false);

			throw;
		}
	}

	/// <summary>使用指定的连接函数异步建立原生数据连接。</summary>
	/// <typeparam name="TResult">指定原生连接的类型。</typeparam>
	/// <param name="connector">指定的异步连接函数。</param>
	/// <param name="cancellation">指定的取消标记。</param>
	/// <returns>返回表示异步操作的任务，其结果为建立的原生数据连接。</returns>
	/// <remarks>连接函数执行期间占用当前连接器。函数内不得等待仍可能通过该连接器取得连接的会话或事务终结。</remarks>
	public async Task<TResult> ConnectAsync<TResult>(Func<CancellationToken, Task<TResult>> connector, CancellationToken cancellation = default)
	{
		if(connector == null)
			throw new ArgumentNullException(nameof(connector));

		cancellation.ThrowIfCancellationRequested();
		_breaker.EnsureAvailable();

		if(this.IsConnecting)
			throw new InvalidOperationException(Properties.Resources.DataSession_SelfWait_Message);

		using var scope = _connecting.Enter();
		return await _breaker.ExecuteAsync(_semaphore, connector, cancellation).ConfigureAwait(false);
	}

	/// <summary>异步打开指定的数据连接。</summary>
	/// <param name="connection">指定要打开的数据连接。</param>
	/// <param name="cancellation">指定的取消标记。</param>
	/// <returns>返回表示异步操作的任务。</returns>
	public async Task OpenAsync(DbConnection connection, CancellationToken cancellation = default)
	{
		if(connection == null)
			throw new ArgumentNullException(nameof(connection));

		if(connection.State == ConnectionState.Open)
			return;

		await this.ConnectAsync(async token =>
		{
			if(connection.State == ConnectionState.Open)
				return connection;

			if(connection.State == ConnectionState.Broken)
				await connection.CloseAsync().ConfigureAwait(false);

			await connection.OpenAsync(token).ConfigureAwait(false);
			return connection;
		}, cancellation).ConfigureAwait(false);
	}
	#endregion

	#region 私有方法
	private async ValueTask OnFailedAsync(object sender, DataConnectionFailureEventArgs failure, CancellationToken cancellation)
	{
		var handlers = this.Failed;

		if(handlers != null)
		{
			foreach(Func<object, DataConnectionFailureEventArgs, CancellationToken, ValueTask> handler in handlers.GetInvocationList())
			{
				try
				{
					await handler(this, failure, cancellation).ConfigureAwait(false);
				}
				catch
				{
					//连接故障订阅者不能影响数据连接操作
				}
			}
		}

		if(!failure.ExceptionHandled)
			await TransactionContext.SuppressAsync(() => ReportAsync(failure, cancellation)).ConfigureAwait(false);
	}

	private static async ValueTask ReportAsync(DataConnectionFailureEventArgs failure, CancellationToken cancellation)
	{
		try
		{
			var format = failure.IsSuspended ?
				Properties.Resources.DataConnector_ConnectionFailed_Suspended_Message :
				Properties.Resources.DataConnector_ConnectionFailed_Message;

			var message = string.Format(
				format,
				failure.Source.Name,
				failure.Source.Driver?.Name,
				failure.FailureCount,
				failure.RetryAt?.ToLocalTime());

			await Zongsoft.Diagnostics.Logging.GetLogging<DataConnector>().ErrorAsync(message, failure.Exception, cancellation).ConfigureAwait(false);
		}
		catch
		{
			//默认日志处理不能掩盖原始连接异常
		}
	}
	#endregion
}
