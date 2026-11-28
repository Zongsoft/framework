using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Zongsoft.Services;
using Zongsoft.Diagnostics;
using Zongsoft.Configuration;

namespace Zongsoft.Scheduling.Tests;

[CollectionDefinition(nameof(SchedulerTest), DisableParallelization = true)]
[Collection(nameof(SchedulerTest))]
public class SchedulerTest
{
	[Fact]
	public void CollectionIndexesTasksByName()
	{
		var collection = new Scheduler.SchedulableCollection();
		var item = new Target("Futures.Postmarket");
		collection.Add(item);
		Assert.Same(item, collection["futures.postmarket"]);
		Assert.False(collection.TryGetValue("unknown", out _));
		Assert.Throws<ArgumentException>(() => collection.Add(new Target("FUTURES.POSTMARKET")));
	}

	[Fact]
	public async Task ResolvesRegisteredSchedulerContracts()
	{
		var services = new ServiceCollection();
		services.Register(typeof(Scheduler).Assembly, new ConfigurationBuilder().Build());
		var cron = DispatchProxy.Create<IScheduler<SchedulerOptions.Cron>, SchedulerProxy>();
		services.AddSingleton(cron);
		services.AddSingleton(cron);
		var host = new ServiceProviderFactory().CreateServiceProvider(services);
		await using var disposal = (IAsyncDisposable)host;
		var previous = ApplicationContext.Current;

		try
		{
			await using var application = new TestApplication(host);
			Assert.Null(host.GetService(typeof(Scheduler.SchedulableCollection)));

			Assert.Same(cron, Scheduler.GetScheduler(new DailyOptions()));
			Assert.Throws<InvalidOperationException>(() => Scheduler.GetScheduler(new SchedulerOptions.Latency(TimeSpan.Zero)));
			Assert.Throws<ArgumentNullException>(() => Scheduler.GetScheduler(null));

			services.AddSingleton(DispatchProxy.Create<IScheduler<SchedulerOptions.Cron>, SchedulerProxy>());
			var other = new ServiceProviderFactory().CreateServiceProvider(services);
			await using var otherDisposal = (IAsyncDisposable)other;
			await using var otherApplication = new TestApplication(other);
			Assert.Throws<InvalidOperationException>(() => Scheduler.GetScheduler(new DailyOptions()));
		}
		finally
		{
			typeof(ApplicationContext).GetField("_current", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, previous);
		}
	}

	[Fact]
	public async Task TicketUsesItsOriginalIdentifierAndPropagatesQueryOutcomes()
	{
		var jobs = new TicketJobManager();
		var options = new SchedulerOptions.Cron("settlement", "30 17 * * *");
		var ticket = new JobTicket(jobs, options.Identifier, "Postmarket", null, options, true);
		options.Identifier = "changed";
		Assert.Null(await ticket.GetJobAsync(TestContext.Current.CancellationToken));
		Assert.Equal("settlement", jobs.Identifier);
		Assert.Equal(TestContext.Current.CancellationToken, jobs.Cancellation);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ticket.GetJobAsync(new CancellationToken(true)).AsTask());
		jobs.Fault = new InvalidOperationException();
		Assert.Same(jobs.Fault, await Assert.ThrowsAsync<InvalidOperationException>(() => ticket.GetJobAsync().AsTask()));
	}

	[Fact]
	public void SuccessfulNullValueIsDistinctFromMissingAndFailedResults()
	{
		JobResult? result = null;
		Assert.False(result.HasValue);
		result = JobResult.Success();
		Assert.True(result.HasValue);
		Assert.Null(result.Value.Value);
		Assert.Null(result.Value.Failure);
		var failure = new Failure(7, "timeout");
		result = JobResult.Fail(failure);
		Assert.Same(failure, result.Value.Failure);
		Assert.Null(result.Value.Value);
	}

	private sealed class TicketJobManager : IJobManager
	{
		public string Identifier { get; private set; }
		public CancellationToken Cancellation { get; private set; }
		public Exception Fault { get; set; }

		public ValueTask<IJob> GetAsync(string identifier, CancellationToken cancellation)
		{
			this.Identifier = identifier;
			this.Cancellation = cancellation;
			cancellation.ThrowIfCancellationRequested();
			return this.Fault == null ? ValueTask.FromResult<IJob>(null) : ValueTask.FromException<IJob>(this.Fault);
		}

		public IAsyncEnumerable<IJob> GetAsync(JobStatus? status, Paging page, CancellationToken cancellation) => throw new NotSupportedException();
	}

	private sealed class TestApplication(IServiceProvider services) : ApplicationContext(services);
	private sealed class DailyOptions() : SchedulerOptions.Cron("30 17 * * *");
	private sealed record Target(string Name) : ISchedulable
	{
		public string Title => this.Name;
		public string Description => null;
		public ISettings Settings => new Settings();
	}

	public class SchedulerProxy : DispatchProxy
	{
		protected override object Invoke(MethodInfo method, object[] arguments) => throw new NotSupportedException();
	}
}
