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

/// <summary>表示数据库实际的终结状态及导致终结失败的异常。</summary>
/// <param name="status">数据库实际的终结状态。</param>
/// <param name="exception">终结故障，成功时为空。</param>
public readonly struct EnlistmentResult(TransactionStatus status, Exception exception = null)
{
	public TransactionStatus Status { get; } = status;
	public Exception Exception { get; } = exception;
}
