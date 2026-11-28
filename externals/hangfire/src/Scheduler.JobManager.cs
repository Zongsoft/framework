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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

using Hangfire;
using Hangfire.Common;
using Hangfire.Storage;
using Hangfire.Storage.Monitoring;

using Zongsoft.Data;
using Zongsoft.Scheduling;
using Zongsoft.Diagnostics;

namespace Zongsoft.Externals.Hangfire;

partial class Scheduler
{
	private sealed class JobManager(JobStorage storage, bool recurring) : IJobManager
	{
		#region 公共方法
		public ValueTask<IJob> GetAsync(string identifier, CancellationToken cancellation = default)
		{
			ArgumentException.ThrowIfNullOrEmpty(identifier);
			cancellation.ThrowIfCancellationRequested();

			using var connection = storage.GetConnection();
			if(!recurring)
				return ValueTask.FromResult<IJob>(GetBackgroundJob(connection, identifier));

			var definition = connection.GetRecurringJobs([identifier]).Single();
			return ValueTask.FromResult<IJob>(definition.Removed || GetName(definition.Job) == null ? null :
				GetRecurringJob(connection, definition, this.GetRunningCounts(connection, cancellation)));
		}

		public async IAsyncEnumerable<IJob> GetAsync(JobStatus? status = null, Paging page = null, [EnumeratorCancellation] CancellationToken cancellation = default)
		{
			cancellation.ThrowIfCancellationRequested();

			page ??= new Paging();
			page.IsLimited(out var count, out var offset);
			if(page.IsPaged())
				offset = (page.Index - 1L) * count;

			if(page.Total >= 0)
				page.Total = -1;

			using var connection = storage.GetConnection();
			var jobs = recurring ? this.GetRecurringJobs(connection, cancellation) : this.GetBackgroundJobs(connection, status, cancellation);

			await foreach(var job in jobs.ToAsyncEnumerable().WithCancellation(cancellation))
			{
				if(status.HasValue && job.Status != status)
					continue;

				if(offset > 0)
				{
					offset--;
					continue;
				}

				yield return job;

				if(count > 0 && --count == 0)
					yield break;
			}
		}
		#endregion

		#region 私有方法
		private IEnumerable<IJob> GetRecurringJobs(IStorageConnection connection, CancellationToken cancellation)
		{
			var running = this.GetRunningCounts(connection, cancellation);

			foreach(var id in connection.GetAllItemsFromSet("recurring-jobs").Order(StringComparer.Ordinal))
			{
				cancellation.ThrowIfCancellationRequested();

				var definition = connection.GetRecurringJobs([id]).Single();
				if(!definition.Removed && GetName(definition.Job) != null)
					yield return GetRecurringJob(connection, definition, running);
			}
		}

		private Dictionary<string, int> GetRunningCounts(IStorageConnection connection, CancellationToken cancellation)
		{
			var running = new Dictionary<string, int>(StringComparer.Ordinal);
			foreach(var item in ReadPages(storage.GetMonitoringApi().ProcessingJobs, cancellation))
			{
				if(item.Value?.InProcessingState != true || GetName(item.Value.Job) == null)
					continue;

				var parameter = connection.GetJobParameter(item.Key, "RecurringJobId");
				if(!string.IsNullOrEmpty(parameter) && SerializationHelper.Deserialize<string>(parameter) is string id)
					running[id] = running.GetValueOrDefault(id) + 1;
			}

			return running;
		}

		private static JobSnapshot GetRecurringJob(IStorageConnection connection, RecurringJobDto definition, Dictionary<string, int> running)
		{
			var active = running.GetValueOrDefault(definition.Id);
			var state = definition.LastJobId == null ? null : connection.GetStateData(definition.LastJobId);
			var status = active > 0 ? JobStatus.Running :
				definition.Error != null ? (definition.NextExecution.HasValue ? JobStatus.Pending : JobStatus.Failed) :
				definition.LastJobId == null ? JobStatus.Pending : GetStatus(state, recurring: true);

			return new JobSnapshot
			{
				Name = GetName(definition.Job),
				Identifier = definition.Id,
				IsRecurring = true,
				Status = status,
				Result = definition.Error != null ? JobResult.Fail(new Failure(0, "Scheduling", definition.Error)) : GetResult(state),
				Timestamp = Utc(definition.LastExecution),
				NextOccurrence = Utc(definition.NextExecution),
				Statistics = new JobStatistics { RunningCount = active },
			};
		}

