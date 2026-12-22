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

namespace Zongsoft.Data.Transactions;

/// <summary>为登记的数据库会话跟踪尚未结束的活动。</summary>
public sealed class EnlistmentContext
{
	private readonly TransactionContext _root;

	internal EnlistmentContext(TransactionContext root, Common.Scoper execution)
	{
		_root = root;
		this.Execution = execution;
	}

	/// <summary>标记会话回调的执行范围，防止回调等待自身的事务决议。</summary>
	public Common.Scoper Execution { get; }

	/// <summary>在根事务接受终结决议之前登记活动。释放返回的对象即可注销活动。</summary>
	/// <returns>表示活动生命周期的对象。</returns>
	public IDisposable Enter() => _root.EnterActivity();
}
