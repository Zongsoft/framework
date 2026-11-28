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

using Zongsoft.Services;
using Zongsoft.Components;
using Zongsoft.Scheduling;

namespace Zongsoft.Externals.Hangfire;

partial class Scheduler
{
	private sealed class CronScheduler : IScheduler<SchedulerOptions.Cron>, IMatchable, IMatchable<string>
	{
		#region 常量定义
		private const string NAME = "Cron";
		#endregion

		#region 成员字段
		private readonly ConditionalWeakTable<JobStorage, CronClient> _clients = new();
		#endregion

		#region 公共属性
		public IJobManager Jobs => this.Client.Jobs;
		private CronClient Client => _clients.GetValue(Scheduler.Storage, static storage => new(storage));
		#endregion

		#region 公共方法
		public ValueTask<IJobTicket> ScheduleAsync(string name, SchedulerOptions.Cron options, CancellationToken cancellation = default) =>
			this.Schedule(name, null, options, HandlerFactory.GetJob(name, cancellation), cancellation);

		public ValueTask<IJobTicket> ScheduleAsync<TArgument>(string name, TArgument argument, SchedulerOptions.Cron options, CancellationToken cancellation = default) =>
			this.Schedule(name, argument, options, HandlerFactory.GetJob(name, argument, cancellation), cancellation);

		private ValueTask<IJobTicket> Schedule(string name, object argument, SchedulerOptions.Cron options, Job job, CancellationToken cancellation)
		{
			ArgumentNullException.ThrowIfNull(options);
			cancellation.ThrowIfCancellationRequested();
			if(string.IsNullOrEmpty(options.Expression))
				throw new ArgumentException(Properties.Resources.Scheduler_CronRequired_Message);

			var identifier = string.IsNullOrEmpty(options.Identifier) ? $"X{Common.Randomizer.GenerateString()}" : options.Identifier;
			var accepted = new SchedulerOptions.Cron(identifier, options.Expression, options.Timezone);
			var client = this.Client;
			client.AddOrUpdate(identifier, job, accepted.Expression, new RecurringJobOptions { TimeZone = accepted.Timezone });
			return ValueTask.FromResult<IJobTicket>(new JobTicket(client.Jobs, identifier, name, argument, accepted, true));
		}

		public ValueTask<bool> RescheduleAsync(string identifier, CancellationToken cancellation = default)
		{
			if(string.IsNullOrEmpty(identifier))
				return ValueTask.FromResult(false);

			try
			{
				this.Client.TriggerJob(identifier);
				return ValueTask.FromResult(true);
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

			this.Client.RemoveIfExists(identifier);
			return ValueTask.FromResult(true);
		}
		#endregion

		#region 显式实现
		ValueTask<IJobTicket> IScheduler.ScheduleAsync(string name, ISchedulerOptions options, CancellationToken cancellation) => this.ScheduleAsync(name, options as SchedulerOptions.Cron, cancellation);
		ValueTask<IJobTicket> IScheduler.ScheduleAsync<TArgument>(string name, TArgument argument, ISchedulerOptions options, CancellationToken cancellation) => this.ScheduleAsync(name, argument, options as SchedulerOptions.Cron, cancellation);
		#endregion

		#region 服务匹配
		bool IMatchable.Match(object argument) => argument is string name && string.Equals(name, NAME, StringComparison.OrdinalIgnoreCase);
		bool IMatchable<string>.Match(string argument) => string.Equals(argument, NAME, StringComparison.OrdinalIgnoreCase);
		#endregion

		#region 嵌套子类
		private sealed class CronClient(JobStorage storage) : RecurringJobManager(storage)
		{
			public IJobManager Jobs { get; } = new JobManager(storage, true);
		}
		#endregion
	}
}
