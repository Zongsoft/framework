using System;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;

namespace Zongsoft.Common.Tests;

public class ScoperTest
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	[Fact]
	public void NestedEntriesRestoreEachScoperIndependently()
	{
		var first = new Scoper();
		var second = new Scoper();
		Assert.False(first.IsEntered);

		using(first.Enter())
		{
			Assert.True(first.IsEntered);
			Assert.False(second.IsEntered);

			using(second.Enter())
			{
				using(first.Enter())
				{
					Assert.True(first.IsEntered);
					Assert.True(second.IsEntered);
				}

				Assert.True(first.IsEntered);
				Assert.True(second.IsEntered);
			}

			Assert.True(first.IsEntered);
			Assert.False(second.IsEntered);
		}

		Assert.False(first.IsEntered);
	}

	[Theory]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(17)]
	public void CombinedEntrySnapshotsItsMembersAndPreservesOuterEntry(int count)
	{
		var first = new Scoper();
		var second = new Scoper();
		var replacement = new Scoper();
		var members = new Scoper[count];
		Array.Fill(members, first);
		members[^1] = second;

		using(Scoper.Enter(first))
		{
			using(Scoper.Enter(members))
			{
				members[^1] = replacement;
				Assert.True(first.IsEntered);
				Assert.True(second.IsEntered);
				Assert.False(replacement.IsEntered);
			}

			Assert.True(first.IsEntered);
			Assert.False(second.IsEntered);
		}

		Assert.False(first.IsEntered);
	}

	[Fact]
	public void InvalidMembersLeaveTheCurrentFlowUnchanged()
	{
		var outer = new Scoper();
		var inner = new Scoper();

		using(outer.Enter())
		{
			Assert.Throws<ArgumentException>("scopers", () => Scoper.Enter(Array.Empty<Scoper>()));
			Assert.Throws<ArgumentNullException>("scopers", () => Scoper.Enter(inner, null));
			Assert.True(outer.IsEntered);
			Assert.False(inner.IsEntered);
		}
	}

	[Fact]
	public void RepeatedDisposalKeepsNewEntryActive()
	{
		var scoper = new Scoper();
		var entry = scoper.Enter();
		entry.Dispose();
		Assert.False(scoper.IsEntered);

		using(scoper.Enter())
		{
			entry.Dispose();
			Assert.True(scoper.IsEntered);
		}

		Assert.False(scoper.IsEntered);
	}

	[Fact]
	public void DisposingAncestorKeepsActiveEntriesAndSkipsExpiredEntries()
	{
		var outer = new Scoper();
		var middle = new Scoper();
		var inner = new Scoper();

		using(outer.Enter())
		{
			var entry = middle.Enter();

			using(inner.Enter())
			{
				entry.Dispose();
				Assert.True(inner.IsEntered);
				Assert.False(middle.IsEntered);
				Assert.True(outer.IsEntered);
			}

			using(inner.Enter())
			{
				Assert.True(outer.IsEntered);
				Assert.False(middle.IsEntered);
			}
		}

		Assert.False(outer.IsEntered);
		Assert.False(inner.IsEntered);
	}

	[Fact]
	public async Task ExceptionRestoresOuterScopeAfterAwait()
	{
		var outer = new Scoper();
		var inner = new Scoper();

		using(outer.Enter())
		{
			await Assert.ThrowsAsync<InvalidOperationException>(async () =>
			{
				using(inner.Enter())
				{
					await Task.Yield();
					Assert.True(outer.IsEntered);
					Assert.True(inner.IsEntered);
					throw new InvalidOperationException();
				}
			});

			Assert.True(outer.IsEntered);
			Assert.False(inner.IsEntered);
		}

		Assert.False(outer.IsEntered);
	}

	[Fact]
	public async Task ParallelFlowsCanEnterIndependently()
	{
		var scoper = new Scoper();
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var worker = EnterAsync();

		try
		{
			Assert.False(scoper.IsEntered);

			using(scoper.Enter())
				Assert.True(scoper.IsEntered);

			Assert.False(scoper.IsEntered);
		}
		finally { release.TrySetResult(); }

		await worker.WaitAsync(_timeout);

		async Task EnterAsync()
		{
			using var entry = scoper.Enter();
			await release.Task.WaitAsync(_timeout);
			Assert.True(scoper.IsEntered);
		}
	}

	[Fact]
	public async Task CapturedFlowKeepsOnlyActiveAncestors()
	{
		var outer = new Scoper();
		var inner = new Scoper();
		var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		using(outer.Enter())
		{
			Task child;

			using(Scoper.Enter(outer, inner))
			{
				child = Task.Run(async () =>
				{
					await resume.Task.WaitAsync(_timeout);
					Assert.True(outer.IsEntered);
					Assert.False(inner.IsEntered);
				});
			}

			//重新进入同一作用域不能令子任务捕获的旧登记再次生效。
			using(inner.Enter())
			{
				resume.SetResult();
				await child.WaitAsync(_timeout);
				Assert.True(inner.IsEntered);
			}
		}
	}

	[Theory]
	[InlineData(3)]
	[InlineData(4)]
	public void CapturedContextDoesNotKeepExpiredScoperAlive(int count)
	{
		var (context, reference) = Capture(count);
		Assert.NotNull(context);

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
		Assert.False(reference.IsAlive);
		GC.KeepAlive(context);

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (ExecutionContext, WeakReference) Capture(int count)
		{
			var scoper = new Scoper();
			var members = new Scoper[count];
			Array.Fill(members, new Scoper());
			members[^1] = scoper;
			using var entry = Scoper.Enter(members);

			return (ExecutionContext.Capture(), new WeakReference(scoper));
		}
	}
}
