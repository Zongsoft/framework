using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Zongsoft.Common.Tests;

public class CompletionTest
{
	[Fact]
	public void RejectsUninitializedResultsAndInvalidInputs()
	{
		var completion = default(Completion<int>);
		Assert.Throws<InvalidOperationException>(() => completion.IsCompleted);
		Assert.Throws<InvalidOperationException>(() => completion.GetAwaiter());
		Assert.Throws<InvalidOperationException>(() => completion.ConfigureAwait(false));
		Assert.Throws<ArgumentNullException>("operation", () => new Completion<int>(null));
		Assert.Throws<ArgumentNullException>("scopers", () => new Completion<int>(Task.FromResult(1), new Scoper(), null));
	}

	[Fact]
	public async Task CopiesShareTheOperationAndCancelOnlyTheirOwnWait()
	{
		var source = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
		var completion = new Completion<object>(source.Task);
		var copy = completion;
		var waits = Enumerable.Range(0, 16).Select(index => ReadAsync(copy, index % 2 == 0)).ToArray();
		Assert.Same(source.Task, completion.WaitAsync());
		Assert.Same(source.Task, copy.WaitAsync());

		using var cancellation = new CancellationTokenSource();
		var canceled = copy.WaitAsync(cancellation.Token);
		cancellation.Cancel();
		var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceled);
		Assert.Equal(cancellation.Token, error.CancellationToken);
		Assert.False(completion.IsCompleted);
		Assert.All(waits, wait => Assert.False(wait.IsCompleted));

		var result = new object();
		source.SetResult(result);
		Assert.All(await Task.WhenAll(waits), value => Assert.Same(result, value));
		Assert.True(copy.IsCompleted);
		Assert.Same(result, await completion);
		Assert.Same(result, await copy);
		Assert.Same(result, await completion.WaitAsync(cancellation.Token));
	}

	[Fact]
	public async Task PropagatesOriginalFailureAndCancellation()
	{
		var failure = new ApplicationException();
		var failed = new Completion<int>(Task.FromException<int>(failure));
		using var cancellation = new CancellationTokenSource();
		var source = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		var canceled = new Completion<int>(source.Task);
		var waiting = ReadAsync(canceled, false);

		cancellation.Cancel();
		source.SetCanceled(cancellation.Token);
		Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => ReadAsync(failed, false)));
		Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => failed.WaitAsync(cancellation.Token)));
		var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
		Assert.Equal(cancellation.Token, error.CancellationToken);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReadAsync(canceled, true));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task EveryWaitChecksTheCurrentFlowAndTheOriginalScopers(bool configure)
	{
		var first = new Scoper();
		var second = new Scoper();
		var members = new[] { first, second };
		var source = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		var completion = new Completion<int>(source.Task, members);
		var waiting = ReadAsync(completion, configure);
		var replacement = new Scoper();
		members[1] = replacement;
		var canceled = new CancellationToken(true);

		using(replacement.Enter())
		{
			Assert.Same(source.Task, completion.WaitAsync());
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => completion.WaitAsync(canceled));
		}

		using(Scoper.Enter(new Scoper(), second))
		{
			await Task.Yield();
			var denied = ReadAsync(completion, configure);
			Assert.True(denied.IsFaulted);
			await Assert.ThrowsAsync<InvalidOperationException>(() => denied);
			await Assert.ThrowsAsync<InvalidOperationException>(() => completion.WaitAsync(canceled));
			Assert.False(waiting.IsCompleted);
		}

		Assert.Same(source.Task, completion.WaitAsync());

		using(first.Enter())
		{
			using(new Scoper().Enter())
				await Assert.ThrowsAsync<InvalidOperationException>(() => completion.WaitAsync().WaitAsync(TimeSpan.FromSeconds(5)));

			source.SetResult(42);
			Assert.Equal(42, await completion);
			Assert.Equal(42, await completion.WaitAsync(canceled));
		}

		Assert.Equal(42, await waiting);
	}

	[Fact]
	public async Task CapturedFlowCanWaitAfterTheOwnerExits()
	{
		var owner = new Scoper();
		var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var source = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		var completion = new Completion<int>(source.Task, owner);
		Task captured;

		using(owner.Enter())
		{
			captured = CaptureAsync();
			await Assert.ThrowsAsync<InvalidOperationException>(() => completion.WaitAsync().WaitAsync(TimeSpan.FromSeconds(5)));
		}

		ready.SetResult();
		await captured;
		source.SetResult(7);
		Assert.Equal(7, await completion);

		async Task CaptureAsync()
		{
			await ready.Task;
			Assert.Same(source.Task, completion.WaitAsync());
		}
	}

	private static async Task<T> ReadAsync<T>(Completion<T> completion, bool configure) => configure ?
		await completion.ConfigureAwait(false) :
		await completion;
}
