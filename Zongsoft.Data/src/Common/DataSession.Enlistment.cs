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

using Zongsoft.Data.Transactions;

namespace Zongsoft.Data.Common;

partial class DataSession
{
	private sealed class Enlistment(DataSession session) : IEnlistment
	{
		public ValueTask<EnlistmentResult> OnEnlistAsync(EnlistmentContext context, CancellationToken cancellation)
		{
			// 提前处置可能已经接受回滚。向根事务交付真实决议和结果，不能用本次请求覆盖它们。
			var completion = context.Phase == EnlistmentPhase.Commit ? Signal.Commit : Signal.Rollback;
			return session.RequestCompletionAsync(completion);
		}
	}
}
