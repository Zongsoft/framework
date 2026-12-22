using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Zongsoft.Data.Transactions;

namespace Zongsoft.Data.Tests;

public class TransactionLifecycleTest
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DecisionRestoresCallerBeforeSessionFinishes(bool commit)
	{
		await using var transaction = new Transaction();
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var session = new TransactionSession(async decision =>
		{
			await gate.Task;
			return new(decision);
		});
		Assert.True(transaction.Context.Enlist(session));
		using var cancellation = new CancellationTokenSource();
		var pending = commit ? transaction.CommitAsync(cancellation.Token) : transaction.RollbackAsync(cancellation.Token);
		Assert.Null(Transaction.Current);
		Assert.False(pending.IsCompleted);
		Assert.True(transaction.Context.IsCompletionRequested);
		Assert.False(transaction.Context.Enlist(new TransactionSession()));
		Assert.Throws<InvalidOperationException>(() => transaction.OnCompleted(_ => default));
		cancellation.Cancel();
		var duplicate = commit ? transaction.CommitAsync() : transaction.RollbackAsync();
		await Assert.ThrowsAsync<TransactionException>(() => commit ? transaction.RollbackAsync() : transaction.CommitAsync());
		gate.SetResult();
		await Task.WhenAll(pending, duplicate);
		Assert.Equal(1, session.Calls);
		Assert.Equal(commit ? TransactionStatus.Committed : TransactionStatus.Aborted, transaction.Context.Status);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ActivityGuardsAcceptanceAndCanBeReleasedTwice(bool commit)
	{
		await using var transaction = new Transaction();
		Assert.True(transaction.Context.Enlist(new TransactionSession(), out var context));
		var first = context.Enter();
		using var second = context.Enter();
		first.Dispose();
		first.Dispose();
		await Assert.ThrowsAsync<InvalidOperationException>(() => commit ? transaction.CommitAsync() : transaction.RollbackAsync());
		Assert.Same(transaction, Transaction.Current);
		Assert.False(transaction.Context.IsCompletionRequested);
		second.Dispose();
		await (commit ? transaction.CommitAsync() : transaction.RollbackAsync());
		Assert.Throws<InvalidOperationException>(() => context.Enter());
	}

	[Fact]
	public async Task ForcedDisposalDoesNotWaitForDescendantsOrLogicalActivities()
	{
		var root = new Transaction();
		var session = new TransactionSession();
		Assert.True(root.Context.Enlist(session, out var context));
		using var activity = context.Enter();
		await using var child = new Transaction();
		await using var deeper = new Transaction();
		await root.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
		Assert.Null(Transaction.Current);
		Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
		Assert.Equal(TransactionStatus.Aborted, child.Context.Status);
		Assert.Equal(TransactionStatus.Aborted, deeper.Context.Status);
		Assert.Throws<InvalidOperationException>(() => context.Enter());
		await root.DisposeAsync();
		Assert.Equal(1, session.Calls);
	}

	[Fact]
	public async Task PrecanceledCommitKeepsTransactionActiveAndRollbackCannotBeCancelled()
	{
		await using var transaction = new Transaction();
		var cancelled = new CancellationToken(true);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transaction.CommitAsync(cancelled));
		Assert.False(transaction.Context.IsCompletionRequested);
		Assert.Same(transaction, Transaction.Current);
		await transaction.RollbackAsync(cancelled);
		Assert.Equal(TransactionStatus.Aborted, transaction.Context.Status);
		await Assert.ThrowsAsync<TransactionException>(() => transaction.CommitAsync());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RollbackFailureRetainsBusinessFailureOnce(bool sameFailure)
	{
		await using var root = new Transaction();
		var body = new ApplicationException();
		Exception failure = sameFailure ? body : new InvalidOperationException();
		Assert.True(root.Context.Enlist(new TransactionSession(_ => throw failure)));
		var error = await Record.ExceptionAsync(() => root.RollbackAsync(body));

		if(sameFailure)
			Assert.Same(body, error);
		else
			Assert.Equal(new[] { body, failure }, Assert.IsType<AggregateException>(error).InnerExceptions);

		Assert.Equal(TransactionStatus.Undetermined, root.Context.Status);
		await root.DisposeAsync();
	}

	[Fact]
	public async Task RejectedReentryKeepsProviderInTheClosingTransaction()
	{
		await using var root = new Transaction();
		Assert.True(root.Context.Enlist(new TransactionSession(async status =>
		{
			Assert.Same(root, Transaction.Current);
			var reentry = root.CommitAsync();
			await Assert.ThrowsAsync<InvalidOperationException>(() => reentry);
			Assert.Same(root, Transaction.Current);
			Assert.Throws<InvalidOperationException>(() => new Transaction());
			return new(status);
		})));

		await root.CommitAsync();
		Assert.Null(Transaction.Current);
	}

	[Fact]
	public async Task ImplicitChildRollbackPreventsCommitButDoesNotEndRoot()
	{
		await using var root = new Transaction();
		await new Transaction().DisposeAsync();
		Assert.True(root.Context.IsRollbackOnly);
		Assert.False(root.Context.IsCompletionRequested);
		Assert.True(root.Context.Enlist(new TransactionSession()));
		var failure = await Assert.ThrowsAsync<TransactionException>(() => root.CommitAsync());
		Assert.Equal(TransactionStatus.Aborted, failure.Status);
	}
}
