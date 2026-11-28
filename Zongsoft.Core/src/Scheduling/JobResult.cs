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

using Zongsoft.Diagnostics;

namespace Zongsoft.Scheduling;

/// <summary>表示一次已知的成功值或失败详情。</summary>
public readonly struct JobResult
{
	private JobResult(object value, Failure failure)
	{
		this.Value = value;
		this.Failure = failure;
	}

	/// <summary>获取成功返回的值，允许为空。</summary>
	public object Value { get; }
	/// <summary>获取失败详情，执行成功时为空。</summary>
	public Failure Failure { get; }

	/// <summary>创建成功结果。</summary>
	/// <param name="value">作业返回值。</param>
	/// <returns>包含该值的成功结果。</returns>
	public static JobResult Success(object value = null) => new(value, null);
	/// <summary>创建失败结果。</summary>
	/// <param name="failure">作业失败详情。</param>
	/// <returns>包含指定失败详情的结果。</returns>
	public static JobResult Fail(Failure failure) => new(null, failure ?? throw new ArgumentNullException(nameof(failure)));
}
