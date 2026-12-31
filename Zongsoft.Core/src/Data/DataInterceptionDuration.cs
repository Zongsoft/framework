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

namespace Zongsoft.Data;

/// <summary>命令在驱动调用上累计的耗时，不含业务代码消费数据的间隔。</summary>
public readonly struct DataInterceptionDuration(TimeSpan execution, TimeSpan fetching)
{
	/// <summary>获取执行命令的耗时。</summary>
	public TimeSpan Execution { get; } = execution;

	/// <summary>获取读取、切换及关闭读取器的累计耗时。</summary>
	public TimeSpan Fetching { get; } = fetching;

	/// <summary>获取执行和读取的合计耗时。</summary>
	public TimeSpan Elapsed => this.Execution + this.Fetching;
}
