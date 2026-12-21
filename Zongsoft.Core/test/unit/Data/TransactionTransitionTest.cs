using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Common;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Data.Tests;

public class TransactionTransitionTest
{
	private enum Request
	{
		Commit,
		CanceledCommit,
		Rollback,
		Dispose,
	}

	private enum Scenario
	{
		Root,
		OpenChild,
		RollbackOnlyRoot,
		ClosedParent,
		ChildOfRollbackOnlyRoot,
		OpenGrandchildAfterChildRollback,
		OpenGrandchild,
	}

	[Fact]
	public Task Requests_KeepFirstAcceptedDecisionAsync() =>
		Assert.AllAsync(Enum.GetValues<Scenario>(), scenario =>
			Assert.AllAsync(Sequences(Enum.GetValues<Request>(), 4), requests => CheckRequestsAsync(scenario, requests)));

	private static async Task CheckRequestsAsync(Scenario scenario, Request[] requests)
	{
		await using var root = new Transaction();

		if(scenario is Scenario.RollbackOnlyRoot or Scenario.ChildOfRollbackOnlyRoot)
		{
			await using var sibling = new Transaction();
			await sibling.RollbackAsync();
		}

		await using var child = scenario is Scenario.Root or Scenario.RollbackOnlyRoot ? null : new Transaction();
		await using var grandchild = scenario is Scenario.OpenGrandchildAfterChildRollback or Scenario.OpenGrandchild ? new Transaction() : null;

		if(scenario == Scenario.ClosedParent)
			await root.RollbackAsync();

		if(scenario == Scenario.OpenGrandchildAfterChildRollback)
			await child.RollbackAsync();

		var transaction = scenario is Scenario.ClosedParent or Scenario.ChildOfRollbackOnlyRoot ? child : root;
		var context = transaction.Context;
		var current = grandchild ?? child ?? root;

		// 在给定的范围关系中，首次可接受的请求决定整个序列，只有根提交会被回滚标记改写。
		var canCommit = scenario is Scenario.Root or Scenario.RollbackOnlyRoot or Scenario.ChildOfRollbackOnlyRoot;
		var first = Array.FindIndex(requests, request =>
			request is Request.Rollback or Request.Dispose || canCommit && request == Request.Commit);
		var requested = first >= 0 && requests[first] == Request.Commit ? EnlistmentPhase.Commit : EnlistmentPhase.Rollback;
		var effective = scenario == Scenario.RollbackOnlyRoot ? EnlistmentPhase.Rollback : requested;
		TransactionCompletion result = null;

		for(int i = 0; i < requests.Length; i++)
		{
			var request = requests[i];
			var accepted = first >= 0 && i >= first;

			if(request == Request.Dispose)
			{
				await transaction.DisposeAsync();

				if(current == transaction)
					current = transaction == root ? null : root;
			}
			else
			{
				var phase = request == Request.Rollback ? EnlistmentPhase.Rollback : EnlistmentPhase.Commit;
				var cancellation = new CancellationToken(request == Request.CanceledCommit);
				var task = phase == EnlistmentPhase.Rollback ?
					transaction.RollbackAsync() :
					transaction.CommitAsync(cancellation);

				if(!accepted)
				{
					if(request == Request.CanceledCommit)
					{
						var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
						Assert.Equal(cancellation, exception.CancellationToken);
						Assert.True(task.IsCanceled);
					}
					else
						await Assert.ThrowsAsync<InvalidOperationException>(() => task);
				}
				else if(requested != effective || phase != requested)
					Assert.Same((await Assert.ThrowsAsync<TransactionException>(() => task)).Completion, context.Completion);
				else
					Assert.Same(await task, context.Completion);
			}

			Assert.Same(current, Transaction.Current);
			Assert.Equal(accepted, context.IsCompletionRequested);
			Assert.Equal(accepted, context.IsCompleted);

			if(!accepted)
			{
				Assert.Null(context.Completion);
				Assert.Equal(TransactionStatus.Active, context.Status);
				continue;
			}

			Assert.NotNull(context.Completion);
			result ??= context.Completion;
			Assert.Same(result, context.Completion);
			Assert.Equal(transaction == root, result.IsRoot);
			Assert.Equal(requested, result.RequestedPhase);
			Assert.Equal(effective, result.EffectivePhase);
			Assert.Equal(effective == EnlistmentPhase.Commit ? TransactionStatus.Committed : TransactionStatus.Aborted, context.Status);
			Assert.Equal(context.Status, result.Status);
		}
	}

