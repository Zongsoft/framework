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

using Zongsoft.Configuration;

namespace Zongsoft.Scheduling;

/// <summary>表示由插件公开的可调度任务。</summary>
public interface ISchedulable
{
	/// <summary>获取任务的稳定名称。</summary>
	string Name { get; }
	/// <summary>获取任务的显示标题。</summary>
	string Title { get; }
	/// <summary>获取任务的调度设置。</summary>
	ISettings Settings { get; }
	/// <summary>获取任务的说明。</summary>
	string Description { get; }
}
