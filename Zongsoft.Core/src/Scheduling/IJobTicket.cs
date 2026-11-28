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

using System.Threading;
using System.Threading.Tasks;

namespace Zongsoft.Scheduling;

/// <summary>表示调度器受理作业后签发的票据。</summary>
public interface IJobTicket
{
	/// <summary>获取任务名称。</summary>
	string Name { get; }
	/// <summary>获取提交时的任务参数。</summary>
	object Argument { get; }
	/// <summary>获取所属调度器分配的作业标识。</summary>
	string Identifier { get; }
	/// <summary>获取是否为周期作业。</summary>
	bool IsRecurring { get; }
	/// <summary>获取受理作业时的调度选项。</summary>
	ISchedulerOptions Options { get; }

	/// <summary>从原调度器读取该作业的当前快照。周期票据始终指向周期注册，作业已清理时返回空。</summary>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>作业快照，作业不存在时为空。</returns>
	ValueTask<IJob> GetJobAsync(CancellationToken cancellation = default);
}
