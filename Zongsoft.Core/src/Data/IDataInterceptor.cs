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

using System.Threading;
using System.Threading.Tasks;

namespace Zongsoft.Data;

/// <summary>拦截一次数据库命令执行。实例可以并发共享，单次执行的状态请存放到拦截上下文。</summary>
public interface IDataInterceptor
{
	/// <summary>命令文本和参数已绑定。可调整命令或通过 OnReady 登记最终检查。</summary>
	/// <param name="context">本次命令与各阶段共享的状态。</param>
	/// <param name="cancellation">异步操作的取消令牌。</param>
	/// <returns>表示本次拦截回调的任务。</returns>
	ValueTask OnExecutingAsync(DataInterceptionContext context, CancellationToken cancellation = default) => default;

	/// <summary>命令成功收尾，已关闭读取器并回填输出参数。此时事务仍可能回滚。</summary>
	/// <param name="context">本次命令与各阶段共享的状态。</param>
	/// <param name="cancellation">异步操作的取消令牌。</param>
	/// <returns>表示本次拦截回调的任务。</returns>
	ValueTask OnExecutedAsync(DataInterceptionContext context, CancellationToken cancellation = default) => default;

	/// <summary>业务结果集就绪，即将读取首行。可检查列架构，请勿移动或关闭读取器。</summary>
	/// <param name="context">本次命令与各阶段共享的状态。</param>
	/// <param name="cancellation">异步操作的取消令牌。</param>
	/// <returns>表示本次拦截回调的任务。</returns>
	ValueTask OnFetchingAsync(DataInterceptionContext context, CancellationToken cancellation = default) => default;

	/// <summary>业务结果集已读完或调用方提前结束枚举。读取失败时仅通知错误。</summary>
	/// <param name="context">本次命令与各阶段共享的状态。</param>
	/// <param name="cancellation">异步操作的取消令牌。</param>
	/// <returns>表示本次拦截回调的任务。</returns>
	ValueTask OnFetchedAsync(DataInterceptionContext context, CancellationToken cancellation = default) => default;

	/// <summary>命令执行或结果处理失败，异常由引擎继续传播。</summary>
	/// <param name="context">本次命令与各阶段共享的状态。</param>
	/// <param name="cancellation">异步操作的取消令牌。</param>
	/// <returns>表示本次拦截回调的任务。</returns>
	ValueTask OnErrorAsync(DataInterceptionContext context, CancellationToken cancellation = default) => default;
}
