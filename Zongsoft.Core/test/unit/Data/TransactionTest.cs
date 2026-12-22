using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Zongsoft.Data.Transactions;

namespace Zongsoft.Data.Tests;

public class TransactionTest
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ChildEndsBeforeItsParent(bool commit)
	{
		await using var root = Transaction.Serializable();
		await using var child = new Transaction();
		Assert.Same(root.Context, child.Context.Root);
		Assert.Equal(root.Context.IsolationLevel, child.Context.IsolationLevel);
		Assert.Same(child, Transaction.Current);
		var session = new TransactionSession();
		Assert.False(root.Context.IsEnlisted);
		Assert.True(child.Context.Enlist(session));
		Assert.True(child.Context.IsEnlisted);
		Assert.False(root.Context.Enlist(session));
		Assert.False(root.Context.Enlist(new TransactionSession()));

		await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync());
		await Assert.ThrowsAsync<InvalidOperationException>(() => root.RollbackAsync());
		Assert.Same(child, Transaction.Current);
		Assert.False(root.Context.IsCompletionRequested);

		await (commit ? child.CommitAsync() : child.RollbackAsync());
		Assert.Same(root, Transaction.Current);
		Assert.Equal(0, session.Calls);
		Assert.Equal(!commit, root.Context.IsRollbackOnly);
		Assert.Equal(TransactionStatus.Active, root.Context.Status);

		var completion = root.CommitAsync();

		if(commit)
			await completion;
		else
			await Assert.ThrowsAsync<TransactionException>(() => completion);

		Assert.Null(Transaction.Current);
		Assert.True(root.Context.IsEnlisted);
		Assert.Equal(1, session.Calls);
		Assert.Equal(commit ? TransactionStatus.Committed : TransactionStatus.Aborted, session.Decision);
		Assert.Equal(session.Decision, root.Context.Status);
	}

	[Fact]
	public async Task CaughtBusinessFailureDoesNotForceRollback()
	{
		await using var root = new Transaction();
		await using var child = Transaction.Serializable();
		Assert.Equal(root.Context.IsolationLevel, child.Context.IsolationLevel);

		try { throw new ApplicationException(); }
		catch(ApplicationException) { await child.CommitAsync(); }

		Assert.False(root.Context.IsRollbackOnly);
		await root.CommitAsync();
		Assert.Equal(TransactionStatus.Committed, root.Context.Status);
	}

	[Fact]
	public async Task DisposingAnIntermediateScopeInvalidatesOnlyItsDescendants()
	{
		await using var root = new Transaction();
		var parent = new Transaction();
		await using var child = new Transaction();
		await parent.DisposeAsync();
		Assert.Same(root, Transaction.Current);
		Assert.True(root.Context.IsRollbackOnly);
		Assert.Equal(TransactionStatus.Aborted, child.Context.Status);
		Assert.False(child.Context.Enlist(new TransactionSession()));
		await Assert.ThrowsAsync<TransactionException>(() => child.CommitAsync());
		await using var next = new Transaction();
		await next.CommitAsync();
		await root.RollbackAsync();
	}

	[Fact]
	public async Task CapturedScopeCannotSilentlyStartAnIndependentTransaction()
	{
		await using var root = new Transaction();
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var pending = Task.Run(async () =>
		{
			await release.Task;
			Assert.Same(root, Transaction.Current);
			Assert.False(root.Context.Enlist(new TransactionSession()));
			Assert.Throws<InvalidOperationException>(() => new Transaction());
			Assert.Throws<InvalidOperationException>(() => root.OnCommitted(() => default));
		});

		await root.CommitAsync();
		release.SetResult();
		await pending;
		Assert.Null(Transaction.Current);
	}

	[Fact]
	public async Task SuppressionRestoresCallerEvenOnFailure()
	{
		await using var root = new Transaction();
		await Assert.ThrowsAsync<ApplicationException>(() => TransactionContext.SuppressAsync(async () =>
		{
			Assert.Null(Transaction.Current);
			await using var independent = new Transaction();
			Assert.Null(independent.Context.Parent);
			await independent.CommitAsync();
			throw new ApplicationException();
		}).AsTask());
		Assert.Same(root, Transaction.Current);
		await root.CommitAsync();
	}

	[Fact]
	public async Task ConcurrentRootsKeepSeparateSessions()
	{
		await Task.WhenAll(Enumerable.Range(0, 20).Select(async index =>
		{
			await using var root = new Transaction();
			var session = new TransactionSession();
			Assert.True(root.Context.Enlist(session));
			await Task.Yield();
			Assert.Same(root, Transaction.Current);
			await (index % 2 == 0 ? root.CommitAsync() : root.RollbackAsync());
			Assert.Equal(index % 2 == 0 ? TransactionStatus.Committed : TransactionStatus.Aborted, session.Decision);
			Assert.Equal(1, session.Calls);
			Assert.Null(Transaction.Current);
		}));
	}
}

internal sealed class TransactionSession(Func<TransactionStatus, ValueTask<EnlistmentResult>> finish = null) : IEnlistment
{
	public int Calls { get; private set; }
	public TransactionStatus Decision { get; private set; }

	public ValueTask<EnlistmentResult> CommitAsync() => this.FinishAsync(TransactionStatus.Committed);
	public ValueTask<EnlistmentResult> RollbackAsync() => this.FinishAsync(TransactionStatus.Aborted);

	private ValueTask<EnlistmentResult> FinishAsync(TransactionStatus status)
	{
		this.Calls++;
		this.Decision = status;
		return finish == null ? ValueTask.FromResult(new EnlistmentResult(status)) : finish(status);
	}
}
