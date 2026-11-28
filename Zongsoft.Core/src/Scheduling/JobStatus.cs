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

/// <summary>表示调度器可观察到的作业状态。</summary>
public enum JobStatus
{
	/// <summary>提供方无法确定当前状态。</summary>
	Unknown = 0,
	/// <summary>等待执行，包括等待触发、排队及等待重试。</summary>
	Pending,
	/// <summary>正在执行。</summary>
	Running,
	/// <summary>执行成功。</summary>
	Succeed,
	/// <summary>调度或执行失败。</summary>
	Failed,
	/// <summary>作业已删除，提供方仍保留其状态。</summary>
	Deleted,
}