		private IEnumerable<IJob> GetBackgroundJobs(IStorageConnection connection, JobStatus? status, CancellationToken cancellation)
		{
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach(var identifier in GetIdentifiers(storage.GetMonitoringApi(), status, cancellation))
			{
				cancellation.ThrowIfCancellationRequested();
				var job = GetBackgroundJob(connection, identifier);
				if(job != null && (!status.HasValue || status == job.Status) && seen.Add(identifier))
					yield return job;
			}
		}

		private static JobSnapshot GetBackgroundJob(IStorageConnection connection, string identifier)
		{
			if(!string.IsNullOrEmpty(connection.GetJobParameter(identifier, "RecurringJobId")))
				return null;

			var data = connection.GetJobData(identifier);
			var name = GetName(data?.Job);
			if(name == null)
				return null;

			var state = connection.GetStateData(identifier);
			return new JobSnapshot
			{
				Name = name,
				Identifier = identifier,
				Status = GetStatus(state),
				Result = GetResult(state),
				Timestamp = Utc(data.CreatedAt),
			};
		}

		private static IEnumerable<string> GetIdentifiers(IMonitoringApi api, JobStatus? status, CancellationToken cancellation)
		{
			if(status is null or JobStatus.Pending)
			{
				foreach(var item in ReadPages(api.ScheduledJobs, cancellation))
					yield return item.Key;

				foreach(var queue in api.Queues())
				{
					foreach(var item in ReadPages((int from, int count) => api.EnqueuedJobs(queue.Name, from, count), cancellation))
						yield return item.Key;
				}
			}

			if(status is null or JobStatus.Running)
			{
				foreach(var item in ReadPages(api.ProcessingJobs, cancellation))
					yield return item.Key;
			}

			if(status is null or JobStatus.Succeed)
			{
				foreach(var item in ReadPages(api.SucceededJobs, cancellation))
					yield return item.Key;
			}

			if(status is null or JobStatus.Failed)
			{
				foreach(var item in ReadPages(api.FailedJobs, cancellation))
					yield return item.Key;
			}

			if(status is null or JobStatus.Deleted)
			{
				foreach(var item in ReadPages(api.DeletedJobs, cancellation))
					yield return item.Key;
			}
		}

		private static IEnumerable<KeyValuePair<string, T>> ReadPages<T>(Func<int, int, JobList<T>> read, CancellationToken cancellation)
		{
			const int SIZE = 64;

			for(int offset = 0; ; offset += SIZE)
			{
				cancellation.ThrowIfCancellationRequested();
				var items = read(offset, SIZE);

				foreach(var item in items)
				{
					cancellation.ThrowIfCancellationRequested();
					yield return item;
				}

				if(items.Count < SIZE)
					yield break;
			}
		}

		private static string GetName(Job job) => job?.Type == typeof(HandlerFactory) && job.Args.Count > 0 ? job.Args[0] as string : null;
		private static DateTimeOffset? Utc(DateTime? time) => time.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(time.Value, DateTimeKind.Utc)) : null;

		private static JobStatus GetStatus(StateData state, bool recurring = false) => state?.Name switch
		{
			"Scheduled" or "Enqueued" or "Awaiting" => JobStatus.Pending,
			"Processing" => JobStatus.Running,
			"Succeeded" => JobStatus.Succeed,
			"Failed" => JobStatus.Failed,
			"Deleted" when !recurring => JobStatus.Deleted,
			_ => JobStatus.Unknown,
		};

		private static JobResult? GetResult(StateData state)
		{
			if(state?.Name == "Succeeded")
				return JobResult.Success();

			if(state?.Name != "Failed")
				return null;

			var data = state.Data;
			return JobResult.Fail(new Failure(0, Get("ExceptionType") ?? state.Reason, Get("ExceptionMessage")) { State = Get("ExceptionDetails") });

			string Get(string key) => data != null && data.TryGetValue(key, out var value) ? value : null;
		}
		#endregion
	}

	private sealed class JobSnapshot : IJob
	{
		#region 公共属性
		public string Name { get; init; }
		public string Identifier { get; init; }
		public bool IsRecurring { get; init; }
		public JobStatus Status { get; init; }
		public JobResult? Result { get; init; }
		public JobStatistics Statistics { get; init; }
		public DateTimeOffset? Timestamp { get; init; }
		public DateTimeOffset? NextOccurrence { get; init; }
		#endregion

		#region 公共方法
		public DateTimeOffset? GetNextOccurrence() => this.NextOccurrence;
		#endregion
	}
}
