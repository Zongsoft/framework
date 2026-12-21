using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.Concurrent;

using Zongsoft.Common;
using Zongsoft.Collections;

namespace Zongsoft.Components.Tests;

[Collection(Data.Transactions.Tests.TransactionEventDispatchCollection.Name)]
public class EventDispatcherTest
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task PredicateReceivesEventAndParametersAndControlsDelivery(bool allow)
	{
		var argument = Context(4);
		argument.Parameters["allowed"] = allow;
		var calls = 0;
		var feature = new Condition((value, parameters, cancellation) =>
		{
			calls++;
			Assert.Same(argument, value);
			Assert.Same(argument.Parameters, parameters);
			return ValueTask.FromResult((bool)parameters["allowed"]);
		});
		var pipeline = new ProbePipeline();
		await using var dispatcher = new EventDispatcher(new Provider(feature, feature)) { Pipeline = pipeline };
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();

		await dispatcher.DispatchAsync(argument, executor);

		Assert.Equal(1, calls);
		Assert.Equal(allow ? 1 : 0, pipeline.Calls);
		Assert.Equal(allow ? 1 : 0, executor.Contexts.Count);
	}

	[Fact]
	public void RejectsUninitializedCompletionBeforeAdmission()
	{
		Assert.Throws<InvalidOperationException>(() => Feature.Defer(default));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SharedFeatureProtectsDirectWaitsButAllowsDeferredDelivery(bool allow)
	{
		var source = NewGate();
		var scoper = new Scoper();
		var feature = Feature.Defer(new Completion<bool>(source.Task, scoper));
		var predicate = Assert.IsAssignableFrom<IPredication>(feature);
		var executor = new ProbeExecutor();
		var argument = Context(1);
		await using var dispatcher = new EventDispatcher(new Provider(feature, feature));
		await dispatcher.StartAsync();
		using var cancellation = new CancellationTokenSource();
		var canceled = predicate.PredicateAsync(null, cancellation.Token).AsTask();
		var outside = predicate.PredicateAsync(null).AsTask();
		Assert.Same(source.Task, outside);

		using(scoper.Enter())
		{
			await Task.Yield();
			var first = predicate.PredicateAsync(null).AsTask();
			var second = predicate.PredicateAsync(argument, argument.Parameters).AsTask();
			Assert.True(first.IsFaulted);
			Assert.True(second.IsFaulted);
			await Assert.ThrowsAsync<InvalidOperationException>(() => first);
			await Assert.ThrowsAsync<InvalidOperationException>(() => second);
			await dispatcher.DispatchAsync(argument, executor);
			await dispatcher.DispatchAsync(Context(2), executor);
			Assert.Empty(executor.Contexts);

			cancellation.Cancel();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceled);
			Assert.False(outside.IsCompleted);
			source.SetResult(allow);
			Assert.Equal(allow, await predicate.PredicateAsync(null));
		}

		await dispatcher.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
		Assert.Equal(allow, await outside);

		if(allow)
		{
			Assert.Equal([1, 2], executor.Contexts.Select(context => Value(context.Argument)));
			Assert.All(executor.Contexts, context => Assert.Same(feature, Assert.Single(context.Features)));
		}
		else
			Assert.Empty(executor.Contexts);
	}

	[Fact]
	public async Task DeliveryQueuesFollowFeatureIdentityEvenWithTheSameCompletion()
	{
		var completion = new Completion<bool>(Task.FromResult(true));
		var first = Feature.Defer(completion);
		var second = Feature.Defer(completion);
		Assert.NotSame(first, second);

		var provider = new Provider(first);
		var release = NewGate();
		var holding = new ProbeExecutor(() => new(release.Task));
		var queued = new ProbeExecutor();
		var independent = new ProbeExecutor();
		await using var dispatcher = new EventDispatcher(provider);
		await dispatcher.StartAsync();
		var pending = dispatcher.DispatchAsync(Context(1), holding).AsTask();

		try
		{
			await holding.Received.WaitAsync(TimeSpan.FromSeconds(5));
			await dispatcher.DispatchAsync(Context(2), queued);
			provider.Features = [second];
			await dispatcher.DispatchAsync(Context(3), independent);

			Assert.Same(second, Assert.Single(Assert.Single(independent.Contexts).Features));
			Assert.Empty(queued.Contexts);
		}
		finally
		{
			release.TrySetResult(true);
			await pending.WaitAsync(TimeSpan.FromSeconds(5));
		}

		await dispatcher.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
		Assert.Same(first, Assert.Single(Assert.Single(queued.Contexts).Features));
	}

	[Fact]
	public async Task EqualTasksStillRequireEachConditionsApproval()
	{
		var veto = new EquivalentTask(false);
		var permit = new EquivalentTask(true);
		var first = Feature.Defer(new Completion<bool>(veto));
		var second = Feature.Defer(new Completion<bool>(permit));
		var provider = new Provider(first, second);
		var executor = new ProbeExecutor();
		await using var dispatcher = new EventDispatcher(provider);
		await dispatcher.StartAsync();

		await dispatcher.DispatchAsync(Context(1), executor);
		provider.Features = [second];
		await dispatcher.DispatchAsync(Context(2), executor);

		// 第二项先放行，第一项仍能否决队首事件，后继事件只依赖第二项。
		permit.Start(TaskScheduler.Default);
		await permit;
		veto.Start(TaskScheduler.Default);
		await veto;
		await executor.Received.WaitAsync(TimeSpan.FromSeconds(5));
		await dispatcher.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

		Assert.Equal(2, Value(Assert.Single(executor.Contexts).Argument));
	}

	[Fact]
	public async Task SharedFeaturePreservesOriginalFailure()
	{
		var failure = new ApplicationException();
		var feature = Feature.Defer(new Completion<bool>(Task.FromException<bool>(failure)));
		await using var dispatcher = new EventDispatcher(new Provider(feature));
		await dispatcher.StartAsync();
		var executor = new ProbeExecutor();
		var error = await Assert.ThrowsAsync<ApplicationException>(() => dispatcher.DispatchAsync(Context(1), executor).AsTask());
		Assert.Same(failure, error);
		Assert.Empty(executor.Contexts);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task PipelineRunsOnlyAfterEnvironmentAllowsDelivery(bool allow)
	{
		var gate = NewGate();
		var feature = Bind(gate);
		var pipeline = new ProbePipeline();
		await using var dispatcher = new EventDispatcher(new Provider(feature)) { Pipeline = pipeline };
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();
		await dispatcher.DispatchAsync(Context(7), executor);

		Assert.Equal(0, pipeline.Calls);
		gate.SetResult(allow);
		await dispatcher.StopAsync();

		Assert.Equal(allow ? 1 : 0, pipeline.Calls);

		if(allow)
		{
			var context = Assert.Single(executor.Contexts);
			Assert.Equal(7, Value(context.Argument));
			Assert.Same(feature, Assert.Single(context.Features));
			Assert.Same(pipeline, context.Parameters["pipeline"]);
		}
		else
			Assert.Empty(executor.Contexts);
	}

	[Fact]
	public async Task PipelineReplaysExecutorWithCapturedFeaturesParametersAndCancellation()
	{
		using var cancellation = new CancellationTokenSource();
		using var execution = new CancellationTokenSource();
		var provider = new Provider(new Condition((_, _, _) => ValueTask.FromResult(true)));
		var pipeline = new ProbePipeline
		{
			Executing = async (next, argument, parameters, token) =>
			{
				Assert.Equal(cancellation.Token, token);
				await next(argument, parameters, execution.Token);
				await next(argument, parameters, execution.Token);
			},
		};
		await using var dispatcher = new EventDispatcher(provider) { Pipeline = pipeline };
		var executor = new ProbeExecutor();
		var filter = new ProbeFilter();
		executor.Filters.Add(filter);
		await dispatcher.StartAsync();
		await dispatcher.DispatchAsync(Context(3), executor, cancellation.Token);

		Assert.Equal(1, pipeline.Calls);
		Assert.Equal(1, provider.Reads);
		Assert.Equal(["before", "after", "before", "after"], filter.Calls);
		var contexts = executor.Contexts.ToArray();
		Assert.Equal(2, contexts.Length);
		Assert.NotSame(contexts[0], contexts[1]);
		Assert.Same(contexts[0].Argument, contexts[1].Argument);
		Assert.Same(contexts[0].Parameters, contexts[1].Parameters);
		Assert.All(contexts, context =>
		{
			Assert.Same(provider.Features[0], Assert.Single(context.Features));
			Assert.Same(pipeline, context.Parameters["pipeline"]);
		});
		Assert.Equal([execution.Token, execution.Token], executor.Tokens);
	}

	[Fact]
	public async Task PipelineIsReusedAndCanOnlyBeReplacedAfterStop()
	{
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var pipeline = new ProbePipeline();
		var replacement = new ProbePipeline();
		await using var dispatcher = new EventDispatcher(new FeatureProvider()) { Pipeline = pipeline };
		var executor = new ProbeExecutor(() => new(release.Task));
		await dispatcher.StartAsync();
		var pending = dispatcher.DispatchAsync(Context(1), executor).AsTask();
		await executor.Received.WaitAsync(TimeSpan.FromSeconds(10));

		try
		{
			Assert.Throws<InvalidOperationException>(() => dispatcher.Pipeline = replacement);
			var stopping = dispatcher.StopAsync();
			Assert.False(stopping.IsCompleted);
			Assert.Throws<InvalidOperationException>(() => dispatcher.Pipeline = null);
			release.SetResult();
			await Task.WhenAll(pending, stopping).WaitAsync(TimeSpan.FromSeconds(10));
		}
		finally { release.TrySetResult(); }

		await dispatcher.StartAsync();
		await dispatcher.DispatchAsync(Context(2), executor);
		await dispatcher.StopAsync();
		Assert.Equal(2, pipeline.Calls);
		Assert.Same(pipeline, dispatcher.Pipeline);

		dispatcher.Pipeline = replacement;
		await dispatcher.StartAsync();
		await dispatcher.DispatchAsync(Context(3), executor);
		await dispatcher.StopAsync();
		Assert.Equal(2, pipeline.Calls);
		Assert.Equal(1, replacement.Calls);

		dispatcher.Pipeline = null;
		await dispatcher.StartAsync();
		await dispatcher.DispatchAsync(Context(4), executor);
		await dispatcher.StopAsync();
		dispatcher.Pipeline = replacement;
		await dispatcher.DisposeAsync();
		Assert.Equal(4, executor.Contexts.Count);
		Assert.Equal(1, replacement.Calls);
		Assert.False(pipeline.Disposed);
		Assert.False(replacement.Disposed);
	}

	[Fact]
	public async Task GlobalAndExplicitProvidersAreCombinedByIdentity()
	{
		var shared = new Provider(new Condition((_, _, _) => ValueTask.FromResult(true)));
		var other = new Provider(new Condition((_, _, _) => ValueTask.FromResult(true)));
		await using var dispatcher = new EventDispatcher(new FeatureProvider(FeatureProvider.Default, shared, shared, other));
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();
		FeatureProvider.Default.Providers.Add(shared);

		try
		{
			await dispatcher.DispatchAsync(Context(1), executor);

			Assert.Equal(1, shared.Reads);
			Assert.Equal(1, other.Reads);
			var features = Assert.Single(executor.Contexts).Features;
			Assert.Equal(2, features.Count);
			Assert.Contains(shared.Features[0], features);
			Assert.Contains(other.Features[0], features);
		}
		finally { FeatureProvider.Default.Providers.Remove(shared); }
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ComposingWithDefaultPreservesTransactionCondition(bool commit)
	{
		var provider = new Provider(new Condition((_, _, _) => ValueTask.FromResult(true)));
		await using var dispatcher = new EventDispatcher(new FeatureProvider(FeatureProvider.Default, provider));
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();

		await using(var transaction = new Data.Transaction())
		{
			await dispatcher.DispatchAsync(Context(1), executor);

			Assert.Empty(executor.Contexts);
			Assert.Equal(1, provider.Reads);

			if(commit)
				await transaction.CommitAsync();
			else
				await transaction.RollbackAsync();
		}

		await dispatcher.StopAsync();

		if(commit)
		{
			var context = Assert.Single(executor.Contexts);
			Assert.Equal(2, context.Features.Count);
			Assert.Contains(provider.Features[0], context.Features);
		}
		else
			Assert.Empty(executor.Contexts);
	}

	[Fact]
	public async Task EnvironmentSnapshotPrecedesProviderCallbacks()
	{
		var second = new Provider();
		var third = new Provider();
		var first = new Provider
		{
			Capturing = () =>
			{
				if(FeatureProvider.Default.Providers.Remove(second))
					FeatureProvider.Default.Providers.Add(third);
			},
		};
		await using var dispatcher = new EventDispatcher();
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();
		FeatureProvider.Default.Providers.Add(first);
		FeatureProvider.Default.Providers.Add(second);

		try
		{
			await dispatcher.DispatchAsync(Context(1), executor);

			Assert.Equal(1, first.Reads);
			Assert.Equal(1, second.Reads);
			Assert.Equal(0, third.Reads);

			await dispatcher.DispatchAsync(Context(2), executor);

			Assert.Equal(2, first.Reads);
			Assert.Equal(1, second.Reads);
			Assert.Equal(1, third.Reads);
			Assert.Equal(2, executor.Contexts.Count);
		}
		finally
		{
			FeatureProvider.Default.Providers.Remove(first);
			FeatureProvider.Default.Providers.Remove(second);
			FeatureProvider.Default.Providers.Remove(third);
		}
	}

	[Fact]
	public async Task CompositeCopiesConstructorSources()
	{
		var first = new Provider();
		var second = new Provider();
		IFeatureProvider[] providers = [first];
		await using var dispatcher = new EventDispatcher(new FeatureProvider(providers));
		providers[0] = second;
		await dispatcher.StartAsync();

		await dispatcher.DispatchAsync(Context(1), new ProbeExecutor());

		Assert.Equal(1, first.Reads);
		Assert.Equal(0, second.Reads);
	}

	[Fact]
	public async Task ExplicitProviderOwnsAllConditions()
	{
		await using var dispatcher = new EventDispatcher(new FeatureProvider());
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();
		await using var transaction = new Data.Transaction();

		await dispatcher.DispatchAsync(Context(1), executor);

		Assert.Empty(Assert.Single(executor.Contexts).Features);
		Assert.Equal(Data.Transactions.TransactionStatus.Active, transaction.Context.Status);
		await transaction.RollbackAsync();
	}

	[Fact]
	public async Task DeniedConditionDoesNotWaitForUnresolvedCondition()
	{
		var pending = NewGate();
		var denied = NewGate();
		denied.SetResult(false);
		var provider = new Provider(Bind(pending), Bind(denied));
		await using var dispatcher = new EventDispatcher(provider, 1);
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();

		await dispatcher.DispatchAsync(Context(1), executor).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
		provider.Features = [];
		await dispatcher.DispatchAsync(Context(2), executor);

		Assert.False(pending.Task.IsCompleted);
		Assert.Equal(2, Value(Assert.Single(executor.Contexts).Argument));
	}

	[Fact]
	public async Task CompletedConditionsDoNotAccumulateInThePendingSet()
	{
		var first = NewGate();
		var second = NewGate();
		var allowed = System.Linq.Enumerable.Range(0, 64).Select(_ => new Condition(static (_, _, _) => new(true)));
		var provider = new Provider([Bind(first), Bind(second), .. allowed, new Condition(static (_, _, _) => new(false))]);
		await using var dispatcher = new EventDispatcher(provider, 1);
		var executor = new ProbeExecutor();
		var argument = Context(1);
		await dispatcher.StartAsync();

		var multiple = await MeasureAsync();
		provider.Features[1] = new Condition(static (_, _, _) => new(true));
		var single = await MeasureAsync();
		Assert.Empty(executor.Contexts);
		Assert.InRange(multiple, 0, single + 32 * 1024L);
		first.SetResult(true);
		second.SetResult(true);

		async ValueTask<long> MeasureAsync()
		{
			await dispatcher.DispatchAsync(argument, executor);
			var thread = Environment.CurrentManagedThreadId;
			var start = GC.GetAllocatedBytesForCurrentThread();

			for(int i = 0; i < 32; i++)
				await dispatcher.DispatchAsync(argument, executor);

			var size = GC.GetAllocatedBytesForCurrentThread() - start;
			Assert.Equal(thread, Environment.CurrentManagedThreadId);
			return size;
		}
	}

	[Fact]
	public async Task RepeatedDenialsShareOnePendingTransactionObserver()
	{
		await using var root = new Data.Transaction();
		var feature = Assert.Single(Data.Transaction.Features.GetFeatures());
		var denied = new Condition(static (_, _, _) => new(false));
		await using var dispatcher = new EventDispatcher(new Provider(feature, denied), 1);
		var executor = new ProbeExecutor();
		var argument = Context(1);
		await dispatcher.StartAsync();

		//同一根条件的首次观察已登记。后续否决与已决条件走相同的同步投递路径。
		const int COUNT = 512;
		await MeasureAsync(32);
		var pending = await MeasureAsync(COUNT);
		Assert.False(root.Context.IsCompletionRequested);
		await root.CommitAsync();
		await MeasureAsync(32);
		var completed = await MeasureAsync(COUNT);

		Assert.Empty(executor.Contexts);
		Assert.InRange(pending, 0, completed + COUNT * 32L);

		async ValueTask<long> MeasureAsync(int count)
		{
			var thread = Environment.CurrentManagedThreadId;
			var start = GC.GetAllocatedBytesForCurrentThread();

			for(int i = 0; i < count; i++)
				await dispatcher.DispatchAsync(argument, executor);

			var size = GC.GetAllocatedBytesForCurrentThread() - start;
			Assert.Equal(thread, Environment.CurrentManagedThreadId);
			return size;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AbandonedSharedConditionObservesLateFailureAndReleasesTask(bool cancel)
	{
		var error = new ApplicationException();
		var unobserved = false;
		TaskScheduler.UnobservedTaskException += OnUnobserved;

		try
		{
			var reference = await DispatchAsync(cancel, error);

			for(var attempt = 0; attempt < 10; attempt++)
			{
				await Task.Yield();
				Collect();

				if(!reference.IsAlive)
					break;
			}

			Assert.False(reference.IsAlive);
			Assert.False(Volatile.Read(ref unobserved));
		}
		finally { TaskScheduler.UnobservedTaskException -= OnUnobserved; }

		void OnUnobserved(object sender, UnobservedTaskExceptionEventArgs args)
		{
			if(args.Exception.InnerExceptions.Any(exception => ReferenceEquals(exception, error)))
			{
				Volatile.Write(ref unobserved, true);
				args.SetObserved();
			}
		}

		static async Task<WeakReference> DispatchAsync(bool cancel, Exception error)
		{
			var pending = new TaskCompletionSource<bool>();
			var provider = new Provider(Bind(pending), Bind(pending));

			if(!cancel)
				provider.Features = [.. provider.Features, new Condition(static (_, _, _) => new(false))];

			await using var dispatcher = new EventDispatcher(provider);
			var executor = new ProbeExecutor();
			using var cancellation = new CancellationTokenSource();
			await dispatcher.StartAsync();

			for(int i = 0; i < 16; i++)
				await dispatcher.DispatchAsync(Context(i), executor, cancellation.Token);

			if(cancel)
				cancellation.Cancel();

			await dispatcher.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Empty(executor.Contexts);
			pending.SetException(error);
			return new WeakReference(pending.Task);
		}
	}

	[Fact]
	public async Task CapturesFeaturesOnceAndRunsExecutorFilters()
	{
		var gate = NewGate();
		var feature = Bind(gate);
		var provider = new Provider(feature);
		await using var dispatcher = new EventDispatcher(new FeatureProvider(provider, provider));
		var executor = new ProbeExecutor();
		var filter = new ProbeFilter();
		executor.Filters.Add(filter);
		await dispatcher.StartAsync();

		await dispatcher.DispatchAsync(Context(1), executor);
		provider.Features = [];
		gate.SetResult(true);
		await dispatcher.StopAsync();

		Assert.Equal(1, provider.Reads);
		Assert.Same(feature, Assert.Single(Assert.Single(executor.Contexts).Features));
		Assert.Equal(["before", "after"], filter.Calls);
	}

	[Fact]
	public async Task UnreadyEnvironmentDoesNotBlockReadyEnvironment()
	{
		var first = NewGate();
		var second = NewGate();
		var provider = new Provider(Bind(first));
		await using var dispatcher = new EventDispatcher(provider);
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();

		await dispatcher.DispatchAsync(Context(1), executor);
		provider.Features = [Bind(second)];
		await dispatcher.DispatchAsync(Context(2), executor);
		second.SetResult(true);
		await executor.Received.WaitAsync(TimeSpan.FromSeconds(10));

		Assert.Equal(2, Value(Assert.Single(executor.Contexts).Argument));

		first.SetResult(true);
		await dispatcher.StopAsync();

		Assert.Equal([2, 1], executor.Contexts.Select(context => Value(context.Argument)));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CombinesAllConditions(bool allow)
	{
		var first = NewGate();
		var second = NewGate();
		await using var dispatcher = new EventDispatcher(new Provider(Bind(first), Bind(second)));
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();

		await dispatcher.DispatchAsync(Context(1), executor);
		first.SetResult(true);

		Assert.Empty(executor.Contexts);

		second.SetResult(allow);
		await dispatcher.StopAsync();

		Assert.Equal(allow ? 1 : 0, executor.Contexts.Count);
	}

	[Fact]
	public async Task RejectsFullAdmissionWithoutWaitingForEnvironment()
	{
		var gate = NewGate();
		await using var dispatcher = new EventDispatcher(new Provider(Bind(gate)), 1);
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();
		await dispatcher.DispatchAsync(Context(1), executor);

		await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.DispatchAsync(Context(2), executor).AsTask());
		await dispatcher.StopAsync();
		gate.SetResult(true);
		await dispatcher.StartAsync();
		await dispatcher.DispatchAsync(Context(3), executor);
		await dispatcher.StopAsync();

		Assert.Equal(3, Value(Assert.Single(executor.Contexts).Argument));
	}

	[Fact]
	public async Task StopDrainsReadyDeliveryBeforeCompleting()
	{
		var gate = NewGate();
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		await using var dispatcher = new EventDispatcher(new Provider(Bind(gate)));
		var executor = new ProbeExecutor(() => new(release.Task));
		await dispatcher.StartAsync();
		await dispatcher.DispatchAsync(Context(1), executor);
		gate.SetResult(true);
		await executor.Received.WaitAsync(TimeSpan.FromSeconds(10));

		var stopping = dispatcher.StopAsync();
		Assert.False(stopping.IsCompleted);

		release.SetResult();
		await stopping.WaitAsync(TimeSpan.FromSeconds(10));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task StopDuringEvaluationAbandonsPendingConditionsWithoutCapturing(bool multiple, bool cancel)
	{
		using var caller = new CancellationTokenSource();
		var first = NewGate();
		var second = NewGate();
		var provider = new Provider();
		var executor = new ProbeExecutor();
		await using var dispatcher = new EventDispatcher(provider);
		await dispatcher.StartAsync();

		Task stopping = null;
		var condition = new Condition((_, _, _) =>
		{
			// 在接收后、条件等待建立前发起停止，离开回调后才等待停止完成。
			stopping = dispatcher.StopAsync();
			if(cancel)
				caller.Cancel();
			return new(first.Task);
		});
		provider.Features = multiple ? [condition, Bind(second)] : [condition];
		var captured = false;
		var context = new SnapshotContext(() => captured = true);
		var dispatch = dispatcher.DispatchAsync(context, executor, caller.Token).AsTask();

		if(cancel)
		{
			var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dispatch);
			Assert.Equal(caller.Token, error.CancellationToken);
		}
		else
			await dispatch;

		await stopping.WaitAsync(TimeSpan.FromSeconds(5));
		Assert.False(captured);
		Assert.Empty(executor.Contexts);
		Assert.False(first.Task.IsCompleted);
		Assert.False(second.Task.IsCompleted);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task StopDuringEvaluationPreservesCompletedDecision(bool fail)
	{
		var failure = new ApplicationException();
		var executor = new ProbeExecutor();
		var provider = new Provider();
		await using var dispatcher = new EventDispatcher(provider);
		await dispatcher.StartAsync();

		Task stopping = null;
		provider.Features = [new Condition((_, _, _) =>
		{
			stopping = dispatcher.StopAsync();
			return fail ? ValueTask.FromException<bool>(failure) : new(true);
		})];

		var dispatch = dispatcher.DispatchAsync(Context(1), executor).AsTask();
		if(fail)
			Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => dispatch));
		else
			await dispatch;

		await stopping.WaitAsync(TimeSpan.FromSeconds(5));
		Assert.Equal(fail ? 0 : 1, executor.Contexts.Count);
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(false, true, false)]
	[InlineData(true, false, false)]
	[InlineData(true, true, false)]
	[InlineData(false, false, true)]
	[InlineData(false, true, true)]
	[InlineData(true, false, true)]
	[InlineData(true, true, true)]
	public async Task StopPreservesCompletedConditionFailure(bool multiple, bool cancel, bool cancelCaller)
	{
		using var caller = cancelCaller ? new CancellationTokenSource() : null;
		var pending = NewGate();
		var gate = new TaskCompletionSource<bool>();
		var provider = multiple ? new Provider(Bind(pending), Bind(gate)) : new Provider(Bind(gate));
		var executor = new ProbeExecutor();
		using var logger = new Sink();
		await using var dispatcher = new EventDispatcher(provider);
		await dispatcher.StartAsync();

		// 让条件完成后先发起停止和调用方取消，再允许调度器恢复等待。
		var stopping = gate.Task.ContinueWith(_ =>
		{
			var stop = dispatcher.StopAsync();
			caller?.Cancel();
			return stop;
		}, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).Unwrap();

		await dispatcher.DispatchAsync(Context(1), executor, caller?.Token ?? default);
		var failure = new ApplicationException();
		var cancellation = new CancellationToken(true);

		if(cancel)
			gate.SetCanceled(cancellation);
		else
			gate.SetException(failure);

		await stopping.WaitAsync(TimeSpan.FromSeconds(5));
		Assert.Empty(executor.Contexts);
		Assert.False(pending.Task.IsCompleted);
		var error = Assert.Single(logger.Errors);

		if(cancel)
			Assert.Equal(cancellation, Assert.IsAssignableFrom<OperationCanceledException>(error).CancellationToken);
		else
			Assert.Same(failure, error);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DeferredCancellationIsAttributedToItsToken(bool unrelated)
	{
		using var caller = new CancellationTokenSource();
		using var other = new CancellationTokenSource();
		using var release = new ManualResetEventSlim();
		var entered = NewGate();
		var condition = NewGate();
		var operation = NewGate();
		var executor = new ProbeExecutor(() => new(operation.Task));
		await using var dispatcher = new EventDispatcher(new Provider(Bind(condition)));
		using var logger = new Sink();
		await dispatcher.StartAsync();
		await dispatcher.DispatchAsync(Context(1), executor, caller.Token);
		condition.SetResult(true);
		await executor.Received.WaitAsync(TimeSpan.FromSeconds(5));

		// 后登记的回调先运行，暂停等待回调的通知，确保原始令牌已取消。
		using var registration = caller.Token.Register(() =>
		{
			entered.TrySetResult(true);
			if(!unrelated)
				release.Wait(TimeSpan.FromSeconds(10));
		});
		var cancel = caller.CancelAsync();

		try
		{
			await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
			if(unrelated)
			{
				await cancel;
				other.Cancel();
			}

			operation.SetCanceled(unrelated ? other.Token : caller.Token);
			await dispatcher.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

			if(unrelated)
				Assert.Equal(other.Token, Assert.IsAssignableFrom<OperationCanceledException>(Assert.Single(logger.Errors)).CancellationToken);
			else
				Assert.Empty(logger.Errors);
		}
		finally
		{
			release.Set();
			operation.TrySetCanceled();
			await cancel;
		}
	}

	[Fact]
	public async Task CancellationDuringCaptureKeepsCallerToken()
	{
		using var caller = new CancellationTokenSource();
		var pending = NewGate();
		await using var dispatcher = new EventDispatcher(new Provider(Bind(pending)) { Capturing = caller.Cancel });
		await dispatcher.StartAsync();
		var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dispatcher.DispatchAsync(Context(1), new ProbeExecutor(), caller.Token).AsTask());
		Assert.Equal(caller.Token, error.CancellationToken);
		Assert.False(pending.Task.IsCompleted);
		pending.SetResult(true);
	}

	[Fact]
	public async Task CancellationDoesNotChangeSharedEnvironment()
	{
		var gate = NewGate();
		var tokens = new List<CancellationToken>();
		var feature = new Condition((_, _, cancellation) =>
		{
			tokens.Add(cancellation);
			return new(gate.Task.WaitAsync(cancellation));
		});
		await using var dispatcher = new EventDispatcher(new Provider(feature));
		using var cancellation = new CancellationTokenSource();
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();
		await dispatcher.DispatchAsync(Context(1), executor, cancellation.Token);
		cancellation.Cancel();
		await dispatcher.DispatchAsync(Context(2), executor);

		Assert.Equal(2, tokens.Count);
		Assert.False(tokens[0].IsCancellationRequested);
		Assert.False(tokens[1].IsCancellationRequested);
		Assert.False(gate.Task.IsCompleted);
		gate.SetResult(true);
		await dispatcher.StopAsync();

		Assert.True(await gate.Task);
		Assert.Equal(2, Value(Assert.Single(executor.Contexts).Argument));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SkippingMiddleEventPreservesEachFeaturesOwnOrder(bool cancel)
	{
		await using var root = new Data.Transaction();
		var transaction = Assert.Single(Data.Transaction.Features.GetFeatures());
		var provider = new Provider(transaction);
		await using var dispatcher = new EventDispatcher(provider, capacity: 4);
		await dispatcher.StartAsync();

		using var cancellation = new CancellationTokenSource();
		var release = NewGate();
		var decision = NewGate();
		var other = new Condition((value, _, _) => !cancel && Value((EventContext)value) == 2 ? new(decision.Task) : new(true));

		var order = new ConcurrentQueue<int>();
		var first = new ProbeExecutor(async () =>
		{
			await release.Task;
			order.Enqueue(1);
		});
		var following = new ProbeExecutor(() =>
		{
			order.Enqueue(3);
			return ValueTask.CompletedTask;
		});
		var advanced = new ProbeExecutor();

		try
		{
			//事务队列登记 1、2、3，另一队列登记 2、4。事件 1 在提交后持续占用队首。
			await dispatcher.DispatchAsync(Context(1), first);

			provider.Features = [transaction, other];
			await dispatcher.DispatchAsync(Context(2), following, cancellation.Token);

			provider.Features = [transaction];
			await dispatcher.DispatchAsync(Context(3), following);

			provider.Features = [other];
			await dispatcher.DispatchAsync(Context(4), advanced);

			await root.CommitAsync();
			await first.Received.WaitAsync(TimeSpan.FromSeconds(10));

			Assert.Empty(advanced.Contexts);
			Assert.Empty(following.Contexts);

			//事件 4 能投递说明 2 已退出，此时 3 仍应等待 1。
			if(cancel)
				cancellation.Cancel();
			else
				decision.SetResult(false);

			await advanced.Received.WaitAsync(TimeSpan.FromSeconds(10));

			Assert.Empty(following.Contexts);
		}
		finally { release.TrySetResult(true); }

		await dispatcher.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));

		Assert.Equal(3, Value(Assert.Single(following.Contexts).Argument));
		Assert.Equal([1, 3], order);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task AbandonedConditionReleasesContextBeforeRootCompletes(bool cancel, bool pending)
	{
		await using var root = new Data.Transaction();
		var provider = new Provider(Assert.Single(Data.Transaction.Features.GetFeatures()));

		//第二个条件独自等待，外部不持有它的任务或完成源。
		if(pending)
			provider.Features = [.. provider.Features, new Condition(static async (_, _, _) => await NewGate().Task)];
		else if(!cancel)
			provider.Features = [.. provider.Features, new Condition(static (_, _, _) => new(false))];

		await using var dispatcher = new EventDispatcher(provider);
		await dispatcher.StartAsync();

		var marker = await DispatchAsync(dispatcher, cancel);
		await dispatcher.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));

		//停止信号可先于取消续体退出调用栈。保持根条件未决，给该续体机会释放临时引用。
		for(var attempt = 0; attempt < 10 && marker.IsAlive; attempt++)
		{
			await Task.Yield();
			Collect();
		}

		Assert.False(root.Context.IsCompletionRequested);
		Assert.False(marker.IsAlive);

		await root.RollbackAsync();

		static async Task<WeakReference> DispatchAsync(EventDispatcher dispatcher, bool cancel)
		{
			using var cancellation = new CancellationTokenSource();
			var local = new AsyncLocal<object> { Value = new object() };
			var marker = new WeakReference(local.Value);

			await dispatcher.DispatchAsync(Context(1), new ProbeExecutor(), cancellation.Token);
			local.Value = null;

			if(cancel)
				cancellation.Cancel();

			return marker;
		}
	}

	[Fact]
	public async Task SnapshotUsesCallerContextAfterSynchronousPredicate()
	{
		await using var root = new Data.Transaction();
		var transaction = Assert.Single(Data.Transaction.Features.GetFeatures());
		var local = new AsyncLocal<string> { Value = "caller" };
		var snapshots = new List<string>();
		var context = new SnapshotContext(() => snapshots.Add(local.Value));

		string observed = null;
		var condition = new Condition((_, _, _) =>
		{
			observed = local.Value;
			local.Value = "predicate";
			return new(true);
		});

		await using var dispatcher = new EventDispatcher(new Provider(transaction, condition));
		await dispatcher.StartAsync();

		await dispatcher.DispatchAsync(context, new ProbeExecutor());

		Assert.Equal("caller", observed);
		Assert.Equal("caller", local.Value);

		Assert.NotEmpty(snapshots);
		Assert.All(snapshots, value => Assert.Equal("caller", value));

		await root.RollbackAsync();
		await dispatcher.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
	}

	[Fact]
	public async Task PendingTransactionReleasesCallerAndOriginalArgumentAfterSnapshot()
	{
		await using var root = new Data.Transaction();
		await using var dispatcher = new EventDispatcher(Data.Transaction.Features);
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();

		var (marker, context, argument) = await DispatchAsync(dispatcher, executor);
		Collect();

		Assert.False(marker.IsAlive);
		Assert.False(context.IsAlive);
		Assert.False(argument.IsAlive);
		Assert.Empty(executor.Contexts);

		await root.CommitAsync();
		await dispatcher.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));

		var delivered = Assert.IsType<EventContext<IEnumerable<string>>>(Assert.Single(executor.Contexts).Argument);
		Assert.Equal(["before"], delivered.Argument);

		static async Task<(WeakReference, WeakReference, WeakReference)> DispatchAsync(EventDispatcher dispatcher, ProbeExecutor executor)
		{
			var local = new AsyncLocal<object> { Value = new object() };
			var marker = new WeakReference(local.Value);
			var values = new List<string> { "before" };
			var context = new EventContext<IEnumerable<string>>(new Registry([typeof(IEnumerable<string>)]), "Changed", values);

			await dispatcher.DispatchAsync(context, executor);
			local.Value = null;
			values.Add("after");

			return (marker, new WeakReference(context), new WeakReference(values));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task GenericConditionFailureReleasesAdmission(bool synchronous)
	{
		var argument = Context(7);
		var failure = new ApplicationException();
		var calls = 0;
		var marker = new object();
		var local = new AsyncLocal<object> { Value = marker };

		var feature = new GenericCondition((value, parameters, token) =>
		{
			Assert.Same(marker, local.Value);
			Assert.False(ExecutionContext.IsFlowSuppressed());

			Assert.Same(argument, value);
			Assert.Same(argument.Parameters, parameters);
			Assert.Equal(CancellationToken.None, token);

			if(++calls == 1)
				return synchronous ? throw failure : ValueTask.FromException<bool>(failure);

			return ValueTask.FromResult(true);
		});

		using var cancellation = new CancellationTokenSource();
		await using var dispatcher = new EventDispatcher(new Provider(feature, feature), capacity: 1);
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();

		var exception = await Assert.ThrowsAsync<ApplicationException>(() => dispatcher.DispatchAsync(argument, executor, cancellation.Token).AsTask());
		Assert.Same(failure, exception);

		await dispatcher.DispatchAsync(argument, executor, cancellation.Token);

		Assert.Equal(2, calls);
		Assert.Same(feature, Assert.Single(Assert.Single(executor.Contexts).Features));
	}

	[Fact]
	public async Task NullFeatureDoesNotOccupyCapacityOrBlockShutdown()
	{
		var valid = new Condition(static (_, _, _) => new(true));
		var provider = new Provider { Features = [valid, null] };
		var dispatcher = new EventDispatcher(provider, capacity: 1);
		var executor = new ProbeExecutor();
		var timeout = TimeSpan.FromSeconds(5);
		Exception cleanup;

		try
		{
			await dispatcher.StartAsync();

			await Assert.ThrowsAsync<ArgumentNullException>(() => dispatcher.DispatchAsync(Context(1), executor).AsTask());

			provider.Features = [valid];
			await dispatcher.DispatchAsync(Context(2), executor).AsTask().WaitAsync(timeout);
			await dispatcher.StopAsync().WaitAsync(timeout);

			Assert.Equal(2, Value(Assert.Single(executor.Contexts).Argument));
			Assert.Equal(WorkerState.Stopped, dispatcher.State);
		}
		finally
		{
			//若登记泄漏，限制清理等待并保留导致测试失败的原始异常。
			cleanup = await Record.ExceptionAsync(() => dispatcher.DisposeAsync().AsTask().WaitAsync(timeout));
		}

		Assert.Null(cleanup);
	}

	[Fact]
	public async Task UnknownRuntimeFeatureFailsBeforeAdmission()
	{
		await using var dispatcher = new EventDispatcher(new Provider(new UnknownFeature()));
		await dispatcher.StartAsync();

		await Assert.ThrowsAsync<NotSupportedException>(() => dispatcher.DispatchAsync(Context(1), new ProbeExecutor()).AsTask());
		await dispatcher.StopAsync();
	}

	[Fact]
	public async Task ImmediateFailurePropagatesAndDeferredFailureDoesNotBreakFollowingWork()
	{
		var gate = NewGate();
		var provider = new Provider();
		await using var dispatcher = new EventDispatcher(provider);
		var failed = Executor.Build<EventContext>((Action<EventContext>)(_ => throw new InvalidOperationException("Delivery failure")));
		var next = new ProbeExecutor();
		await dispatcher.StartAsync();

		await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.DispatchAsync(Context(0), failed).AsTask());
		provider.Features = [Bind(gate)];
		await dispatcher.DispatchAsync(Context(1), failed);
		await dispatcher.DispatchAsync(Context(2), next);
		gate.SetResult(true);
		await dispatcher.StopAsync();

		Assert.Equal(2, Value(Assert.Single(next.Contexts).Argument));
	}

	[Fact]
	public void ContextCopiesFeatureCollection()
	{
		var feature = new UnknownFeature();
		IFeature[] features = [feature];
		var context = new ExecutorContext<int>(Executor.Build<int>(_ => { }), 1, new Parameters(), features);
		features[0] = null;

		Assert.Same(feature, Assert.Single(context.Features));
		Assert.Throws<NotSupportedException>(() => ((IList<IFeature>)context.Features).Clear());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DeferredSnapshotPreservesDeclaredCollectionType(bool empty)
	{
		var gate = NewGate();
		await using var dispatcher = new EventDispatcher(new Provider(Bind(gate)));
		var registry = new Registry([typeof(IEnumerable<string>)]);
		var values = new List<string> { "before" };
		var context = new EventContext<IEnumerable<string>>(registry, "Changed", empty ? null : values);
		context.Parameters["source"] = "before";
		var executor = new ProbeExecutor();
		await dispatcher.StartAsync();
		await dispatcher.DispatchAsync(context, executor);
		values.Add("after");
		context.Parameters["source"] = "after";
		gate.SetResult(true);
		await dispatcher.StopAsync();

		var delivered = Assert.IsType<EventContext<IEnumerable<string>>>(Assert.Single(executor.Contexts).Argument);
		Assert.Same(registry["Changed"], delivered.Descriptor);
		Assert.Equal(typeof(IEnumerable<string>), delivered.ArgumentType);
		Assert.Equal("before", delivered.Parameters["source"]);

		if(empty)
			Assert.Null(delivered.Argument);
		else
			Assert.Equal(["before"], delivered.Argument);
	}

	private static void Collect()
	{
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
	}

	private static TaskCompletionSource<bool> NewGate() => new(TaskCreationOptions.RunContinuationsAsynchronously);
	private static IFeature Bind(TaskCompletionSource<bool> gate) => new Condition((_, _, cancellation) => new(gate.Task.WaitAsync(cancellation)));
	private static EventContext Context(int value) => new EventContext<int>(new Registry(), "Changed", value);
	private static int Value(EventContext context) => context is EventContext<int> typed ? typed.Argument : (int)((EventContext<object>)context).Argument;

	private sealed class Registry : EventRegistryBase
	{
		public Registry() : this([typeof(int)]) { }
		public Registry(Type[] types) : base("DispatchTests") => this.Event(new EventDescriptor("Changed", types));
	}

	private sealed class SnapshotContext(Action capture) : EventContext<int>(new Registry(), "Changed", 1)
	{
		public override Type ArgumentType
		{
			get
			{
				capture();
				return base.ArgumentType;
			}
		}
	}

	private sealed class UnknownFeature : IFeature;

	private sealed class EquivalentTask(bool result) : Task<bool>(() => result)
	{
		public override bool Equals(object obj) => obj is EquivalentTask;
		public override int GetHashCode() => typeof(EquivalentTask).GetHashCode();
	}

	private sealed class Condition(Func<object, Parameters, CancellationToken, ValueTask<bool>> predicate) : IFeature, IPredication
	{
		//外部实现可以有自己的同名业务方法。调度器只能调用条件接口。
		public ValueTask<bool> CaptureAsync(object argument, Parameters parameters, CancellationToken cancellation) => throw new NotSupportedException();

		public ValueTask<bool> PredicateAsync(object argument, CancellationToken cancellation = default) => this.PredicateAsync(argument, null, cancellation);
		public ValueTask<bool> PredicateAsync(object argument, Parameters parameters, CancellationToken cancellation = default) => predicate(argument, parameters, cancellation);
	}

	private sealed class GenericCondition(Func<EventContext, Parameters, CancellationToken, ValueTask<bool>> predicate) : PredicationBase<EventContext>(nameof(GenericCondition)), IFeature
	{
		public override ValueTask<bool> PredicateAsync(EventContext argument, Parameters parameters, CancellationToken cancellation = default) => predicate(argument, parameters, cancellation);
	}

	private sealed class Provider(params IFeature[] features) : IFeatureProvider
	{
		public IFeature[] Features { get; set; } = features;
		public int Reads { get; private set; }
		public Action Capturing { get; init; }
		public IEnumerable<IFeature> GetFeatures()
		{
			this.Reads++;
			this.Capturing?.Invoke();
			return this.Features;
		}
	}

	private sealed class ProbeExecutor(Func<ValueTask> execute = null) : ExecutorBase<EventContext>
	{
		public ConcurrentQueue<IExecutorContext<EventContext>> Contexts { get; } = new();
		public ConcurrentQueue<CancellationToken> Tokens { get; } = new();
		public TaskCompletionSource ReceivedSource { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public Task Received => this.ReceivedSource.Task;
		protected override IExecutorContext<EventContext> CreateContext(EventContext argument, Parameters parameters) => new ExecutorContext<EventContext>(this, argument, parameters);
		protected override ValueTask OnExecuteAsync(IExecutorContext<EventContext> context, CancellationToken cancellation = default)
		{
			this.Contexts.Enqueue(context);
			this.Tokens.Enqueue(cancellation);
			this.ReceivedSource.TrySetResult();
			return execute?.Invoke() ?? ValueTask.CompletedTask;
		}
	}

	private sealed class Sink : Diagnostics.ILogger, IDisposable
	{
		public Sink() => Diagnostics.Logging.Loggers.Add(this);
		public string Name => nameof(Sink);
		public ConcurrentQueue<Exception> Errors { get; } = new();
		public ValueTask FlushAsync(CancellationToken cancellation = default) => ValueTask.CompletedTask;
		public ValueTask LogAsync<TLog>(TLog log, CancellationToken cancellation = default) where TLog : Diagnostics.ILog
		{
			if(log.Exception != null)
				this.Errors.Enqueue(log.Exception);

			return ValueTask.CompletedTask;
		}

		public void Dispose() => Diagnostics.Logging.Loggers.Remove(this);
	}

	private sealed class ProbeFilter : IFilter<IExecutorContext>
	{
		public List<string> Calls { get; } = [];
		public ValueTask OnFiltering(IExecutorContext context, CancellationToken cancellation)
		{
			this.Calls.Add("before");
			return ValueTask.CompletedTask;
		}
		public ValueTask OnFiltered(IExecutorContext context, CancellationToken cancellation)
		{
			this.Calls.Add("after");
			return ValueTask.CompletedTask;
		}
	}

	private sealed class ProbePipeline : IFeaturePipeline<EventContext>, IDisposable
	{
		public int Calls { get; private set; }
		public bool Disposed { get; private set; }
		public IEnumerable<IFeature> Features => [];
		public Func<Func<EventContext, Parameters, CancellationToken, ValueTask>, EventContext, Parameters, CancellationToken, ValueTask> Executing { get; init; }
		public void Execute(Action<EventContext> executor, EventContext argument) => throw new NotSupportedException();
		public void Execute(Action<EventContext, Parameters> executor, EventContext argument, Parameters parameters) => throw new NotSupportedException();
		public ValueTask ExecuteAsync(Func<EventContext, CancellationToken, ValueTask> executor, EventContext argument, CancellationToken cancellation = default) =>
			this.ExecuteAsync((context, _, token) => executor(context, token), argument, new(), cancellation);
		public ValueTask ExecuteAsync(Func<EventContext, Parameters, CancellationToken, ValueTask> executor, EventContext argument, Parameters parameters, CancellationToken cancellation = default)
		{
			this.Calls++;
			parameters["pipeline"] = this;
			return this.Executing == null ? executor(argument, parameters, cancellation) : this.Executing(executor, argument, parameters, cancellation);
		}
		public void Dispose() => this.Disposed = true;
	}
}
