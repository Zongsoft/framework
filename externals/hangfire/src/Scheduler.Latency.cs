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
using System.Runtime.CompilerServices;

using Hangfire;
using Hangfire.Common;
using Hangfire.States;

using Zongsoft.Services;
using Zongsoft.Components;
using Zongsoft.Scheduling;

namespace Zongsoft.Externals.Hangfire;

partial class Scheduler
{
	private sealed class LatencyScheduler : IScheduler<SchedulerOptions.Latency>, IMatchable, IMatchable<string>
	{
		#region 常量定义
		private const string NAME = "Latency";
		#endregion

		#region 成员字段
		private readonly ConditionalWeakTable<JobStorage, LatencyClient> _clients = new();
		#endregion

		#region 公共属性
		public IJobManager Jobs => this.Client.Jobs;
		private LatencyClient Client => _clients.GetValue(Scheduler.Storage, static storage => new(storage));
		#endregion

		#region 公共方法
		public ValueTask<IJobTicket> ScheduleAsync(string name, SchedulerOptions.Latency options, CancellationToken cancellation = default) =>
			this.Schedule(name, null, options, HandlerFactory.GetJob(name, cancellation), cancellation);

		public ValueTask<IJobTicket> ScheduleAsync<TArgument>(string name, TArgument argument, SchedulerOptions.Latency options, CancellationToken cancellation = default) =>
			this.Schedule(name, argument, options, HandlerFactory.GetJob(name, argument, cancellation), cancellation);

		private ValueTask<IJobTicket> Schedule(string name, object argument, SchedulerOptions.Latency options, Job job, CancellationToken cancellation)
		{
			ArgumentNullException.ThrowIfNull(options);
			cancellation.ThrowIfCancellationRequested();
			var duration = options.Duration;
			var client = this.Client;
			var identifier = client.Create(job, new ScheduledState(duration));
			return ValueTask.FromResult<IJobTicket>(string.IsNullOrEmpty(identifier) ? null :
				new JobTicket(client.Jobs, identifier, name, argument, new SchedulerOptions.Latency(identifier, duration), false));
		}

		public ValueTask<bool> RescheduleAsync(string identifier, CancellationToken cancellation = default)
		{
			if(string.IsNullOrEmpty(identifier))
				return ValueTask.FromResult(false);

			try
			{
				return ValueTask.FromResult(this.Client.Requeue(identifier));
			}
			catch(Exception ex)
			{
				Zongsoft.Diagnostics.Logging.GetLogging(typeof(Scheduler)).Error(ex);
				return ValueTask.FromResult(false);
			}
		}

		public ValueTask<bool> UnscheduleAsync(string identifier, CancellationToken cancellation = default)
		{
			if(string.IsNullOrEmpty(identifier))
				return ValueTask.FromResult(false);

			return ValueTask.FromResult(this.Client.Delete(identifier));
		}
		#endregion

		#region 显式实现
		ValueTask<IJobTicket> IScheduler.ScheduleAsync(string name, ISchedulerOptions options, CancellationToken cancellation) => this.ScheduleAsync(name, options as SchedulerOptions.Latency, cancellation);
		ValueTask<IJobTicket> IScheduler.ScheduleAsync<TArgument>(string name, TArgument argument, ISchedulerOptions options, CancellationToken cancellation) => this.ScheduleAsync(name, argument, options as SchedulerOptions.Latency, cancellation);
		#endregion

		#region 服务匹配
		bool IMatchable.Match(object argument) => argument is string name && string.Equals(name, NAME, StringComparison.OrdinalIgnoreCase);
		bool IMatchable<string>.Match(string argument) => string.Equals(argument, NAME, StringComparison.OrdinalIgnoreCase);
		#endregion

		#region 嵌套子类
		private sealed class LatencyClient(JobStorage storage) : BackgroundJobClient(storage)
		{
			public IJobManager Jobs { get; } = new JobManager(storage, false);
		}
		#endregion
	}
}