	[Fact]
	public async Task ParticipantScope_RejectsRequestsBeforeCancellationAndExitAsync()
	{
		await using var root = new Transaction();
		var canceled = new CancellationToken(true);

		Assert.True(root.Context.Enlist(new Participant(new(EnlistmentPhase.Commit, null)), out var scoper));

		using(scoper.Enter())
		{
			// 直接发起处置，确保同步退出环境的副作用不会被异步委托的调用边界遮蔽。
			var disposal = root.DisposeAsync().AsTask();
			Assert.Same(root, Transaction.Current);
			await Assert.ThrowsAsync<InvalidOperationException>(() => disposal);
			await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync(canceled));
			await Assert.ThrowsAsync<InvalidOperationException>(() => root.RollbackAsync());
			Assert.False(root.Context.IsCompletionRequested);
		}

		Assert.Equal(TransactionStatus.Committed, (await root.CommitAsync()).Status);
	}

	[Fact]
	public async Task RollbackOnlyCommit_ReentryPrecedesCancellationAndExternalRequestsShareTheDecisionAsync()
	{
		await using var root = new Transaction();

		await using(var child = new Transaction())
			await child.RollbackAsync();

		var timeout = TimeSpan.FromSeconds(5);
		var canceled = new CancellationToken(true);
		var reentry = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		root.Context.Completed += async (_, _, _) =>
		{
			reentry.TrySetResult(await Record.ExceptionAsync(() => root.CommitAsync(canceled).WaitAsync(timeout)));
			await release.Task;
		};

		var pending = root.CommitAsync();
		Task<TransactionCompletion> repeated, rollback;
		Task disposal;

		try
		{
			// 同一调用链先拒绝反向等待，外部调用则必须等到通知结束，即使令牌已取消。
			Assert.IsType<InvalidOperationException>(await reentry.Task.WaitAsync(timeout));
			Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
			Assert.Null(root.Context.Completion);

			repeated = root.CommitAsync(canceled);
			rollback = root.RollbackAsync();
			disposal = root.DisposeAsync().AsTask();

			Assert.Null(Transaction.Current);
			Assert.False(repeated.IsCompleted);
			Assert.False(rollback.IsCompleted);
			Assert.False(disposal.IsCompleted);
		}
		finally { release.TrySetResult(); }

		var error = await Assert.ThrowsAsync<TransactionException>(() => pending.WaitAsync(timeout));
		await disposal.WaitAsync(timeout);
		Assert.Same(root.Context.Completion, error.Completion);
		Assert.Equal(EnlistmentPhase.Commit, error.Completion.RequestedPhase);
		Assert.Equal(EnlistmentPhase.Rollback, error.Completion.EffectivePhase);

		foreach(var request in new[] { repeated, rollback, root.CommitAsync(canceled), root.RollbackAsync() })
			Assert.Same(error, await Assert.ThrowsAsync<TransactionException>(() => request.WaitAsync(timeout)));
	}

	[Fact]
	public async Task ConcurrentCompletions_ShareOnlyEmptyFailureCollectionsAsync()
	{
		var first = new ApplicationException();
		var second = new ApplicationException();
		var results = await Task.WhenAll(CompleteAsync(null), CompleteAsync(first), CompleteAsync(null), CompleteAsync(second));

		Assert.Empty(results[0].Failures);
		Assert.Same(results[0].Failures, results[2].Failures);
		Assert.Same(first, Assert.Single(results[1].Failures).Exception);
		Assert.Same(second, Assert.Single(results[3].Failures).Exception);

		static async Task<TransactionCompletion> CompleteAsync(ApplicationException failure)
		{
			await using var transaction = new Transaction();
			await Task.Yield();

			if(failure == null)
				return await transaction.CommitAsync();

			Assert.True(transaction.Context.Enlist(new Participant(null, () => Task.FromException(failure))));
			Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => transaction.CommitAsync()));
			return transaction.Context.Completion;
		}
	}

	[Fact]
	public async Task RootRollback_OwnsEnlistmentsWhileChildFinishesAsync()
	{
		await using var root = new Transaction();
		await using var child = new Transaction();
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var first = new EnlistmentResult(EnlistmentPhase.Rollback, TransactionStatus.Aborted);
		var second = new EnlistmentResult(EnlistmentPhase.Rollback, TransactionStatus.Aborted);

		Assert.True(child.Context.Enlist(new Participant(first, () =>
		{
			entered.SetResult();
			return release.Task;
		})));
		Assert.True(root.Context.Enlist(new Participant(second)));

		var pending = root.RollbackAsync();

		try
		{
			await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.False(child.Context.Enlist(new Participant(first)));
			Assert.False(root.Context.Enlist(new Participant(second)));
			Assert.Empty((await child.RollbackAsync().WaitAsync(TimeSpan.FromSeconds(5))).Enlistments);
			Assert.False(root.Context.IsRollbackOnly);
			Assert.False(pending.IsCompleted);
		}
		finally { release.TrySetResult(); }

		Assert.Equal([first, second], (await pending).Enlistments);
	}

	[Theory]
	[InlineData(EnlistmentPhase.Commit)]
	[InlineData(EnlistmentPhase.Rollback)]
	public async Task Participants_DetermineStatusAndEventConditionAsync(EnlistmentPhase phase)
	{
		var commit = phase == EnlistmentPhase.Commit;
		var expected = commit ? TransactionStatus.Committed : TransactionStatus.Aborted;
		EnlistmentResult[] choices = [
			new(phase, TransactionStatus.Committed),
			new(phase, TransactionStatus.Aborted),
			new(phase, TransactionStatus.Undetermined),
			new(phase, TransactionStatus.Partial),
			new(phase, null),
			new(commit ? EnlistmentPhase.Rollback : EnlistmentPhase.Commit, null),
			new(EnlistmentPhase.Abort, null),
			new(phase, null, failures: [new(TransactionFailureKind.Decision, new InvalidOperationException())]),
		];

		for(int length = 0; length <= 3; length++)
		{
			await Assert.AllAsync(Sequences(choices, length), async results =>
			{
				await using var transaction = new Transaction();
				var feature = Assert.IsAssignableFrom<IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
				var decision = feature.PredicateAsync(null).AsTask();

				foreach(var result in results)
					Assert.True(transaction.Context.Enlist(new Participant(result)));

				// 已确认的冲突优先于未知；没有实际事务时才由逻辑决议决定状态。
				var statuses = results.Select(result => result.Status).OfType<TransactionStatus>().ToHashSet();
				var success = results.All(result =>
					(result.Phase == EnlistmentPhase.Commit) == commit && !result.HasFailures && (result.Status ?? expected) == expected);
				var mixed = statuses.Contains(TransactionStatus.Committed) && statuses.Contains(TransactionStatus.Aborted);
				var status = statuses switch
				{
					{ Count: 0 } => success ? expected : TransactionStatus.Undetermined,
					_ when statuses.Contains(TransactionStatus.Partial) || mixed => TransactionStatus.Partial,
					{ Count: 1 } => statuses.Single(),
					_ => TransactionStatus.Undetermined,
				};

				var task = commit ? transaction.CommitAsync() : transaction.RollbackAsync();
				var completion = success ? await task : (await Assert.ThrowsAsync<TransactionException>(() => task)).Completion;

				Assert.Equal(status, completion.Status);
				Assert.Equal(results, completion.Enlistments);
				Assert.True(decision.IsCompletedSuccessfully);
				Assert.Equal(status == TransactionStatus.Committed, await decision);
			});
		}
	}

	private static IEnumerable<T[]> Sequences<T>(T[] choices, int length)
	{
		if(length == 0)
			yield return [];
		else
		{
			foreach(var prefix in Sequences(choices, length - 1))
			{
				foreach(var item in choices)
					yield return [.. prefix, item];
			}
		}
	}

	private sealed class Participant(EnlistmentResult result, Func<Task> wait = null) : IEnlistment
	{
		public async ValueTask<EnlistmentResult> OnEnlistAsync(EnlistmentContext context, CancellationToken cancellation)
		{
			if(wait != null)
				await wait();

			return result;
		}
	}
}
