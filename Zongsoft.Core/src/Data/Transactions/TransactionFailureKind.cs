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

/// <summary>表示事务终结故障的种类。</summary>
public enum TransactionFailureKind
{
	/// <summary>请求与实际决议或结果不一致。</summary>
	Decision,

	/// <summary>执行参与者的提交操作。</summary>
	Commit,

	/// <summary>执行参与者的回滚操作。</summary>
	Rollback,

	/// <summary>将提供程序异常转换为框架异常。</summary>
	Mapping,

	/// <summary>释放事务、连接等资源。</summary>
	Cleanup,

	/// <summary>调用 <see cref="TransactionContext.Completed" /> 事件处理程序。</summary>
	Notification,
}
