using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Diagnostics;
using Zongsoft.Data.Common;

namespace Zongsoft.Data.Tests;

public partial class DataConnectorTest
{
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public async Task FailedHandler_RespectsQueuedSessionActivity(int operation)
	{
		var entered = NewGate();
		var fail = NewGate();
		var original = new ApplicationException();
		var driver = new DataDriverMocker(async _ =>
		{
			entered.TrySetResult();
			await fail.Task;
			throw original;
		});
		var source = new DataSourceMocker(driver);
		source.Properties[DataConnector.CircuitBreakerOptions.DURATION_PROPERTY] = TimeSpan.FromSeconds(8);
		await using var root = new Transaction();
		await using var first = new DataSession(source);
		await using var second = new DataSession(source, operation == 2 ? root.Context : null);
		bool finished = false;
		first.Connector.Failed += async (_, failure, _) =>
		{
			failure.ExceptionHandled = true;
			Task completion = operation switch
			{
				0 => second.DisposeAsync().AsTask(),
				1 => second.RollbackAsync().AsTask(),
				_ => root.CommitAsync(),
			};

			if(operation == 2)
				await Assert.ThrowsAsync<InvalidOperationException>(() => completion.WaitAsync(_timeout));
			else
				await completion.WaitAsync(_timeout);

			finished = true;
		};

		var opening = first.AcquireLeaseAsync().AsTask();
		await entered.Task.WaitAsync(_timeout);
		var queued = second.AcquireLeaseAsync().AsTask();
		fail.TrySetResult();
		Assert.Same(original, await Assert.ThrowsAsync<ApplicationException>(() => opening.WaitAsync(_timeout + _timeout)));
		await Assert.ThrowsAsync<DataConnectionException>(() => queued.WaitAsync(_timeout));
		Assert.True(finished);

		if(operation == 2)
			await root.CommitAsync();

		Assert.True(second.IsCompleted);
	}

	[Fact]
	public async Task OverlappingFailures_AllowRollbackOutsideBothHandlers()
	{
		var entered = NewGate();
		var fail = NewGate();
		var both = NewGate();
		var resume = NewGate();
		var firstError = new ApplicationException();
		var secondError = new ApplicationException();
		int attempts = 0, notifications = 0;
		var driver = new DataDriverMocker(async _ =>
		{
			if(Interlocked.Increment(ref attempts) == 1)
			{
				entered.TrySetResult();
				await fail.Task;
				throw firstError;
			}

			throw secondError;
		});
		var source = new DataSourceMocker(driver);
		source.Properties[DataConnector.CircuitBreakerOptions.FAILURE_THRESHOLD_PROPERTY] = 3;
		await using var first = new DataSession(source);
		await using var second = new DataSession(source);
		first.Connector.Failed += async (_, failure, _) =>
		{
			failure.ExceptionHandled = true;
			if(Interlocked.Increment(ref notifications) == 2)
				both.TrySetResult();

			await resume.Task;
		};

		var opening = first.AcquireLeaseAsync().AsTask();
		Task queued = null, rollback = null;

		try
		{
			await entered.Task.WaitAsync(_timeout);
			queued = second.AcquireLeaseAsync().AsTask();
			fail.TrySetResult();
			await both.Task.WaitAsync(_timeout);

			// 两个通知都持有各自的会话活动。由外层协调回滚，处理器不能互等。
			rollback = Task.WhenAll(first.RollbackAsync().AsTask(), second.RollbackAsync().AsTask());
			Assert.False(first.IsCompleted);
			Assert.False(second.IsCompleted);
			Assert.False(rollback.IsCompleted);
		}
		finally
		{
			fail.TrySetResult();
			resume.TrySetResult();
		}

		Assert.Same(firstError, await Assert.ThrowsAsync<ApplicationException>(() => opening.WaitAsync(_timeout)));
		Assert.Same(secondError, await Assert.ThrowsAsync<ApplicationException>(() => queued.WaitAsync(_timeout)));
		await rollback.WaitAsync(_timeout);
		Assert.True(first.IsCompleted);
		Assert.True(second.IsCompleted);
		Assert.Equal(2, notifications);
	}

