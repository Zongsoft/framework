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
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	[Fact]
	public void Failure_RejectsUndefinedKindAndMissingException()
	{
		Assert.Equal("kind", Assert.Throws<ArgumentOutOfRangeException>(() => new TransactionFailure((TransactionFailureKind)255, new ApplicationException())).ParamName);
		Assert.Equal("exception", Assert.Throws<ArgumentNullException>(() => new TransactionFailure(TransactionFailureKind.Cleanup, null)).ParamName);
	}

	[Fact]
	public async Task Enlist_SharesRootScoperOnlyWithAcceptedParticipants()
	{
		await using var root = new Transaction();
		var participant = new IdentityParticipant();
		Assert.True(root.Context.Enlist(participant, out var scoper));
		Assert.NotNull(scoper);

		await using(var child = new Transaction())
		{
			Assert.False(child.Context.Enlist(participant, out var duplicate));
			Assert.Null(duplicate);
			Assert.Same(scoper, Enlist(child.Context));

			using(scoper.Enter())
			{
				await Assert.ThrowsAsync<InvalidOperationException>(() => root.RollbackAsync());
				Assert.Equal(TransactionStatus.Committed, (await child.CommitAsync()).Status);
			}
		}

		Assert.Equal(2, (await root.CommitAsync()).Enlistments.Count);
		Assert.False(root.Context.Enlist(new IdentityParticipant(), out var closed));
		Assert.Null(closed);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Participant_DisposalInvalidatesCapturedScopeAndKeepsOuterScope(bool suspend)
	{
		await using var root = new Transaction();
		var local = new AsyncLocal<int> { Value = 1 };
		var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		await TransactionContext.SuppressAsync(async () =>
		{
			await using var other = new Transaction();
			using var outer = Enlist(root.Context).Enter();

			try
			{
				var child = await RunAsync(other);
				Assert.Equal(1, local.Value);
				resume.SetResult();
				await child.WaitAsync(_timeout);
				await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync());
			}
			finally { resume.TrySetResult(); }
		});

		Assert.Equal(TransactionStatus.Committed, (await root.CommitAsync()).Status);

		async Task<Task> RunAsync(Transaction other)
		{
			using var guard = Enlist(other.Context).Enter();
			local.Value = 2;
			if(suspend)
				await Task.Yield();

			return Task.Run(async () =>
			{
				await resume.Task;
				Assert.Equal(2, local.Value);
				Assert.Equal(TransactionStatus.Committed, (await other.CommitAsync()).Status);
				await Assert.ThrowsAsync<InvalidOperationException>(() => root.RollbackAsync());
			});
		}
	}

	[Fact]
	public async Task ExpiredParticipantScope_ReleasesRootEvenWhenContextIsCaptured()
	{
		var (context, root) = await CaptureAsync();
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
		Assert.False(root.IsAlive);
		GC.KeepAlive(context);

		static async Task<(ExecutionContext, WeakReference)> CaptureAsync()
		{
			await using var transaction = new Transaction();
			ExecutionContext captured = null;
			await TransactionContext.SuppressAsync(() =>
			{
				using var guard = Enlist(transaction.Context).Enter();
				captured = ExecutionContext.Capture();
				return ValueTask.CompletedTask;
			});

			await transaction.CommitAsync();
			return (captured, new WeakReference(transaction.Context));
		}
	}

	[Theory]
	[InlineData(TransactionStatus.Committed, TransactionStatus.Aborted, TransactionStatus.Partial)]
	[InlineData(TransactionStatus.Aborted, TransactionStatus.Aborted, TransactionStatus.Aborted)]
	[InlineData(TransactionStatus.Committed, TransactionStatus.Undetermined, TransactionStatus.Undetermined)]
	[InlineData(TransactionStatus.Undetermined, TransactionStatus.Aborted, TransactionStatus.Undetermined)]
	[InlineData(TransactionStatus.Partial, TransactionStatus.Undetermined, TransactionStatus.Partial)]
	public async Task Commit_UsesActualResults(TransactionStatus first, TransactionStatus second, TransactionStatus expected)
	{
		await using var transaction = new Transaction();
		var feature = Assert.IsAssignableFrom<IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
		Assert.True(transaction.Context.Enlist(new Participant(new(EnlistmentPhase.Commit, first, "one"))));
		Assert.True(transaction.Context.Enlist(new Participant(new(EnlistmentPhase.Commit, second, "two"))));

		if(expected == TransactionStatus.Partial)
			Assert.True(transaction.Context.Enlist(new Participant(new(EnlistmentPhase.Commit, TransactionStatus.Undetermined, "three"))));

		var error = await Assert.ThrowsAsync<TransactionException>(() => transaction.CommitAsync());
		Assert.Same(transaction.Context.Completion, error.Completion);
		Assert.Equal(expected, transaction.Context.Status);
		Assert.Equal(expected, error.Completion.Status);
		Assert.Equal(first, error.Completion.Enlistments[0].Status);
		Assert.Equal(second, error.Completion.Enlistments[1].Status);
		Assert.True(error.Completion.HasFailures);
		Assert.False(await feature.PredicateAsync(null));
	}

	[Fact]
	public async Task Commit_CleanupAndObserverFailures_AwaitOneReportAndKeepCondition()
	{
		var cleanup = new InvalidOperationException();
		var callback = new ApplicationException();
		var source = new[] { new TransactionFailure(TransactionFailureKind.Cleanup, cleanup) };
		var participant = new EnlistmentResult(EnlistmentPhase.Commit, TransactionStatus.Committed, "database", source);
		source[0] = null;
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		using var sink = new Sink(async () =>
		{
			entered.TrySetResult();
			await release.Task;
			throw new NotSupportedException();
		});

		await using var transaction = new Transaction();
		var feature = Assert.IsAssignableFrom<IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
		transaction.Context.Completed += (_, _, _) => throw callback;
		Assert.True(transaction.Context.Enlist(new Participant(participant)));
		Assert.True(transaction.Context.Enlist(new Participant(new(EnlistmentPhase.Commit, null))));
		var commit = transaction.CommitAsync();

		try
		{
			await entered.Task.WaitAsync(_timeout);
			Assert.False(commit.IsCompleted);
			Assert.True(await feature.PredicateAsync(null));
			Assert.Equal(TransactionStatus.Committed, transaction.Context.Status);
		}
		finally { release.TrySetResult(); }

		var result = await commit.WaitAsync(_timeout);
		Assert.Same(result, await transaction.CommitAsync());
		Assert.Same(result, transaction.Context.Completion);
		Assert.True(result.HasFailures);
		Assert.Equal([cleanup, callback], result.Failures.Select(item => item.Exception));
		Assert.Equal(TransactionFailureKind.Cleanup, result.Failures[0].Kind);
		Assert.Equal("database", result.Failures[0].Source);
		Assert.Equal(TransactionFailureKind.Notification, result.Failures[1].Kind);
		Assert.Equal([cleanup, callback], Assert.IsType<AggregateException>(sink.Error).InnerExceptions);
		await transaction.DisposeAsync();
		Assert.Equal(1, sink.Count);
		Assert.False(sink.Token.CanBeCanceled);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ImplicitRollback_ReportsOnceAndPreservesBodyException(bool failBody)
	{
		using var sink = new Sink();
		var body = new ApplicationException();
		var rollback = new InvalidOperationException();
		var transaction = new Transaction();

		var failure = await Record.ExceptionAsync(async () =>
		{
			await using var scope = transaction;
			Assert.True(scope.Context.Enlist(new Participant(null, rollback)));
			await Task.Yield();

			if(failBody)
				throw body;
		});

		Assert.Same(failBody ? body : null, failure);
		Assert.Equal(TransactionStatus.Undetermined, transaction.Context.Status);
		Assert.Null(transaction.Context.Completion.Exception);
		Assert.Same(rollback, Assert.Single(transaction.Context.Completion.Failures).Exception);
		await transaction.DisposeAsync();
		Assert.Equal(1, sink.Count);
		Assert.Same(rollback, sink.Error);
	}

	[Fact]
	public async Task AcceptedCancellation_IsAnUnknownCommitAndOnlyCleanupIsLogged()
	{
		using var sink = new Sink();
		await using var transaction = new Transaction();
		var error = new OperationCanceledException();
		var cleanup = new InvalidOperationException();
		Assert.True(transaction.Context.Enlist(new Participant(new(EnlistmentPhase.Commit, TransactionStatus.Undetermined, "one",
			[new(TransactionFailureKind.Commit, error), new(TransactionFailureKind.Cleanup, cleanup)]))));

		var task = transaction.CommitAsync();
		var exception = await Assert.ThrowsAsync<TransactionException>(() => task);
		Assert.True(task.IsFaulted);
		Assert.Same(error, exception.InnerException);
		Assert.Equal(TransactionStatus.Undetermined, exception.Completion.Status);
		Assert.Same(cleanup, sink.Error);
		Assert.Equal(1, sink.Count);
	}

	[Fact]
	public async Task ImplicitChildRollback_DoesNotCompleteRootOrReleaseItsCondition()
	{
		await using var root = new Transaction();
		var feature = Assert.IsAssignableFrom<IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
		var condition = feature.PredicateAsync(null).AsTask();
		var child = new Transaction();

		await child.DisposeAsync();
		Assert.Equal(EnlistmentPhase.Rollback, child.Context.Completion.RequestedPhase);
		Assert.False(child.Context.Completion.IsRoot);
		Assert.Equal(child.Context.Identifier, child.Context.Completion.Identifier);
		Assert.True(root.Context.IsRollbackOnly);
		Assert.False(root.Context.IsCompletionRequested);
		Assert.False(condition.IsCompleted);
		var error = await Assert.ThrowsAsync<TransactionException>(() => root.CommitAsync());
		Assert.Equal(TransactionStatus.Aborted, error.Completion.Status);
		Assert.False(await condition.WaitAsync(_timeout));
	}

	[Fact]
	public async Task PreCancelledCommit_DisposalStillRollsBackAndRejectsLateCommit()
	{
		var transaction = new Transaction();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transaction.CommitAsync(new CancellationToken(true)));
		Assert.False(transaction.Context.IsCompletionRequested);
		Assert.Null(transaction.Context.Completion);

		await transaction.DisposeAsync();
		var result = transaction.Context.Completion;
		Assert.Equal(EnlistmentPhase.Rollback, result.RequestedPhase);
		Assert.Equal(TransactionStatus.Aborted, result.Status);
		Assert.Same(result, await transaction.RollbackAsync());
		Assert.Same(result, (await Assert.ThrowsAsync<TransactionException>(() => transaction.CommitAsync())).Completion);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ParentCommit_RejectsActiveDescendantsUntilNotificationsFinish(bool rollback)
	{
		await using var root = new Transaction();
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var worker = Task.Run(async () =>
		{
			await using var child = new Transaction();
			await using var grandchild = new Transaction();
			await Assert.ThrowsAsync<InvalidOperationException>(() => child.CommitAsync());
			grandchild.Context.Completed += (_, _, _) =>
			{
				entered.TrySetResult();
				return new(release.Task);
			};

			await (rollback ? grandchild.RollbackAsync() : grandchild.CommitAsync());
			await child.CommitAsync();
		});

		try
		{
			await entered.Task.WaitAsync(_timeout);
			await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync().WaitAsync(_timeout));
			Assert.False(root.Context.IsCompletionRequested);
			Assert.Equal(TransactionStatus.Active, root.Context.Status);
			Assert.True(root.Context.Enlist(new Participant(new(rollback ? EnlistmentPhase.Rollback : EnlistmentPhase.Commit, null))));
		}
		finally { release.TrySetResult(); }

		await worker.WaitAsync(_timeout);
		if(rollback)
			await Assert.ThrowsAsync<TransactionException>(() => root.CommitAsync());
		else
			await root.CommitAsync();

		Assert.Equal(rollback ? TransactionStatus.Aborted : TransactionStatus.Committed, root.Context.Status);
		Assert.Single(root.Context.Completion.Enlistments);
	}

	[Fact]
	public async Task ParentCommit_RejectsChildUntilReportFinishes()
	{
		await using var root = new Transaction();
		await using var child = new Transaction();
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		using var sink = new Sink(() =>
		{
			entered.TrySetResult();
			return new(release.Task);
		});
		child.Context.Completed += (_, _, _) => throw new ApplicationException();

		var pending = child.CommitAsync();

		try
		{
			await entered.Task.WaitAsync(_timeout);
			Assert.True(child.Context.IsCompleted);
			Assert.False(pending.IsCompleted);
			await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync().WaitAsync(_timeout));
			Assert.False(root.Context.IsCompletionRequested);
		}
		finally { release.TrySetResult(); }

		await pending.WaitAsync(_timeout);
		await child.DisposeAsync();
		Assert.Equal(TransactionStatus.Committed, (await root.CommitAsync()).Status);
		Assert.Equal(1, sink.Count);
	}

	[Fact]
	public async Task ParentCommit_RefusalPreservesRollbackOnlyAndAllowsRetry()
	{
		await using var root = new Transaction();
		await using var child = new Transaction();
		await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync());
		Assert.False(root.Context.IsCompletionRequested);
		await child.RollbackAsync();
		Assert.True(root.Context.IsRollbackOnly);
		Assert.Throws<InvalidOperationException>(() => new Transaction());
		await child.DisposeAsync();
		await Assert.ThrowsAsync<TransactionException>(() => root.CommitAsync());
		Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
		Assert.Throws<InvalidOperationException>(() => new Transaction());
	}

	[Fact]
	public async Task RegistrationChecksBothExplicitAndCurrentScopesUnderTheSameRoot()
	{
		await using var root = new Transaction();
		var ready = new TaskCompletionSource<TransactionContext>(TaskCreationOptions.RunContinuationsAsynchronously);
		var branch = CheckAsync();
		await using var sibling = new Transaction();
		ready.SetResult(sibling.Context);
		await branch;

		await sibling.CommitAsync();
		await sibling.DisposeAsync();
		Assert.False(sibling.Context.Enlist(new Participant(null)));
		var result = await root.CommitAsync();
		Assert.Empty(result.Enlistments);

		async Task CheckAsync()
		{
			await using var child = new Transaction();
			var other = await ready.Task;
			Assert.Same(child, Transaction.Current);
			Assert.Same(child.Context.Parent, other.Parent);
			await child.CommitAsync();
			Assert.False(root.Context.Enlist(new Participant(null)));
			Assert.False(other.Enlist(new Participant(null)));
		}
	}

	[Fact]
	public async Task OutOfOrderDisposal_SkipsExitedAncestorsAndRejectsLateWork()
	{
		var root = new Transaction();
		var middle = new Transaction();
		await using var inner = new Transaction();
		await middle.DisposeAsync();
		Assert.Same(inner, Transaction.Current);
		Assert.False(inner.Context.Enlist(new Participant(null)));
		Assert.Throws<InvalidOperationException>(() => new Transaction());
		await Assert.ThrowsAsync<InvalidOperationException>(() => inner.CommitAsync());
		await root.DisposeAsync();
		await inner.DisposeAsync();
		Assert.Null(Transaction.Current);
		await using var next = new Transaction();
		Assert.Null(next.Context.Parent);
		await next.CommitAsync();
	}

	[Fact]
	public async Task NestedObserver_CannotAwaitPendingRootConditionOrItsOwnCompletion()
	{
		await using var root = new Transaction();
		var feature = Assert.IsAssignableFrom<IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
		await using var child = new Transaction();
		Exception condition = null, self = null;
		child.Context.Completed += async (_, _, _) =>
		{
			await Task.Yield();
			condition = await Record.ExceptionAsync(() => feature.PredicateAsync(null).AsTask());
			self = await Record.ExceptionAsync(() => child.DisposeAsync().AsTask());
		};

		var result = await child.CommitAsync().WaitAsync(_timeout);
		Assert.False(result.HasFailures);
		Assert.IsType<InvalidOperationException>(condition);
		Assert.IsType<InvalidOperationException>(self);
		Assert.Same(child, Transaction.Current);
		await child.DisposeAsync();
		await root.CommitAsync();
		Assert.True(await feature.PredicateAsync(null));
	}

	[Fact]
	public async Task SuppressAsync_IsolatesOnlyTheAmbientTransactionAndRestoresOnFailure()
	{
		await using var root = new Transaction();
		var marker = new AsyncLocal<int> { Value = 42 };
		var error = new ApplicationException();
		var operation = TransactionContext.SuppressAsync(async () =>
		{
			Assert.Null(Transaction.Current);
			await Task.Yield();
			Assert.Null(TransactionContext.Current);
			Assert.Equal(42, marker.Value);
			await using var isolated = new Transaction();
			Assert.Null(isolated.Context.Parent);
			throw error;
		});

		Assert.Same(root, Transaction.Current);
		Assert.Same(error, await Assert.ThrowsAsync<ApplicationException>(() => operation.AsTask()));
		Assert.Same(root, Transaction.Current);
		Assert.False(root.Context.IsRollbackOnly);
		await root.CommitAsync();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Participant_ScopeEndsWithCallbackEvenInCapturedFlows(bool fail)
	{
		await using var root = new Transaction();
		var feature = Assert.IsAssignableFrom<IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<TransactionCompletion> later = null;
		var error = new ApplicationException();

		try
		{
			var operation = InvokeAsync();

			if(fail)
				Assert.Same(error, await Assert.ThrowsAsync<ApplicationException>(() => operation.AsTask()));
			else
				Assert.Equal(EnlistmentPhase.Commit, (await operation).Phase);

			Assert.Same(root, Transaction.Current);
			Assert.False(root.Context.IsCompletionRequested);
		}
		finally { release.TrySetResult(); }

		Assert.Equal(TransactionStatus.Committed, (await later.WaitAsync(_timeout)).Status);

		async ValueTask<EnlistmentResult> InvokeAsync()
		{
			using var scope = Enlist(root.Context).Enter();
			await Task.Yield();
			await Assert.ThrowsAsync<InvalidOperationException>(() => root.RollbackAsync().WaitAsync(_timeout));
			await Assert.ThrowsAsync<InvalidOperationException>(() => feature.PredicateAsync(null).AsTask().WaitAsync(_timeout));
			later = Task.Run(async () =>
			{
				await release.Task;
				return await root.CommitAsync();
			});

			if(fail)
				throw error;

			return new(EnlistmentPhase.Commit, null);
		}
	}

	[Fact]
	public async Task Reporting_FallbackRemainsOutsideTransaction()
	{
		await using var root = new Transaction();
		using var sink = new Sink(async () =>
		{
			await Task.Yield();
			throw new ApplicationException();
		});
		using var listener = new FallbackListener();
		System.Diagnostics.Trace.Listeners.Add(listener);

		try
		{
			root.Context.Completed += (_, _, _) => throw new ApplicationException();
			var result = await root.CommitAsync().WaitAsync(_timeout);
			Assert.Equal(1, sink.Count);
			Assert.Equal(1, listener.Count);
			Assert.Null(listener.Current);
			Assert.Same(root, Transaction.Current);
			Assert.Equal(TransactionStatus.Committed, result.Status);
			Assert.Single(result.Failures);
		}
		finally { System.Diagnostics.Trace.Listeners.Remove(listener); }
	}

	[Fact]
	public async Task Reporting_IsolatedFromAmbientAndRejectsReentrantCompletion()
	{
		await using var root = new Transaction();
		Transaction current = root;
		Exception reentry = null;
		using var sink = new Sink(async () =>
		{
			await Task.Yield();
			current = Transaction.Current;
			reentry = await Record.ExceptionAsync(() => root.CommitAsync());
		});
		root.Context.Completed += (_, _, _) => throw new ApplicationException();
		var result = await root.CommitAsync().WaitAsync(_timeout);
		Assert.Null(current);
		Assert.IsType<InvalidOperationException>(reentry);
		Assert.Same(root, Transaction.Current);
		Assert.Equal(TransactionStatus.Committed, result.Status);
		Assert.Equal(1, sink.Count);
	}

	[Fact]
	public async Task Enlist_UsesReferenceIdentityWithoutInvokingParticipantEquality()
	{
		await using var root = new Transaction();
		var first = new IdentityParticipant();
		var second = new IdentityParticipant();
		Assert.True(root.Context.Enlist(first));
		Assert.False(root.Context.Enlist(first));
		Assert.True(root.Context.Enlist(second));
		Assert.Equal(2, (await root.CommitAsync()).Enlistments.Count);
	}

	private static Scoper Enlist(TransactionContext context)
	{
		Assert.True(context.Enlist(new IdentityParticipant(), out var scoper));
		return scoper;
	}

	private sealed class IdentityParticipant : IEnlistment
	{
		public override bool Equals(object obj) => throw new InvalidOperationException();
		public override int GetHashCode() => throw new InvalidOperationException();
		public ValueTask<EnlistmentResult> OnEnlistAsync(EnlistmentContext context, CancellationToken cancellation) =>
			ValueTask.FromResult(new EnlistmentResult(context.Phase, null));
	}

	private sealed class Participant(EnlistmentResult result, Exception error = null) : IEnlistment
	{
		public ValueTask<EnlistmentResult> OnEnlistAsync(EnlistmentContext context, CancellationToken cancellation) =>
			error == null ? ValueTask.FromResult(result) : ValueTask.FromException<EnlistmentResult>(error);
	}

	private sealed class FallbackListener : System.Diagnostics.TraceListener
	{
		public int Count { get; private set; }
		public Transaction Current { get; private set; }
		public override void Write(string message) { }
		public override void WriteLine(string message) { }
		public override void TraceEvent(System.Diagnostics.TraceEventCache cache, string source, System.Diagnostics.TraceEventType type, int id, string format, params object[] args)
		{
			this.Count++;
			this.Current = Transaction.Current;
		}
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
