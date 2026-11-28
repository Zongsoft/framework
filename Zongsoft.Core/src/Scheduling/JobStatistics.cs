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

namespace Zongsoft.Scheduling;

/// <summary>表示作业级统计。各项为空表示提供方无法给出该指标。</summary>
public sealed class JobStatistics
{
	/// <summary>获取此作业已触发的总次数。</summary>
	public long? ScheduledCount { get; init; }
	/// <summary>获取最终执行失败的次数。</summary>
	public long? FailedCount { get; init; }
	/// <summary>获取当前正在执行的数量。</summary>
	public int? RunningCount { get; init; }
}
