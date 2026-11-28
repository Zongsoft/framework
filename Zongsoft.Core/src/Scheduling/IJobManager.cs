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
using System.Collections.Generic;

using Zongsoft.Data;

namespace Zongsoft.Scheduling;

/// <summary>在当前调度器和存储范围内查询作业。</summary>
public interface IJobManager
{
	/// <summary>按编号读取作业，作业不存在或已清理时返回空。读取失败时传播异常。</summary>
	/// <param name="identifier">原调度器返回的作业编号。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>作业快照，作业不存在时为空。</returns>
	ValueTask<IJob> GetAsync(string identifier, CancellationToken cancellation = default);

	/// <summary>列举作业快照，先按可选状态筛选，再分页。传入空分页参数时使用默认页。</summary>
	/// <param name="status">筛选的作业状态，为空时包括所有可见状态。</param>
	/// <param name="page">分页设置。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>当前页的作业快照。</returns>
	IAsyncEnumerable<IJob> GetAsync(JobStatus? status = null, Paging page = null, CancellationToken cancellation = default);
}
