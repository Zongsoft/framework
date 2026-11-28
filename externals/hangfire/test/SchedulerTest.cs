using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using Hangfire;
using Hangfire.States;
using Hangfire.InMemory;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Zongsoft.Data;
using Zongsoft.Services;
using Zongsoft.Scheduling;

namespace Zongsoft.Externals.Hangfire.Tests;

public class SchedulerTest
{
	[Fact]
	public async Task PortalResolvesBothHangfireSchedulersFromAssemblyRegistration()
	{
		var services = new ServiceCollection();
		services.Register(typeof(Scheduler).Assembly, new ConfigurationBuilder().Build());
		var host = new ServiceProviderFactory().CreateServiceProvider(services);
		await using var disposal = (IAsyncDisposable)host;
		await using var application = new TestApplication(host);

		Assert.Same(Scheduler.Cron, Scheduling.Scheduler.GetScheduler(new SchedulerOptions.Cron("30 17 * * *")));
		Assert.Same(Scheduler.Latency, Scheduling.Scheduler.GetScheduler(new SchedulerOptions.Latency(TimeSpan.Zero)));
	}

	[Fact]
	public async Task TicketsAndQueriesUseTheIssuingSchedulerAndStorage()
	{
		var field = typeof(Scheduler).GetField("_storage", BindingFlags.NonPublic | BindingFlags.Static);
		var previous = field.GetValue(null);
		using var first = new InMemoryStorage();
		using var second = new InMemoryStorage();

		try
		{
			Scheduler.Storage = first;
			var cancellation = TestContext.Current.CancellationToken;
			var options = new SchedulerOptions.Cron("market", "30 17 * * *");
			var recurring = await Scheduler.Cron.ScheduleAsync("Postmarket", 17, options, cancellation);
			options.Identifier = "other";
			options.Expression = "0 18 * * *";
			Assert.Equal("market", recurring.Identifier);
			Assert.Equal("30 17 * * *", Assert.IsType<SchedulerOptions.Cron>(recurring.Options).Expression);
			Assert.Equal(17, recurring.Argument);
			Assert.True(recurring.IsRecurring);

			var initial = await recurring.GetJobAsync(cancellation);
			Assert.Equal(JobStatus.Pending, initial.Status);
			Assert.NotNull(initial.GetNextOccurrence());
			var manager = new RecurringJobManager(first);
			var execution = manager.TriggerJob(recurring.Identifier);
			var client = new BackgroundJobClient(first);
			var processing = (ProcessingState)Activator.CreateInstance(typeof(ProcessingState), BindingFlags.Instance | BindingFlags.NonPublic, null, ["test", "worker"], null);
			Assert.True(client.ChangeState(execution, processing, null));
			var later = manager.TriggerJob(recurring.Identifier);
			Assert.True(client.ChangeState(later, new SucceededState(null, 0, 0), null));
			var running = await recurring.GetJobAsync(cancellation);
			Assert.Equal("market", running.Identifier);
			Assert.Equal(JobStatus.Running, running.Status);
			Assert.Equal(1, running.Statistics.RunningCount);
			Assert.Null(await Scheduler.Latency.Jobs.GetAsync(execution, cancellation));

			var once = await Scheduler.Latency.ScheduleAsync("Snapshot", new SchedulerOptions.Latency(TimeSpan.FromHours(1)), cancellation);
			Assert.False(once.IsRecurring);
			Assert.Equal("Snapshot", (await once.GetJobAsync(cancellation)).Name);
			Assert.Null((await once.GetJobAsync(cancellation)).GetNextOccurrence());
			Assert.Equal(once.Identifier, Assert.Single(await Scheduler.Latency.Jobs.GetAsync(page: Paging.Disabled, cancellation: cancellation).ToArrayAsync(cancellation)).Identifier);
			Assert.Empty(await Scheduler.Cron.Jobs.GetAsync(JobStatus.Succeed, null, cancellation).ToArrayAsync(cancellation));
			Assert.Equal("market", Assert.Single(await Scheduler.Cron.Jobs.GetAsync(JobStatus.Running, null, cancellation).ToArrayAsync(cancellation)).Identifier);

			var secondJob = await Scheduler.Latency.ScheduleAsync("Second", new SchedulerOptions.Latency(TimeSpan.FromHours(2)), cancellation);
			Assert.True(client.ChangeState(secondJob.Identifier, new EnqueuedState(), ScheduledState.StateName));

			var firstPage = Assert.Single(await Scheduler.Latency.Jobs.GetAsync(JobStatus.Pending, new Paging(1, 1), cancellation).ToArrayAsync(cancellation));
			var secondPage = Assert.Single(await Scheduler.Latency.Jobs.GetAsync(JobStatus.Pending, new Paging(2, 1), cancellation).ToArrayAsync(cancellation));
			Assert.Equal(once.Identifier, firstPage.Identifier);
			Assert.Equal(secondJob.Identifier, secondPage.Identifier);
			Assert.Equal(JobStatus.Pending, (await secondJob.GetJobAsync(cancellation)).Status);

			var distant = new Paging(int.MaxValue, 2) { Total = 80 };
			Assert.Empty(await Scheduler.Latency.Jobs.GetAsync(JobStatus.Pending, distant, cancellation).ToArrayAsync(cancellation));
			Assert.Equal(-1, distant.Total);
			Assert.True(await Scheduler.Latency.UnscheduleAsync(once.Identifier, cancellation));
			Assert.Equal(JobStatus.Deleted, (await once.GetJobAsync(cancellation)).Status);

			var failure = new InvalidOperationException("snapshot failed");
			Assert.False(client.ChangeState(secondJob.Identifier, new FailedState(failure), null));
			Assert.Equal(JobStatus.Pending, (await secondJob.GetJobAsync(cancellation)).Status);
			var retry = Assert.Single(await Scheduler.Latency.Jobs.GetAsync(JobStatus.Pending, null, cancellation).ToArrayAsync(cancellation));
			Assert.Equal(secondJob.Identifier, retry.Identifier);

			using(var connection = first.GetConnection())
				connection.SetJobParameter(secondJob.Identifier, "RetryCount", "10");

			Assert.True(client.ChangeState(secondJob.Identifier, new FailedState(failure), null));
			var failed = await secondJob.GetJobAsync(cancellation);
			Assert.Equal(JobStatus.Failed, failed.Status);
			Assert.Equal(failure.Message, failed.Result.Value.Failure.Message);

			var continuation = await Scheduler.Latency.ScheduleAsync("Continuation", new SchedulerOptions.Latency(TimeSpan.FromHours(1)), cancellation);
			Assert.True(client.ChangeState(continuation.Identifier, new AwaitingState(secondJob.Identifier), ScheduledState.StateName));
			Assert.Equal(JobStatus.Pending, (await continuation.GetJobAsync(cancellation)).Status);

			Assert.True(client.ChangeState(execution, new SucceededState(null, 0, 0), ProcessingState.StateName));
			var succeeded = Assert.Single(await Scheduler.Cron.Jobs.GetAsync(JobStatus.Succeed, null, cancellation).ToArrayAsync(cancellation));
			Assert.Equal(recurring.Identifier, succeeded.Identifier);

			Assert.True(client.Delete(later));
			var afterDeletion = await recurring.GetJobAsync(cancellation);
			Assert.Equal(JobStatus.Unknown, afterDeletion.Status);
			Assert.NotNull(afterDeletion.GetNextOccurrence());
			Assert.Empty(await Scheduler.Cron.Jobs.GetAsync(JobStatus.Deleted, null, cancellation).ToArrayAsync(cancellation));

			Scheduler.Storage = second;
			var replacement = await Scheduler.Cron.ScheduleAsync("Another", new SchedulerOptions.Cron("market", "0 18 * * *"), cancellation);
			Assert.Equal("Another", (await replacement.GetJobAsync(cancellation)).Name);
			Assert.Equal("Postmarket", (await recurring.GetJobAsync(cancellation)).Name);

			await Scheduler.Cron.UnscheduleAsync("market", cancellation);
			Assert.Null(await replacement.GetJobAsync(cancellation));
			Assert.NotNull(await recurring.GetJobAsync(cancellation));
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recurring.GetJobAsync(new CancellationToken(true)).AsTask());
		}
		finally
		{
			field.SetValue(null, previous);
		}
	}

	private sealed class TestApplication(IServiceProvider services) : ApplicationContext(services);

	[Fact]
	public void Cron_Match_RecognizesCronNameIgnoringCase()
	{
		var matchable = Assert.IsAssignableFrom<IMatchable>(Scheduler.Cron);
		var typed = Assert.IsAssignableFrom<IMatchable<string>>(Scheduler.Cron);

		Assert.True(matchable.Match("cRoN"));
		Assert.True(typed.Match("cRoN"));
		Assert.False(matchable.Match("Latency"));
		Assert.False(matchable.Match(1));
	}

	[Fact]
	public void Latency_Match_RecognizesLatencyNameIgnoringCase()
	{
		var matchable = Assert.IsAssignableFrom<IMatchable>(Scheduler.Latency);
		var typed = Assert.IsAssignableFrom<IMatchable<string>>(Scheduler.Latency);

		Assert.True(matchable.Match("lAtEnCy"));
		Assert.True(typed.Match("lAtEnCy"));
		Assert.False(matchable.Match("Cron"));
		Assert.False(matchable.Match(1));
	}

	[Fact]
	public async Task CronScheduleAsync_NullOptions_ThrowsArgumentNullException()
	{
		var exception = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
			await Scheduler.Cron.ScheduleAsync("job", null));

		Assert.Equal("options", exception.ParamName);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task CronScheduleAsync_MissingExpression_ThrowsArgumentException(string expression)
	{
		await Assert.ThrowsAsync<ArgumentException>(async () =>
			await Scheduler.Cron.ScheduleAsync("job", new SchedulerOptions.Cron(expression)));
	}

	[Fact]
	public async Task LatencyScheduleAsync_NullOptions_ThrowsArgumentNullException()
	{
		var exception = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
			await Scheduler.Latency.ScheduleAsync("job", null));

		Assert.Equal("options", exception.ParamName);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task RescheduleAsync_EmptyIdentifier_ReturnsFalseForBothSchedulers(string identifier)
	{
		Assert.False(await Scheduler.Cron.RescheduleAsync(identifier));
		Assert.False(await Scheduler.Latency.RescheduleAsync(identifier));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task UnscheduleAsync_EmptyIdentifier_ReturnsFalseForBothSchedulers(string identifier)
	{
		Assert.False(await Scheduler.Cron.UnscheduleAsync(identifier));
		Assert.False(await Scheduler.Latency.UnscheduleAsync(identifier));
	}

	[Fact]
	public void Storage_SetNull_ThrowsArgumentNullException()
	{
		var exception = Assert.Throws<ArgumentNullException>(() =>
		{
			Scheduler.Storage = null;
		});

		Assert.Equal("value", exception.ParamName);
	}
}