	[Fact]
	public async Task FailedHandler_CannotQueueOnAnotherBusySessionUsingSameConnector()
	{
		var started = NewGate();
		var busy = NewGate();
		var resume = NewGate();
		var fail = NewGate();
		var original = new ApplicationException();
		var attempts = 0;
		var driver = new DataDriverMocker(async _ =>
		{
			if(Interlocked.Increment(ref attempts) == 2)
			{
				started.TrySetResult();
				await fail.Task;
				throw original;
			}

			if(attempts == 3)
			{
				busy.TrySetResult();
				await resume.Task;
			}
		});
		var source = new DataSourceMocker(driver);
		source.Properties[DataConnector.CircuitBreakerOptions.FAILURE_THRESHOLD_PROPERTY] = 2;
		await using var ready = new DataSession(source);
		await using var first = new DataSession(source);
		await using var second = new DataSession(source);
		await (await ready.AcquireLeaseAsync()).DisposeAsync();
		Exception blocked = null;
		bool reused = false;
		first.Connector.Failed += async (_, failure, _) =>
		{
			failure.ExceptionHandled = true;
			await busy.Task.WaitAsync(_timeout);
			using var limit = new CancellationTokenSource(_timeout);
			blocked = await Record.ExceptionAsync(async () =>
			{
				await using var lease = await second.AcquireLeaseAsync(cancellation: limit.Token);
			});
			await using var available = await ready.AcquireLeaseAsync();
			reused = ReferenceEquals(available.Connection, ready.Connection);
		};

		var opening = first.AcquireLeaseAsync().AsTask();
		await started.Task.WaitAsync(_timeout);
		var queued = second.AcquireLeaseAsync().AsTask();
		fail.TrySetResult();

		try
		{
			Assert.Same(original, await Assert.ThrowsAsync<ApplicationException>(() => opening.WaitAsync(_timeout + _timeout)));
		}
		finally { resume.TrySetResult(); }

		await using var lease = await queued.WaitAsync(_timeout);
		Assert.IsType<InvalidOperationException>(blocked);
		Assert.True(reused);
		Assert.Equal(3, attempts);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task FailedHandler_RejectsOwnConnectionWaitOnly(bool sessionLease)
	{
		var original = new ApplicationException();
		var driver = new DataDriverMocker(_ => throw original);
		var source = new DataSourceMocker(driver);
		source.Properties[DataConnector.CircuitBreakerOptions.FAILURE_THRESHOLD_PROPERTY] = 3;
		await using var session = new DataSession(source);
		await using var other = new DataSession(new DataSourceMocker());
		var notified = 0;
		Exception failure = null;
		Task delayed = null;
		var resume = NewGate();
		session.Connector.Failed += async (_, args, _) =>
		{
			args.ExceptionHandled = true;
			if(++notified > 1)
				return;

			await Task.Yield();
			await using var lease = await other.AcquireLeaseAsync();
			using var timeout = new CancellationTokenSource(_timeout);
			failure = await Record.ExceptionAsync(async () =>
			{
				if(sessionLease)
					await (await session.AcquireLeaseAsync(cancellation: timeout.Token)).DisposeAsync();
				else
					await (await session.Connector.ConnectAsync(timeout.Token)).DisposeAsync();
			});
			delayed = RetryAsync();
		};

		var operation = session.AcquireLeaseAsync().AsTask();
		Assert.Same(original, await Assert.ThrowsAsync<ApplicationException>(() => operation.WaitAsync(_timeout + _timeout)));
		Assert.IsType<InvalidOperationException>(failure);
		Assert.Equal(1, notified);
		Assert.Single(driver.Connections);
		resume.TrySetResult();
		await delayed.WaitAsync(_timeout);
		Assert.Equal(2, notified);

		async Task RetryAsync()
		{
			await resume.Task;
			Assert.Same(original, await Assert.ThrowsAsync<ApplicationException>(() => session.AcquireLeaseAsync().AsTask()));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SharedConnectionFailure_RejectsReentryAndIsolatesOnlyDefaultLogging(bool pending)
	{
		await using var root = new Transaction();
		var failure = new ApplicationException();
		var opened = NewGate();
		var driver = new DataDriverMocker(async _ =>
		{
			await opened.Task;
			throw failure;
		});
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		Transaction handlerContext = null, loggerContext = root;
		Exception rollback = null, disposal = null;
		session.Connector.Failed += async (_, _, _) =>
		{
			await Task.Yield();
			handlerContext = Transaction.Current;
			rollback = await Record.ExceptionAsync(() => root.RollbackAsync().WaitAsync(_timeout));
			disposal = await Record.ExceptionAsync(() => session.DisposeAsync().AsTask().WaitAsync(_timeout));
		};
		var logger = new CallbackLogger(async (_, _) =>
		{
			loggerContext = Transaction.Current;
			await using var diagnostic = new Transaction();
		});
		Logging.Loggers.Add(logger);

		try
		{
			var acquire = session.AcquireLeaseAsync().AsTask();
			var completion = pending ? root.RollbackAsync() : null;
			opened.TrySetResult();
			Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => acquire.WaitAsync(_timeout)));
			Assert.Same(root, handlerContext);
			Assert.Null(loggerContext);
			Assert.IsType<InvalidOperationException>(rollback);
			Assert.IsType<InvalidOperationException>(disposal);
			Assert.False(root.Context.IsCompletionRequested);
			Assert.False(session.IsCompletionRequested);
			Assert.False(root.Context.IsRollbackOnly);

			if(pending)
				await Assert.ThrowsAsync<InvalidOperationException>(() => completion);

			await root.RollbackAsync();
			Assert.Equal(Transactions.TransactionStatus.Aborted, root.Context.Status);
		}
		finally
		{
			opened.TrySetResult();
			Logging.Loggers.Remove(logger);
		}
	}

	[Fact]
	public async Task FailureNotifications_PendingHandlers_AreAwaitedInOrderAndIgnoreCallerCancellation()
	{
		using var cancellation = new CancellationTokenSource();
		var connector = CreateConnector(new DataSourceMocker(), new ManualTimeProvider(), false);
		var failure = new InvalidOperationException();
		var entered = new[] { NewGate(), NewGate(), NewGate() };
		var release = new[] { NewGate(), NewGate(), NewGate() };
		var trace = new List<string>();
		var observed = new List<(object Sender, DataConnectionFailureEventArgs Args, CancellationToken Token)>();
		var logger = new RecordingLogger();

		Logging.Loggers.Add(logger);
		connector.Failed += (sender, args, token) => NotifyAsync(0, sender, args, token);
		connector.Failed += (sender, args, token) => NotifyAsync(1, sender, args, token);
		connector.Breaker.Failed += (sender, args, token) => NotifyAsync(2, sender, args, token);

		var attempts = 0;
		var operation = connector.ConnectAsync<int>(_ =>
		{
			attempts++;
			return Task.FromException<int>(failure);
		}, cancellation.Token);

		try
		{
			for(var index = 0; index < entered.Length; index++)
			{
				await entered[index].Task.WaitAsync(_timeout);
				Assert.False(operation.IsCompleted);
				Assert.Equal(index + 1, observed.Count);
				Assert.Empty(logger.Entries);

				if(index == 0)
				{
					cancellation.Cancel();
					await Assert.ThrowsAsync<DataConnectionException>(() => connector.ConnectAsync(_ => Task.FromResult(++attempts)));
					Assert.Equal(1, attempts);
				}

				release[index].SetResult();
			}

			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => operation.WaitAsync(_timeout)));
			Assert.Equal(["enter0", "exit0", "enter1", "exit1", "enter2", "exit2"], trace);
			Assert.Same(connector, observed[0].Sender);
			Assert.Same(connector, observed[1].Sender);
			Assert.Same(connector.Breaker, observed[2].Sender);
			Assert.All(observed, notification =>
			{
				Assert.Same(failure, notification.Args.Exception);
				Assert.Same(observed[0].Args, notification.Args);
				Assert.Equal(CancellationToken.None, notification.Token);
			});
			Assert.Empty(logger.Entries);
		}
		finally
		{
			foreach(var gate in release)
				gate.TrySetResult();

			await Record.ExceptionAsync(() => operation.WaitAsync(_timeout));
			Logging.Loggers.Remove(logger);
		}

