using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Zongsoft.Common;
using Zongsoft.Data.Transactions;
using Zongsoft.Diagnostics;
using Zongsoft.Diagnostics.Tests;

namespace Zongsoft.Data.Tests;

[Collection(LoggingCollection.Name)]
public class TransactionCompletionTest
{
	[Theory]
	[InlineData(TransactionStatus.Aborted, "321f")]
	[InlineData(TransactionStatus.Committed, "123f")]
	[InlineData(TransactionStatus.Undetermined, "f")]
	public async Task NotificationsBelongToRootAndFollowDatabaseOutcome(TransactionStatus actual, string expected)
	{
		await using var root = new Transaction();
		var calls = "";
		TransactionStatus? observed = null;
		Assert.True(root.Context.Enlist(new TransactionSession(_ => ValueTask.FromResult(new EnlistmentResult(actual)))));

		for(int i = 1; i <= 3; i++)
		{
			var index = i;
			await using var child = new Transaction();

			Func<ValueTask> notify = async () =>
			{
				await Task.Yield();
				Assert.Null(Transaction.Current);
				await using var independent = new Transaction();
				Assert.Null(independent.Context.Parent);
				await independent.CommitAsync();
				calls += index;
			};

			child.OnCommitted(notify);
			child.OnRollbacked(notify);
			await child.CommitAsync();
			Assert.Empty(calls);
		}

		root.OnCompleted(status =>
		{
			observed = status;
			calls += "f";
			return default;
		});

		if(actual == TransactionStatus.Committed)
			await root.CommitAsync();
		else
			await Assert.ThrowsAsync<TransactionException>(() => root.CommitAsync());

		Assert.Equal(expected, calls);
		Assert.Equal(actual, observed);
		Assert.Equal(actual, root.Context.Status);
	}

	[Fact]
	public async Task FailedNotificationIsReportedOnceOutsideTransactionAndNextCallbackRuns()
	{
		using var sink = new Sink();
		var failure = new ApplicationException();
		var continued = false;
		await using var root = new Transaction();
		root.OnCommitted(() => throw failure);
		root.OnCommitted(() =>
		{
			continued = Transaction.Current == null;
			return default;
		});
		await root.CommitAsync();
		await root.CommitAsync();
		await root.DisposeAsync();
		Assert.Equal(TransactionStatus.Committed, root.Context.Status);
		Assert.True(continued);
		Assert.Equal(1, sink.Count);
		Assert.Same(failure, sink.Error);
		Assert.False(sink.Token.CanBeCanceled);
	}

	[Fact]
	public async Task ImplicitRollbackReportsFailureAndPreservesOriginalException()
	{
		var body = new ApplicationException();
		var rollback = new InvalidOperationException();
		var isolated = false;
		using var sink = new Sink(() =>
		{
			isolated = Transaction.Current == null;
			return default;
		});

		var exception = await Record.ExceptionAsync(async () =>
		{
			await using var transaction = new Transaction();
			Assert.True(transaction.Context.Enlist(new TransactionSession(_ => throw rollback)));
			await Task.Yield();
			throw body;
		});

		Assert.Same(body, exception);
		Assert.True(isolated);
		Assert.Equal(1, sink.Count);
		Assert.Same(rollback, sink.Error);
	}

	[Fact]
	public async Task NotificationCannotWaitForItself()
	{
		await using var root = new Transaction();
		Exception error = null;
		root.OnCompleted(async _ => error = await Record.ExceptionAsync(() => root.CommitAsync()));
		await root.CommitAsync().WaitAsync(TimeSpan.FromSeconds(3));
		Assert.IsType<InvalidOperationException>(error);
	}

	private sealed class Sink : ILogger, IDisposable
	{
		private readonly Func<ValueTask> _callback;

		public Sink(Func<ValueTask> callback = null)
		{
			_callback = callback;
			Logging.Loggers.Add(this);
		}

		public string Name => nameof(Sink);
		public int Count { get; private set; }
		public Exception Error { get; private set; }
		public CancellationToken Token { get; private set; }

		public ValueTask LogAsync<TLog>(TLog log, CancellationToken cancellation = default) where TLog : ILog
		{
			if(log.Source != "Zongsoft.Data.Transactions")
				return ValueTask.CompletedTask;

			this.Count++;
			this.Token = cancellation;
			this.Error = log.Exception;
			return _callback?.Invoke() ?? ValueTask.CompletedTask;
		}

		public ValueTask FlushAsync(CancellationToken cancellation = default) => ValueTask.CompletedTask;
		public void Dispose() => Logging.Loggers.Remove(this);
	}
}
