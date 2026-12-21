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

namespace Zongsoft.Data.Transactions;

/// <summary>表示事务范围的状态。</summary>
public enum TransactionStatus
{
	/// <summary>当前事务范围尚未确定结果。是否已接受终结决议可通过 <see cref="TransactionContext.IsCompletionRequested" /> 判断。</summary>
	Active,

	/// <summary>当前事务范围已确认回滚。</summary>
	Aborted,

	/// <summary>当前事务范围已确认提交。嵌套范围的提交不代表根事务已提交。</summary>
	Committed,

	/// <summary>终结后无法确认整体结果，且没有同时确认提交和回滚的证据。</summary>
	Undetermined,

	/// <summary>已确认部分提交。至少一个参与者已提交，另一个已回滚，其他参与者的结果可能未知。</summary>
	Partial,
}
