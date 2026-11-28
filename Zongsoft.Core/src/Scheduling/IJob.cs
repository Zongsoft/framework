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

namespace Zongsoft.Scheduling;

/// <summary>表示调度器读取的作业快照。</summary>
public interface IJob
{
	/// <summary>获取任务名称。</summary>
	string Name { get; }
	/// <summary>获取作业在所属调度器中的稳定标识。</summary>
	string Identifier { get; }
	/// <summary>获取作业是否按周期触发。</summary>
	bool IsRecurring { get; }
	/// <summary>获取调度器可确定的作业状态。</summary>
	JobStatus Status { get; }
	/// <summary>获取最近可见的执行结果，尚无结果或提供方无法取得时为空。</summary>
	JobResult? Result { get; }
	/// <summary>获取作业级统计，提供方未提供时为空。</summary>
	JobStatistics Statistics { get; }
	/// <summary>获取最近一次调度的时刻，尚未调度或时刻未知时为空。</summary>
	DateTimeOffset? Timestamp { get; }

	/// <summary>获取周期作业的下次触发时刻。一次性作业或下次时刻未知时返回空。</summary>
	/// <returns>下次周期触发时刻，或为空。</returns>
	DateTimeOffset? GetNextOccurrence();
}
