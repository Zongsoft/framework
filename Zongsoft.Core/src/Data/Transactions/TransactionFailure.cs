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

/// <summary>表示事务终结期间的一项故障。</summary>
public sealed class TransactionFailure
{
	#region 构造函数
	/// <summary>初始化一项事务终结故障。</summary>
	/// <param name="kind">故障的种类。</param>
	/// <param name="exception">原始异常或保留原始异常的转换结果。</param>
	/// <param name="source">故障来源的标识，未提供时为空。</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind" /> 不是有效的故障种类。</exception>
	/// <exception cref="ArgumentNullException"><paramref name="exception" /> 为空。</exception>
	public TransactionFailure(TransactionFailureKind kind, Exception exception, string source = null) : this(kind, exception, source, null) { }
	internal TransactionFailure(TransactionFailureKind kind, Exception exception, string source, int? index)
	{
		if(!Enum.IsDefined(kind))
			throw new ArgumentOutOfRangeException(nameof(kind));

		this.Kind = kind;
		this.Exception = exception ?? throw new ArgumentNullException(nameof(exception));
		this.Source = source;
		this.Index = index;
	}
	#endregion

	#region 公共属性
	/// <summary>获取故障的种类。</summary>
	public TransactionFailureKind Kind { get; }

	/// <summary>获取原始异常或保留原始异常的转换结果。</summary>
	public Exception Exception { get; }

	/// <summary>获取故障来源的标识，例如参与者、资源或回调方法的名称。</summary>
	public string Source { get; }
	#endregion

	#region 内部属性
	//根事务报告故障时，按登记顺序或完成通知的订阅顺序定位故障来源。
	internal int? Index { get; }
	internal bool IsPrimary => this.Kind is TransactionFailureKind.Decision or TransactionFailureKind.Commit or TransactionFailureKind.Rollback;
	#endregion
}
