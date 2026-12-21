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

/// <summary>表示事务决议冲突或无法由单个参与者异常表达的事务终结故障。</summary>
public sealed class TransactionException : DataException
{
	#region 构造函数
	/// <summary>使用指定的终结结果和异常信息初始化事务异常。</summary>
	/// <param name="completion">产生异常的事务终结结果。</param>
	/// <param name="message">描述故障的消息。</param>
	/// <param name="innerException">引发当前异常的原始异常，未提供时为空。</param>
	/// <exception cref="ArgumentNullException"><paramref name="completion" /> 为空。</exception>
	public TransactionException(TransactionCompletion completion, string message, Exception innerException = null) : base(message, innerException)
	{
		this.Completion = completion ?? throw new ArgumentNullException(nameof(completion));
	}
	#endregion

	#region 公共属性
	/// <summary>获取关联的事务终结结果。</summary>
	public TransactionCompletion Completion { get; }
	#endregion
}
