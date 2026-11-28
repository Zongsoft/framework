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
using System.Threading;
using System.Threading.Tasks;

namespace Zongsoft.Scheduling;

/// <summary>通过签发票据的作业管理器查询作业。</summary>
public sealed class JobTicket : IJobTicket
{
	private readonly IJobManager _manager;

	/// <summary>根据受理的作业和所属管理器创建票据。</summary>
	/// <param name="manager">受理作业的管理器。</param>
	/// <param name="identifier">受理时确定的作业编号。</param>
	/// <param name="name">任务名称。</param>
	/// <param name="argument">提交的任务参数。</param>
	/// <param name="options">受理时使用的调度选项。</param>
	/// <param name="isRecurring">是否为周期作业。</param>
	public JobTicket(IJobManager manager, string identifier, string name, object argument, ISchedulerOptions options, bool isRecurring)
	{
		ArgumentNullException.ThrowIfNull(manager);
		ArgumentException.ThrowIfNullOrEmpty(identifier);

		_manager = manager;
		this.Identifier = identifier;
		this.Name = name;
		this.Argument = argument;
		this.Options = options;
		this.IsRecurring = isRecurring;
	}

	public string Name { get; }
	public string Identifier { get; }
	public object Argument { get; }
	public ISchedulerOptions Options { get; }
	public bool IsRecurring { get; }

	public ValueTask<IJob> GetJobAsync(CancellationToken cancellation = default) => _manager.GetAsync(this.Identifier, cancellation);
}
