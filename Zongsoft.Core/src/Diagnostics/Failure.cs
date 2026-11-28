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

namespace Zongsoft.Diagnostics;

/// <summary>描述操作失败的原因和相关详情。</summary>
public sealed class Failure
{
	#region 构造函数
	/// <summary>初始化失败实例。</summary>
	/// <param name="exception">失败的异常。</param>
	public Failure(Exception exception = null) : this(0, null, null, exception) { }

	/// <summary>初始化失败实例。</summary>
	/// <param name="reason">失败原因。</param>
	/// <param name="exception">失败的异常。</param>
	public Failure(string reason, Exception exception = null) : this(0, reason, null, exception) { }

	/// <summary>初始化失败实例。</summary>
	/// <param name="code">失败错误码。</param>
	/// <param name="reason">失败原因。</param>
	/// <param name="exception">失败的异常。</param>
	public Failure(int code, string reason, Exception exception = null) : this(code, reason, null, exception) { }

	/// <summary>初始化失败实例。</summary>
	/// <param name="code">失败错误码。</param>
	/// <param name="reason">失败原因。</param>
	/// <param name="message">失败说明。</param>
	/// <param name="exception">失败的异常。</param>
	public Failure(int code, string reason, string message, Exception exception = null)
	{
		if(exception != null)
		{
			if(string.IsNullOrWhiteSpace(reason))
				reason = exception.GetType().Name;
			if(string.IsNullOrWhiteSpace(message))
				message = exception.Message;
		}

		this.Code = code;
		this.Reason = reason;
		this.Message = message;
		this.Exception = exception;
	}
	#endregion

	#region 公共属性
	/// <summary>获取提供方错误码，未提供时为零。</summary>
	public int Code { get; }
	/// <summary>获取失败原因。</summary>
	public string Reason { get; }
	/// <summary>获取失败说明。</summary>
	public string Message { get; }
	/// <summary>获取或设置与失败有关的附加数据。</summary>
	public object State { get; set; }
	/// <summary>获取提供方保留的异常。</summary>
	public Exception Exception { get; }
	#endregion

	#region 重写方法
	public override string ToString()
	{
		if(this.Code == 0)
			return string.IsNullOrEmpty(this.Reason) ? this.Message : $"[{this.Reason}]{this.Message}";
		else
			return string.IsNullOrEmpty(this.Reason) ? $"[{this.Code}]{this.Message}" : $"[{this.Reason}#{this.Code}]{this.Message}";
	}
	#endregion
}
