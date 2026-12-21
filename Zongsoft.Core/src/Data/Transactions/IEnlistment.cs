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

namespace Zongsoft.Data.Transactions;

/// <summary>表示已登记到根事务、需要在终结时执行提交或回滚的参与者。</summary>
public interface IEnlistment
{
	/// <summary>异步执行事务登记回调。</summary>
	/// <param name="context">事务登记上下文。</param>
	/// <param name="cancellation">异步操作的取消标记。事务决议一经接受，协调器传入 <see cref="CancellationToken.None" />。</param>
	/// <returns>参与者实际接受的决议、事务状态和终结故障。</returns>
	ValueTask<EnlistmentResult> OnEnlistAsync(EnlistmentContext context, CancellationToken cancellation = default);
}
