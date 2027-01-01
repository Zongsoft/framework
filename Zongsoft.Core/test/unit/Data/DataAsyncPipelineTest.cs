using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Tests;

[Collection(MappingCollection.Name)]
public sealed class DataAsyncPipelineTest
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecuteAsync_SynchronousCallbackSharesAmbientStateWithinOperation(bool scalar)
	{
		using var model = new ModelScope();
		await using var accessor = new TestDataAccessor();
		await using var root = new Transaction();
		var marker = new AsyncLocal<int> { Value = 1 };
		Transaction child = null;
		accessor.Executing += async (_, _, _) => await Task.Yield();
		accessor.Execute = (context, _) =>
		{
			Assert.Equal(2, marker.Value);
			Assert.Same(child, Transaction.Current);
			context.Result = 9;
			return ValueTask.CompletedTask;
		};

		try
		{
			if(scalar)
				Assert.Equal(9, Assert.IsType<int>(await accessor.ExecuteScalarAsync(model.Name, (DataExecuteOptions)null, Before, AfterAsync, CancellationToken.None)));
			else
				Assert.Equal(9, await accessor.ExecuteAsync(model.Name, (DataExecuteOptions)null, Before, AfterAsync, CancellationToken.None));

			Assert.Equal(1, marker.Value);
			Assert.Same(root, Transaction.Current);
			Assert.True(child.Context.IsCompleted);
		}
		finally
		{
			if(child != null)
				await child.DisposeAsync();
		}

		await root.CommitAsync();

		ValueTask<bool> Before(DataExecuteContextBase context, CancellationToken token)
		{
			marker.Value = 2;
			child = new Transaction();
			return ValueTask.FromResult(false);
		}

		async ValueTask AfterAsync(DataExecuteContextBase context, CancellationToken token)
		{
			Assert.Equal(2, marker.Value);
			Assert.Same(child, Transaction.Current);
			await child.CommitAsync(token);
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ExecuteAsync_InterruptedPreparationAwaitsCleanupOnce(bool failBefore, bool failCleanup)
	{
		using var model = new ModelScope();
		await using var accessor = new TestDataAccessor();
		var marker = new AsyncLocal<int> { Value = 1 };
		var before = new InvalidOperationException();
		var cleanup = new InvalidOperationException();
		var stages = new Stages("cleanup");
		var calls = 0;
		var operation = accessor.ExecuteAsync(model.Name, (DataExecuteOptions)null, (context, _) =>
		{
			marker.Value = 2;
			context.Result = 9;
			accessor.Execution.Resource = new OperationResource(async () =>
			{
				calls++;
				await stages.EnterAsync("cleanup", CancellationToken.None);
				Assert.Equal(2, marker.Value);
				Assert.Equal(0, accessor.Execution.DisposalCount);

				if(failCleanup)
					throw cleanup;
			});
			return failBefore ? throw before : ValueTask.FromResult(true);
		}, CancellationToken.None).AsTask();

		try
		{
			Assert.Equal(1, marker.Value);
			await stages.AdvanceAsync(operation, CancellationToken.None);

			if(failBefore && failCleanup)
			{
				var failure = await Assert.ThrowsAsync<AggregateException>(() => operation);
				Assert.Equal([before, cleanup], failure.InnerExceptions);
			}
			else if(failBefore || failCleanup)
				Assert.Same(failBefore ? before : cleanup, await Assert.ThrowsAsync<InvalidOperationException>(() => operation));
			else
				Assert.Equal(9, await operation);

			Assert.Equal(1, marker.Value);
			Assert.Equal(1, calls);
			Assert.Equal(1, accessor.Execution.DisposalCount);
		}
		finally
		{
			stages.ReleaseAll();
		}
	}

	[Fact]
	public async Task SelectAsync_KeepsSynchronousCallbackStateInPreparation()
	{
		using var model = new ModelScope();
		await using var accessor = new TestDataAccessor();
		var marker = new AsyncLocal<int> { Value = 1 };
		accessor.Selecting += (_, _, _) =>
		{
			Assert.Equal(2, marker.Value);
			return ValueTask.CompletedTask;
		};
		accessor.Select = (context, _) =>
		{
			Assert.Equal(1, marker.Value);
			context.Result = new[] { 9 };
			return ValueTask.CompletedTask;
		};

		var sequence = accessor.SelectAsync<int>(model.Name, null, (ISchema)null, null, null, null, (_, _) =>
		{
			marker.Value = 2;
			return ValueTask.FromResult(false);
		}, null, CancellationToken.None);

		Assert.Equal(1, marker.Value);
		await using var iterator = sequence.GetAsyncEnumerator();
		Assert.True(await iterator.MoveNextAsync());
		Assert.Equal(9, iterator.Current);
		Assert.Equal(1, marker.Value);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecuteAsync_AwaitsEachStageInOrder(bool scalar)
	{
		using var model = new ModelScope();
		using var cancellation = new CancellationTokenSource();
		await using var accessor = new TestDataAccessor();
		var stages = new Stages("before", "event-before-1", "event-before-2", "filter-before", "provider", "filter-after", "event-after-1", "event-after-2", "after");
		accessor.Executing += (_, args, token) => StepAsync("event-before-1", args.Context, token);
		accessor.Executing += (_, args, token) => StepAsync("event-before-2", args.Context, token);
		accessor.Executed += (_, args, token) => StepAsync("event-after-1", args.Context, token);
		accessor.Executed += (_, args, token) => StepAsync("event-after-2", args.Context, token);
		accessor.Filters.Add(new AccessFilter<DataExecuteContextBase>
		{
			Before = (context, token) => StepAsync("filter-before", context, token),
			After = (context, token) => StepAsync("filter-after", context, token),
		});
		accessor.Execute = async (context, token) =>
		{
			await StepAsync("provider", context, token);
			context.Result = 9;
		};
		var operation = ExecuteAsync();

		try
		{
			await stages.AdvanceAsync(operation, cancellation.Token);
			Assert.Equal(9, Assert.IsType<int>(await operation.WaitAsync(Stages.Timeout)));
			Assert.Equal(1, accessor.Execution.DisposalCount);
		}
		finally
		{
			stages.ReleaseAll();
			await operation.WaitAsync(Stages.Timeout);
		}

		ValueTask StepAsync(string name, DataExecuteContextBase context, CancellationToken token)
		{
			Assert.Same(accessor.Execution, context);
			return stages.EnterAsync(name, token);
		}

		async ValueTask<bool> BeforeAsync(DataExecuteContextBase context, CancellationToken token)
		{
			await StepAsync("before", context, token);
			return false;
		}

		async Task<object> ExecuteAsync()
		{
			if(scalar)
				return await accessor.ExecuteScalarAsync(model.Name, (DataExecuteOptions)null, BeforeAsync, (context, token) => StepAsync("after", context, token), cancellation.Token);
			return await accessor.ExecuteAsync(model.Name, (DataExecuteOptions)null, BeforeAsync, (context, token) => StepAsync("after", context, token), cancellation.Token);
		}
	}

	[Theory]
	[InlineData(false, 0)]
	[InlineData(true, 0)]
	[InlineData(false, 1)]
	[InlineData(true, 1)]
	[InlineData(false, 2)]
	[InlineData(true, 2)]
	[InlineData(false, 3)]
	[InlineData(true, 3)]
	public async Task ExecuteAsync_FailureOrShortCircuit_DisposesContext(bool scalar, int stop)
	{
		using var model = new ModelScope();
		await using var accessor = new TestDataAccessor();
		var calls = new List<string>();
		var failure = new InvalidOperationException("Expected execution pipeline failure.");
		accessor.Executing += (_, args, _) =>
		{
			calls.Add("event-before");
			args.Context.Result = 9;
			args.Cancel = stop == 1;
			return ValueTask.CompletedTask;
		};
		accessor.Executed += (_, _, _) => { calls.Add("event-after"); return ValueTask.CompletedTask; };
		accessor.Filters.Add(new AccessFilter<DataExecuteContextBase>
		{
			Before = (_, _) => { calls.Add("filter-before"); return ValueTask.CompletedTask; },
			After = (_, _) => { calls.Add("filter-after"); return ValueTask.FromException(failure); },
		});
		accessor.Execute = (context, _) =>
		{
			calls.Add("provider");
			context.Result = 9;
			return stop == 2 ? ValueTask.FromException(failure) : ValueTask.CompletedTask;
		};

		if(stop < 2)
			Assert.Equal(9, Assert.IsType<int>(await ExecuteAsync()));
		else
			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(ExecuteAsync));

		Assert.Equal(stop switch
		{
			0 => ["before"],
			1 => ["before", "event-before"],
			2 => ["before", "event-before", "filter-before", "provider"],
			_ => new[] { "before", "event-before", "filter-before", "provider", "filter-after" },
		}, calls);
		Assert.Equal(1, accessor.Execution.DisposalCount);

		ValueTask<bool> BeforeAsync(DataExecuteContextBase context, CancellationToken token)
		{
			calls.Add("before");
			context.Result = 9;
			return ValueTask.FromResult(stop == 0);
		}

		ValueTask AfterAsync(DataExecuteContextBase context, CancellationToken token)
		{
			calls.Add("after");
			return ValueTask.CompletedTask;
		}

		async Task<object> ExecuteAsync()
		{
			if(scalar)
				return await accessor.ExecuteScalarAsync(model.Name, (DataExecuteOptions)null, BeforeAsync, AfterAsync, CancellationToken.None);
			return await accessor.ExecuteAsync(model.Name, (DataExecuteOptions)null, BeforeAsync, AfterAsync, CancellationToken.None);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecuteAsync_ResultRowsUseEnumeratorContext(bool suspend)
	{
		using var model = new ModelScope();
		await using var accessor = new TestDataAccessor();
		await using var root = new Transaction();
		var marker = new AsyncLocal<int> { Value = 1 };
		Transaction child = null;
		accessor.Executing += async (_, _, _) =>
		{
			if(suspend)
				await Task.Yield();

			Assert.Equal(2, marker.Value);
			Assert.Same(child, Transaction.Current);
		};
		accessor.Execute = (context, _) =>
		{
			Assert.Equal(2, marker.Value);
			Assert.Same(child, Transaction.Current);
			context.Result = ReadAsync();
			return ValueTask.CompletedTask;
		};

		var sequence = accessor.ExecuteAsync<int>(model.Name, (DataExecuteOptions)null, Before, AfterAsync, CancellationToken.None);
		await using var iterator = sequence.GetAsyncEnumerator();
		Assert.Null(accessor.Execution);
		Assert.Null(child);

		try
		{
			Assert.True(await iterator.MoveNextAsync());
			Assert.Equal(1, iterator.Current);
			Assert.True(await iterator.MoveNextAsync());
			Assert.Equal(1, iterator.Current);
			marker.Value = 3;
			Assert.True(await iterator.MoveNextAsync());
			Assert.Equal(3, iterator.Current);
			Assert.False(await iterator.MoveNextAsync());
			Assert.Same(root, Transaction.Current);
		}
		finally
		{
			if(child != null)
				await child.DisposeAsync();
		}

		await root.CommitAsync();

		ValueTask<bool> Before(DataExecuteContextBase context, CancellationToken token)
		{
			marker.Value = 2;
			child = new Transaction();
			return ValueTask.FromResult(false);
		}

		async ValueTask AfterAsync(DataExecuteContextBase context, CancellationToken token)
		{
			Assert.Equal(2, marker.Value);
			Assert.Same(child, Transaction.Current);
			await child.CommitAsync(token);
			await child.DisposeAsync();
			Assert.Same(root, Transaction.Current);
		}

		async IAsyncEnumerable<int> ReadAsync()
		{
			for(var i = 0; i < 3; i++)
			{
				await Task.Yield();
				Assert.True(child.Context.IsCompleted);
				Assert.Same(root, Transaction.Current);
				yield return marker.Value;
			}
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task ExecuteAsync_ResultCancellationDisposesEnumerator(bool cancelMethod, bool failDispose)
	{
		using var model = new ModelScope();
		using var method = new CancellationTokenSource();
		using var enumeration = new CancellationTokenSource();
		await using var accessor = new TestDataAccessor();
		var cleanup = new InvalidOperationException();
		var source = new Sequence<int>([17, 23])
		{
			WaitForCancellation = failDispose,
			DisposeGate = failDispose ? Task.FromException(cleanup) : Task.CompletedTask,
		};
		var effective = CancellationToken.None;
		accessor.Execute = (context, token) =>
		{
			effective = token;
			context.Result = source.Async;
			return ValueTask.CompletedTask;
		};

		var sequence = accessor.ExecuteAsync<int>(model.Name, method.Token);
		await using var iterator = sequence.GetAsyncEnumerator(enumeration.Token);
		Assert.True(await iterator.MoveNextAsync());
		Assert.Equal(17, iterator.Current);
		var cancellation = cancelMethod ? method : enumeration;

		if(failDispose)
		{
			var moving = iterator.MoveNextAsync().AsTask();
			Assert.False(moving.IsCompleted);
			cancellation.Cancel();
			var failure = await Assert.ThrowsAsync<AggregateException>(() => moving.WaitAsync(Stages.Timeout));
			Assert.Collection(failure.InnerExceptions,
				first => Assert.Equal(effective, Assert.IsAssignableFrom<OperationCanceledException>(first).CancellationToken),
				second => Assert.Same(cleanup, second));
		}
		else
		{
			cancellation.Cancel();
			var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => iterator.MoveNextAsync().AsTask());
			Assert.Equal(effective, exception.CancellationToken);
		}

		Assert.Equal(1, source.Disposals);
		Assert.Equal(1, accessor.Execution.DisposalCount);
	}

	[Theory]
	[InlineData(false, true, false)]
	[InlineData(false, false, true)]
	[InlineData(true, true, true)]
	[InlineData(true, false, false)]
	public async Task ExecuteAsync_ResultEnumeration_DisposesSourceAndContext(bool asynchronous, bool shortCircuit, bool fails)
	{
		using var model = new ModelScope();
		await using var accessor = new TestDataAccessor();
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var failure = new InvalidOperationException("Expected iterator failure.");
		var marker = new AsyncLocal<int> { Value = 1 };
		var cleanups = 0;
		var source = new Sequence<int>([17, 23])
		{
			Failure = fails ? failure : null,
			DisposeGate = release.Task,
			Opening = () =>
			{
				Assert.Equal(1, marker.Value);
				Assert.Equal(shortCircuit ? 1 : 0, cleanups);
				Assert.Equal(1, accessor.Execution.DisposalCount);
			},
		};
		var result = asynchronous ? (object)source.Async : source.Sync;
		var providers = 0;
		accessor.Execute = (context, _) =>
		{
			Assert.Equal(2, marker.Value);
			providers++;
			context.Result = result;
			return ValueTask.CompletedTask;
		};
		var sequence = accessor.ExecuteAsync<int>(model.Name, (DataExecuteOptions)null, (context, _) =>
		{
			marker.Value = 2;
			context.Result = result;
			accessor.Execution.Resource = new OperationResource(() =>
			{
				Assert.Equal(2, marker.Value);
				Assert.Equal(0, accessor.Execution.DisposalCount);
				cleanups++;
				return ValueTask.CompletedTask;
			});
			return ValueTask.FromResult(shortCircuit);
		}, (_, _) =>
		{
			Assert.False(shortCircuit);
			Assert.Equal(2, marker.Value);
			return ValueTask.CompletedTask;
		}, CancellationToken.None);
		var iterator = sequence.GetAsyncEnumerator();

		try
		{
			Assert.True(await iterator.MoveNextAsync());
			Assert.Equal(17, iterator.Current);
			Assert.Equal(1, marker.Value);
			Assert.Equal(shortCircuit ? 0 : 1, providers);
			Assert.Equal(1, accessor.Execution.DisposalCount);

			if(fails)
			{
				var moving = iterator.MoveNextAsync().AsTask();
				if(asynchronous)
				{
					await source.Disposing.Task.WaitAsync(Stages.Timeout);
					Assert.False(moving.IsCompleted);
				}

				release.SetResult();
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(async () => await moving.WaitAsync(Stages.Timeout)));
			}
			else
			{
				var disposal = iterator.DisposeAsync().AsTask();
				if(asynchronous)
				{
					await source.Disposing.Task.WaitAsync(Stages.Timeout);
					Assert.False(disposal.IsCompleted);
				}

				release.SetResult();
				await disposal.WaitAsync(Stages.Timeout);
			}

			Assert.Equal(1, source.Enumerations);
			Assert.Equal(fails ? 2 : 1, source.Moves);
			Assert.Equal(1, source.Disposals);
		}
		finally
		{
			release.TrySetResult();
			await iterator.DisposeAsync().AsTask().WaitAsync(Stages.Timeout);
		}
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	[InlineData(false, true)]
	public async Task ExecuteAsync_ResultReadAndDisposeFailuresPreserveBothExceptions(bool shortCircuit, bool failCurrent)
	{
		using var model = new ModelScope();
		await using var accessor = new TestDataAccessor();
		var read = new AggregateException(new InvalidOperationException());
		var cleanup = new AggregateException(new InvalidOperationException());
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var source = new Sequence<int>([17, 23])
		{
			Failure = failCurrent ? null : read,
			CurrentFailure = failCurrent ? read : null,
			DisposeGate = release.Task,
		};

		accessor.Execute = (_, _) => ValueTask.CompletedTask;
		var sequence = accessor.ExecuteAsync<int>(model.Name, (DataExecuteOptions)null, (context, _) =>
		{
			if(shortCircuit)
				context.Result = source.Async;

			return ValueTask.FromResult(shortCircuit);
		}, (context, _) =>
		{
			Assert.False(shortCircuit);
			context.Result = source.Async;
			return ValueTask.CompletedTask;
		}, CancellationToken.None);
		var iterator = sequence.GetAsyncEnumerator();
		Assert.Equal(0, source.Enumerations);

		try
		{
			Assert.True(await iterator.MoveNextAsync());
			Assert.Equal(17, iterator.Current);
			var moving = iterator.MoveNextAsync().AsTask();
			await source.Disposing.Task.WaitAsync(Stages.Timeout);
			Assert.False(moving.IsCompleted);
			release.SetException(cleanup);

			var failure = await Assert.ThrowsAsync<AggregateException>(() => moving.WaitAsync(Stages.Timeout));
			Assert.Collection(failure.InnerExceptions, first => Assert.Same(read, first), second => Assert.Same(cleanup, second));
		}
		finally
		{
			release.TrySetResult();
			await iterator.DisposeAsync();
		}

		Assert.Equal(1, source.Enumerations);
		Assert.Equal(2, source.Moves);
		Assert.Equal(1, source.Disposals);
		Assert.Equal(1, accessor.Execution.DisposalCount);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ExecuteAsync_ResultDisposeFailurePropagatesOnce(bool exitEarly)
	{
		using var model = new ModelScope();
		await using var accessor = new TestDataAccessor();
		var cleanup = new InvalidOperationException();
		var source = new Sequence<int>([17]) { DisposeGate = Task.FromException(cleanup) };
		accessor.Execute = (context, _) =>
		{
			context.Result = source.Async;
			return ValueTask.CompletedTask;
		};

		var iterator = accessor.ExecuteAsync<int>(model.Name).GetAsyncEnumerator();
		Assert.True(await iterator.MoveNextAsync());
		var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => exitEarly ?
			iterator.DisposeAsync().AsTask() :
			iterator.MoveNextAsync().AsTask());
		Assert.Same(cleanup, failure);
		await iterator.DisposeAsync();
		Assert.Equal(1, source.Disposals);
	}

	internal sealed class ModelScope : IDisposable
	{
		public string Name { get; } = $"Pipeline_{Guid.NewGuid():N}";
		public ModelScope()
		{
			Mapping.Default.Entities.Add(new DataEntity(null, this.Name));
			Mapping.Default.Commands.Add(new DataCommand(null, this.Name));
		}
		public void Dispose()
		{
			Mapping.Default.Entities.Remove(this.Name);
			Mapping.Default.Commands.Remove(this.Name);
		}
	}

	internal sealed class Stages(params string[] names)
	{
		internal static TimeSpan Timeout => TimeSpan.FromSeconds(5);
		private readonly TaskCompletionSource[] _entered = names.Select(_ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
		private readonly TaskCompletionSource[] _released = names.Select(_ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
		private readonly ConcurrentQueue<(string Name, CancellationToken Token)> _calls = new();

		public async ValueTask EnterAsync(string name, CancellationToken cancellation)
		{
			var index = Array.IndexOf(names, name);
			Assert.InRange(index, 0, names.Length - 1);
			_calls.Enqueue((name, cancellation));
			_entered[index].TrySetResult();
			await _released[index].Task.WaitAsync(cancellation);
		}
		public async Task AdvanceAsync(Task operation, CancellationToken cancellation)
		{
			for(var i = 0; i < names.Length; i++)
			{
				await _entered[i].Task.WaitAsync(Timeout);
				Assert.False(operation.IsCompleted);
				Assert.Equal(names.Take(i + 1), _calls.Select(call => call.Name));
				Assert.All(_calls, call => Assert.Equal(cancellation, call.Token));
				_released[i].TrySetResult();
			}
		}
		public void ReleaseAll()
		{
			foreach(var release in _released)
				release.TrySetResult();
		}
	}

	internal sealed class AccessFilter<TContext> : IDataAccessFilter<TContext> where TContext : IDataAccessContextBase
	{
		public Func<TContext, CancellationToken, ValueTask> Before { get; init; } = (_, _) => ValueTask.CompletedTask;
		public Func<TContext, CancellationToken, ValueTask> After { get; init; } = (_, _) => ValueTask.CompletedTask;
		public ValueTask OnFilteringAsync(TContext context, CancellationToken cancellation = default) => this.Before(context, cancellation);
		public ValueTask OnFilteredAsync(TContext context, CancellationToken cancellation = default) => this.After(context, cancellation);
	}

	private sealed class ImportContext(IDataAccessor access, string name, object data, IEnumerable<string> members, IDataImportOptions options) : DataImportContextBase(access, name, data, members, options)
	{
		public override T GetFeature<T>() => default;
	}
	internal sealed class TestDataAccessor() : DataAccessorBase("Pipeline")
	{
		public ExecuteContext Execution { get; private set; }
		public Func<DataImportContextBase, CancellationToken, ValueTask> Import { get; set; } = (_, _) => throw new NotSupportedException();
		public SelectContext Selection { get; private set; }
		public Func<DataExecuteContextBase, CancellationToken, ValueTask> Execute { get; set; } = (_, _) => throw new NotSupportedException();
		public Func<DataSelectContextBase, CancellationToken, ValueTask> Select { get; set; } = (_, _) => throw new NotSupportedException();
		protected override ValueTask OnExecuteAsync(DataExecuteContextBase context, CancellationToken cancellation) => this.Execute(context, cancellation);
		protected override ValueTask OnSelectAsync(DataSelectContextBase context, CancellationToken cancellation) => this.Select(context, cancellation);
		public override IDataExplorer Explorer => throw new NotSupportedException();
		protected override ISchemaParser CreateSchema() => new EmptySchemaParser();
		protected override IDataSequencer CreateSequencer() => throw new NotSupportedException();
		protected override DataExecuteContextBase CreateExecuteContext(string name, bool isScalar, Type resultType, IEnumerable<Parameter> parameters, IDataExecuteOptions options) => this.Execution = new ExecuteContext(this, name, isScalar, resultType, parameters, options);
		protected override DataSelectContextBase CreateSelectContext(string name, Type modelType, ICondition criteria, Grouping grouping, ISchema schema, Paging paging, Sorting[] sortings, IDataSelectOptions options) => this.Selection = new SelectContext(this, name, modelType, grouping, criteria, schema, paging, sortings, options);
		protected override DataExistContextBase CreateExistContext(string name, ICondition criteria, IDataExistsOptions options) => throw new NotSupportedException();
		protected override DataAggregateContextBase CreateAggregateContext(string name, DataAggregate aggregate, ICondition criteria, IDataAggregateOptions options) => throw new NotSupportedException();
		protected override DataImportContextBase CreateImportContext(string name, object data, IEnumerable<string> members, IDataImportOptions options) => new ImportContext(this, name, data, members, options);
		protected override DataDeleteContextBase CreateDeleteContext(string name, ICondition criteria, ISchema schema, IDataDeleteOptions options) => throw new NotSupportedException();
		protected override DataInsertContextBase CreateInsertContext(string name, bool isMultiple, object data, ISchema schema, IDataInsertOptions options) => throw new NotSupportedException();
		protected override DataUpsertContextBase CreateUpsertContext(string name, bool isMultiple, object data, ISchema schema, IDataUpsertOptions options) => throw new NotSupportedException();
		protected override DataUpdateContextBase CreateUpdateContext(string name, object data, ICondition criteria, ISchema schema, IDataUpdateOptions options) => throw new NotSupportedException();
		protected override ValueTask OnExistsAsync(DataExistContextBase context, CancellationToken cancellation) => throw new NotSupportedException();
		protected override ValueTask OnAggregateAsync(DataAggregateContextBase context, CancellationToken cancellation) => throw new NotSupportedException();
		protected override ValueTask OnImportAsync(DataImportContextBase context, CancellationToken cancellation) => this.Import(context, cancellation);
		protected override ValueTask OnDeleteAsync(DataDeleteContextBase context, CancellationToken cancellation) => throw new NotSupportedException();
		protected override ValueTask OnInsertAsync(DataInsertContextBase context, CancellationToken cancellation) => throw new NotSupportedException();
		protected override ValueTask OnUpsertAsync(DataUpsertContextBase context, CancellationToken cancellation) => throw new NotSupportedException();
		protected override ValueTask OnUpdateAsync(DataUpdateContextBase context, CancellationToken cancellation) => throw new NotSupportedException();
	}

	internal sealed class ExecuteContext(IDataAccessor accessor, string name, bool scalar, Type resultType, IEnumerable<Parameter> parameters, IDataExecuteOptions options) : DataExecuteContextBase(accessor, name, scalar, resultType, parameters, options)
	{
		public int DisposalCount { get; private set; }
		public IAsyncDisposable Resource { get; set; }
		public override TFeature GetFeature<TFeature>() => this.Resource is TFeature feature ? feature : default;
		protected override void Dispose(bool disposing) { this.DisposalCount++; base.Dispose(disposing); }
	}

	private sealed class OperationResource(Func<ValueTask> release) : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => release();
	}

	internal sealed class SelectContext(IDataAccessor accessor, string name, Type modelType, Grouping grouping, ICondition criteria, ISchema schema, Paging paging, Sorting[] sortings, IDataSelectOptions options) : DataSelectContextBase(accessor, name, modelType, grouping, criteria, schema, paging, sortings, options)
	{
		public int DisposalCount { get; private set; }
		public override TFeature GetFeature<TFeature>() => default;
		protected override void Dispose(bool disposing) { this.DisposalCount++; base.Dispose(disposing); }
	}

	private sealed class EmptySchemaParser : ISchemaParser
	{
		public ISchema Parse(string name, string expression, Type modelType = null) => null;
	}

	internal sealed class Sequence<T>(T[] items)
	{
		public Action Opening { get; init; }
		public int Enumerations { get; private set; }
		public int Moves { get; private set; }
		public int Disposals { get; private set; }
		public Exception Failure { get; init; }
		public Exception CurrentFailure { get; init; }
		public bool WaitForCancellation { get; init; }
		public Task DisposeGate { get; init; } = Task.CompletedTask;
		public TaskCompletionSource Disposing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public IEnumerable<T> Sync => new SyncEnumerable(this);
		public IAsyncEnumerable<T> Async => new AsyncEnumerable(this);

		private void Open()
		{
			this.Opening?.Invoke();
			this.Enumerations++;
		}
		private bool Move(ref int index)
		{
			this.Moves++;
			if(index == 0 && this.Failure != null)
				throw this.Failure;
			return ++index < items.Length;
		}
		private sealed class SyncEnumerable(Sequence<T> owner) : IEnumerable<T>
		{
			IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
			public IEnumerator<T> GetEnumerator() { owner.Open(); return new SyncEnumerator(owner); }
		}
		private sealed class SyncEnumerator(Sequence<T> owner) : IEnumerator<T>
		{
			private int _index = -1;
			public T Current => owner.GetItem(_index);
			object IEnumerator.Current => this.Current;
			public bool MoveNext() => owner.Move(ref _index);
			public void Reset() => throw new NotSupportedException();
			public void Dispose() => owner.Disposals++;
		}
		private sealed class AsyncEnumerable(Sequence<T> owner) : IAsyncEnumerable<T>
		{
			public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellation = default) { owner.Open(); return new AsyncEnumerator(owner, cancellation); }
		}
		private sealed class AsyncEnumerator(Sequence<T> owner, CancellationToken cancellation) : IAsyncEnumerator<T>
		{
			private int _index = -1;
			public T Current => owner.GetItem(_index);
			public async ValueTask<bool> MoveNextAsync()
			{
				cancellation.ThrowIfCancellationRequested();

				if(_index == 0 && owner.WaitForCancellation)
					await Task.Delay(Timeout.Infinite, cancellation);

				return owner.Move(ref _index);
			}
			public async ValueTask DisposeAsync()
			{
				owner.Disposals++;
				owner.Disposing.TrySetResult();
				await owner.DisposeGate;
			}
		}
		private T GetItem(int index) => index == 1 && this.CurrentFailure != null ? throw this.CurrentFailure : items[index];
	}
}