		async ValueTask NotifyAsync(int index, object sender, DataConnectionFailureEventArgs args, CancellationToken token)
		{
			observed.Add((sender, args, token));
			trace.Add($"enter{index}");
			entered[index].TrySetResult();
			await release[index].Task;

			if(index == 1)
				args.ExceptionHandled = true;

			trace.Add($"exit{index}");
		}
	}

	[Fact]
	public async Task FailureNotifications_HandlerFailures_PreserveOriginalFailure()
	{
		var connector = CreateConnector(new DataSourceMocker(), new ManualTimeProvider(), false);
		var original = new InvalidOperationException();
		var subscriberFailure = new ApplicationException();
		var trace = new List<string>();
		var observed = new List<Exception>();

		connector.Failed += (_, _, _) =>
		{
			trace.Add("connector-sync");
			throw subscriberFailure;
		};
		connector.Failed += async (_, _, _) =>
		{
			await Task.Yield();
			trace.Add("connector-async");
			throw subscriberFailure;
		};
		connector.Failed += (_, args, _) =>
		{
			trace.Add("connector-last");
			observed.Add(args.Exception);
			args.ExceptionHandled = true;
			return ValueTask.CompletedTask;
		};
		connector.Breaker.Failed += (_, _, _) =>
		{
			trace.Add("breaker-sync");
			throw subscriberFailure;
		};
		connector.Breaker.Failed += async (_, _, _) =>
		{
			await Task.Yield();
			trace.Add("breaker-async");
			throw subscriberFailure;
		};
		connector.Breaker.Failed += (_, args, _) =>
		{
			trace.Add("breaker-last");
			observed.Add(args.Exception);
			return ValueTask.CompletedTask;
		};

		var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
			connector.ConnectAsync<int>(_ => Task.FromException<int>(original)).WaitAsync(_timeout));

		Assert.Same(original, failure);
		Assert.Equal(["connector-sync", "connector-async", "connector-last", "breaker-sync", "breaker-async", "breaker-last"], trace);
		Assert.Equal(2, observed.Count);
		Assert.All(observed, exception => Assert.Same(original, exception));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FailureLogging_PendingWrite_IsAwaitedAndCannotReplaceConnectionFailure(bool logFails)
	{
		using var cancellation = new CancellationTokenSource();
		var connector = CreateConnector(new DataSourceMocker(), new ManualTimeProvider(), false);
		var failure = new InvalidOperationException();
		var entered = NewGate();
		var release = NewGate();
		var observed = new List<(LogEntry Entry, CancellationToken Token)>();

		var logger = new CallbackLogger(async (entry, token) =>
		{
			observed.Add((entry, token));
			entered.TrySetResult();
			await release.Task;

			if(logFails)
				throw new ApplicationException();
		});

		Logging.Loggers.Add(logger);
		var operation = connector.ConnectAsync<int>(_ => Task.FromException<int>(failure), cancellation.Token);

		try
		{
			await entered.Task.WaitAsync(_timeout);
			cancellation.Cancel();
			Assert.False(operation.IsCompleted);

			var notification = Assert.Single(observed);
			Assert.Equal(CancellationToken.None, notification.Token);
			Assert.Equal(LogLevel.Error, notification.Entry.Level);
			Assert.Same(failure, notification.Entry.Exception);
			release.SetResult();
			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => operation.WaitAsync(_timeout)));
			Assert.Single(observed);
		}
		finally
		{
			release.TrySetResult();
			await Record.ExceptionAsync(() => operation.WaitAsync(_timeout));
			Logging.Loggers.Remove(logger);
		}
	}

	private sealed class CallbackLogger(Func<LogEntry, CancellationToken, ValueTask> callback) : ILogger
	{
		public string Name => nameof(CallbackLogger);
		public ValueTask FlushAsync(CancellationToken cancellation = default) => ValueTask.CompletedTask;
		public ValueTask LogAsync<TLog>(TLog log, CancellationToken cancellation = default) where TLog : ILog =>
			log is LogEntry entry ? callback(entry, cancellation) : ValueTask.CompletedTask;
	}
}

[CollectionDefinition(nameof(DataConnectorCollection), DisableParallelization = true)]
public sealed class DataConnectorCollection;
