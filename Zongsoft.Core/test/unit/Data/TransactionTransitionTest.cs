using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Zongsoft.Data.Transactions;

namespace Zongsoft.Data.Tests;

public class TransactionTransitionTest
{
	[Theory]
	[InlineData(false, TransactionStatus.Aborted)]
	[InlineData(true, TransactionStatus.Committed)]
	[InlineData(true, TransactionStatus.Aborted)]
	[InlineData(false, TransactionStatus.Undetermined)]
	[InlineData(true, TransactionStatus.Undetermined)]
	[InlineData(false, TransactionStatus.Committed)]
	public async Task DecisionUsesActualDatabaseStatus(bool commit, TransactionStatus status)
	{
		await using var root = new Transaction();
		var session = new TransactionSession(_ => ValueTask.FromResult(new EnlistmentResult(status)));
		Assert.True(root.Context.Enlist(session));
		var error = await Record.ExceptionAsync(() => commit ? root.CommitAsync() : root.RollbackAsync());

		if(status == (commit ? TransactionStatus.Committed : TransactionStatus.Aborted))
			Assert.Null(error);
		else
			Assert.Equal(status, Assert.IsType<TransactionException>(error).Status);

		Assert.Equal(status, root.Context.Status);
		Assert.Equal(1, session.Calls);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ProviderCancellationAfterAcceptanceIsNotCallerCancellation(bool commit)
	{
		await using var root = new Transaction();
		var failure = new OperationCanceledException();
		Assert.True(root.Context.Enlist(new TransactionSession(_ => throw failure)));
		var completion = commit ? root.CommitAsync() : root.RollbackAsync();
		var result = await Assert.ThrowsAsync<TransactionException>(() => completion);
		Assert.Same(failure, result.InnerException);
		Assert.False(completion.IsCanceled);
		Assert.Equal(TransactionStatus.Undetermined, root.Context.Status);
	}

	[Fact]
	public async Task ValidationFailureWithSuccessfulRollbackRunsCompensation()
	{
		await using var root = new Transaction();
		var failure = new ApplicationException();
		var invoked = false;
		root.OnRollbacked(() =>
		{
			invoked = true;
			return default;
		});
		Assert.True(root.Context.Enlist(new TransactionSession(_ => ValueTask.FromResult(new EnlistmentResult(TransactionStatus.Aborted, failure)))));
		Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => root.CommitAsync()));
		Assert.True(invoked);
		Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
	}

	[Fact]
	public async Task RegistrationAndDecisionAreAtomic()
	{
		for(int i = 0; i < 100; i++)
		{
			await using var transaction = new Transaction();
			var session = new TransactionSession();
			var register = Task.Run(() => transaction.Context.Enlist(session));
			await transaction.CommitAsync();
			Assert.Equal(await register ? 1 : 0, session.Calls);
			Assert.Null(Transaction.Current);
		}
	}

	[Fact]
	public async Task ActivityAndDecisionAreAtomic()
	{
		for(int i = 0; i < 100; i++)
		{
			await using var transaction = new Transaction();
			Assert.True(transaction.Context.Enlist(new TransactionSession(), out var context));
			var enter = Task.Run(() =>
			{
				try { return context.Enter(); }
				catch(InvalidOperationException) { return null; }
			});
			var completion = transaction.CommitAsync();
			var activity = await enter;

			if(activity != null)
			{
				await Assert.ThrowsAsync<InvalidOperationException>(() => completion);
				activity.Dispose();
				await transaction.CommitAsync();
			}
			else
				await completion;

			Assert.Equal(TransactionStatus.Committed, transaction.Context.Status);
		}
	}
}
