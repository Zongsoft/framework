using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

public class ReturningFeatureTest
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task DefaultExecutionAwaitsWriteAndPreservesResult(bool continued)
	{
		await using var fixture = new Fixture();
		var statement = new UpdateStatement(fixture.Context.Entity);
		var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var count = 0;
		using var cancellation = new CancellationTokenSource();
		var operation = ReturningFeature.Instance.ExecuteAsync(fixture.Context, statement,
			token =>
			{
				Assert.Equal(cancellation.Token, token);
				Interlocked.Increment(ref count);
				return new ValueTask<bool>(release.Task);
			}, (_, _) => throw new InvalidOperationException(), cancellation.Token);

		Assert.False(operation.IsCompleted);
		Assert.Equal(1, count);

		release.SetResult(continued);

		Assert.Equal(continued, await operation);
		Assert.Equal(1, count);
		Assert.Empty(fixture.Driver.Commands);
	}

	[Fact]
	public async Task CancellationAndFailureDoNotRetryWrite()
	{
		await using var fixture = new Fixture();
		var statement = new UpdateStatement(fixture.Context.Entity);
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReturningFeature.Instance.ExecuteAsync(fixture.Context, statement,
			_ => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(), cancellation.Token).AsTask());

		var failure = new InvalidOperationException();
		var count = 0;
		var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => ReturningFeature.Instance.ExecuteAsync(fixture.Context, statement,
			_ => { count++; return ValueTask.FromException<bool>(failure); },
			(_, _) => throw new InvalidOperationException()).AsTask());

		Assert.Same(failure, exception);
		Assert.Equal(1, count);
	}

	[Theory]
	[InlineData(DataAccessMethod.Insert)]
	[InlineData(DataAccessMethod.Update)]
	[InlineData(DataAccessMethod.Upsert)]
	[InlineData(DataAccessMethod.Delete)]
	public async Task SourceFeatureInterceptsActualStatementWithoutFallback(DataAccessMethod method)
	{
		await using var fixture = new Fixture();
		var feature = new InterceptingFeature();
		fixture.Driver.Features.Set<IReturningFeature>(ReturningFeature.Instance);
		fixture.Source.Features.Set<IReturningFeature>(feature);
		IMutateStatement statement = method switch
		{
			DataAccessMethod.Insert => new InsertStatement(fixture.Context.Entity, null),
			DataAccessMethod.Upsert => new UpsertStatement(fixture.Context.Entity, null),
			DataAccessMethod.Delete => new DeleteStatement(fixture.Context.Entity),
			_ => new UpdateStatement(fixture.Context.Entity),
		};
		statement.Returning = new();
		var result = statement switch
		{
			InsertStatement insertion => await new DataInsertExecutor().ExecuteAsync(fixture.Context, insertion, default),
			UpsertStatement upsertion => await new DataUpsertExecutor().ExecuteAsync(fixture.Context, upsertion, default),
			DeleteStatement deletion => await new DataDeleteExecutor().ExecuteAsync(fixture.Context, deletion, default),
			_ => await new DataUpdateExecutor().ExecuteAsync(fixture.Context, (UpdateStatement)statement, default),
		};

		Assert.False(result);
		Assert.Same(statement, feature.Statement);
		Assert.Equal(1, feature.Count);
		Assert.Equal(DataAccessMethod.Update, fixture.Context.Method);
		Assert.Empty(fixture.Driver.Commands);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReturningDispatchProtectsTheWriteAndInterfaceReimplementation(bool reimplement)
	{
		await using var root = new Transaction();
		await using var fixture = new Fixture();
		var statement = new UpdateStatement(fixture.Context.Entity) { Returning = new() };
		var checks = 0;
		fixture.Source.Features.Set<IReturningFeature>(reimplement ? new ExplicitFeature(CheckAsync) : ReturningFeature.Instance);
		var executor = new PreparingExecutor(CheckAsync);

		await executor.ExecuteAsync(fixture.Context, statement, default);

		Assert.Equal(reimplement ? 2 : 1, checks);
		Assert.False(root.Context.IsCompletionRequested);
		Assert.False(fixture.Context.Session.IsCompletionRequested);
		await root.RollbackAsync();

		async ValueTask CheckAsync()
		{
			await Task.Yield();
			await Assert.ThrowsAsync<InvalidOperationException>(() => root.RollbackAsync());
			await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Context.Session.DisposeAsync().AsTask());
			checks++;
		}
	}

	[Fact]
	public async Task OrdinaryMutationBypassesReturningFeature()
	{
		await using var fixture = new Fixture();
		var feature = new InterceptingFeature();
		fixture.Source.Features.Set<IReturningFeature>(feature);
		await new DataUpdateExecutor().ExecuteAsync(fixture.Context, new UpdateStatement(fixture.Context.Entity), default);

		Assert.Equal(0, feature.Count);
		Assert.Single(fixture.Driver.Commands);
		Assert.Equal(1, fixture.Context.Count);
	}

	[Fact]
	public async Task SimulatedReaderUsesExistingPopulationAndPublication()
	{
		await using var fixture = new Fixture();
		var reader = new DataConnectorTest.DbReaderMocker(fixture.Driver);
		fixture.Source.Features.Set<IReturningFeature>(new ReaderFeature(reader));
		var statement = new UpdateStatement(fixture.Context.Entity) { Returning = new() };
		var continued = await new DataUpdateExecutor().ExecuteAsync(fixture.Context, statement, default);

		Assert.True(continued);
		Assert.Empty(fixture.Options.Returning.Rows);
		Assert.Equal(0, fixture.Context.Count);
		Assert.Equal(1, reader.DisposeCount);
		Assert.Empty(fixture.Driver.Commands);

		DataReturning.Complete(fixture.Context);

		var row = Assert.Single(fixture.Options.Returning.Rows);
		Assert.True(row.TryGetValue(nameof(Row.Value), ReturningKind.Newer, out var value));
		Assert.Equal(1, value);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task LeasedFeatureRejectsReverseWaitsAndReleasesProtection(bool populate, bool rollback)
	{
		await using var root = new Transaction();
		await using var fixture = new Fixture();
		var session = fixture.Context.Session;
		var feature = new LeasedFeature(populate);
		fixture.Source.Features.Set<IReturningFeature>(feature);
		var statement = new UpdateStatement(fixture.Context.Entity) { Returning = new() };
		var calls = 0;
		var executor = new CheckingExecutor(async _ =>
		{
			await Task.Yield();
			Assert.Same(root, Transaction.Current);
			Task request = rollback ? root.RollbackAsync() : session.DisposeAsync().AsTask();
			await Assert.ThrowsAsync<InvalidOperationException>(() => request.WaitAsync(TimeSpan.FromSeconds(3)));
			Assert.False(root.Context.IsCompletionRequested);
			Assert.False(session.IsCompletionRequested);
			calls++;
		});

		Assert.True(await executor.ExecuteAsync(fixture.Context, statement, default));
		Assert.Equal(1, calls);
		if(populate)
			Assert.Equal(1, feature.Reader.DisposeCount);

		await root.RollbackAsync().WaitAsync(TimeSpan.FromSeconds(3));
		Assert.Equal(1, Assert.Single(fixture.Driver.Connections).Transaction.RollbackCount);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task SuppressedTransaction_SharedReturningReaderRejectsReverseWaits(bool direct, bool rollback)
	{
		await using var root = new Transaction();
		await using var fixture = new Fixture(suppressed: true);
		var context = fixture.Context;
		var statement = new UpdateStatement(context.Entity) { Returning = new() };
		var feature = new SessionFeature();
		fixture.Source.Features.Set<IReturningFeature>(feature);

		if(direct)
			Assert.True(await feature.ExecuteAsync(context, statement, _ => throw new InvalidOperationException(), async (reader, _) =>
			{
				await CheckAsync(reader);
				return true;
			}));
		else
			Assert.True(await new CheckingExecutor(CheckAsync).ExecuteAsync(context, statement, default));

		Assert.Equal(1, Assert.Single(fixture.Driver.Commands).Reader.DisposeCount);
		Assert.Null(Assert.Single(fixture.Driver.Connections).Transaction);
		await root.RollbackAsync().WaitAsync(TimeSpan.FromSeconds(3));

		async ValueTask CheckAsync(DbDataReader reader)
		{
			await Task.Yield();
			Task request = rollback ? root.RollbackAsync() : context.Session.DisposeAsync().AsTask();
			await Assert.ThrowsAsync<InvalidOperationException>(() => request.WaitAsync(TimeSpan.FromSeconds(3)));
			Assert.False(root.Context.IsCompletionRequested);
			Assert.False(context.Session.IsCompletionRequested);
			Assert.False(reader.IsClosed);
		}
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(false, true, false)]
	[InlineData(false, false, true)]
	[InlineData(false, true, true)]
	[InlineData(true, false, false)]
	[InlineData(true, true, true)]
	[InlineData(true, false, false, true)]
	[InlineData(false, false, false, true)]
	public async Task SimulatedReturning_WaitsForOutstandingReadBeforeReturningReader(bool publishing, bool failHandler, bool failRead, bool cancel = false)
	{
		await using var root = new Transaction();
		await using var fixture = new Fixture();
		var feature = new SessionFeature();
		fixture.Source.Features.Set<IReturningFeature>(feature);
		using var start = new ManualResetEventSlim();
		var read = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var publish = new ManualResetEventSlim(!publishing);
		var handlerError = new ApplicationException();
		var readError = new ApplicationException();
		Task<bool> pending = null;
		fixture.Driver.Read = _ =>
		{
			start.Set();
			Assert.True(publish.Wait(TimeSpan.FromSeconds(5)));
			return read.Task;
		};

		var executor = new CheckingExecutor(reader =>
		{
			pending = publishing ? Task.Run(() => reader.ReadAsync()) : reader.ReadAsync();
			Assert.True(start.Wait(TimeSpan.FromSeconds(3)));

			if(failHandler)
				throw handlerError;

			return ValueTask.CompletedTask;
		});

		var statement = new UpdateStatement(fixture.Context.Entity) { Returning = new() };
		var operation = executor.ExecuteAsync(fixture.Context, statement, default).AsTask();

		try
		{
			Assert.False(operation.IsCompleted);
			Assert.Equal(0, Assert.Single(fixture.Driver.Commands).Reader.DisposeCount);
		}
		finally
		{
			publish.Set();

			if(cancel)
				read.SetCanceled();
			else if(failRead)
				read.SetException(readError);
			else
				read.SetResult(true);
		}

		var error = await Record.ExceptionAsync(() => operation.WaitAsync(TimeSpan.FromSeconds(3)));

		if(cancel)
			Assert.IsAssignableFrom<OperationCanceledException>(error);
		else if(failHandler && failRead)
			Assert.Collection(Assert.IsType<AggregateException>(error).InnerExceptions,
				ex => Assert.Same(handlerError, ex), ex => Assert.Same(readError, ex));
		else if(failHandler || failRead)
			Assert.Same(failHandler ? handlerError : readError, error);
		else
			Assert.IsType<InvalidOperationException>(error);

		if(cancel)
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
		else if(failRead)
			Assert.Same(readError, await Record.ExceptionAsync(() => pending));
		else
			Assert.True(await pending);

		Assert.Equal(1, Assert.Single(fixture.Driver.Commands).Reader.DisposeCount);
		Assert.Equal(1, Assert.Single(fixture.Driver.Commands).DisposeCount);
		await root.RollbackAsync().WaitAsync(TimeSpan.FromSeconds(3));
	}

	private sealed class PreparingExecutor(Func<ValueTask> check) : DataUpdateExecutor
	{
		protected override ValueTask OnMutatingAsync(IDataMutateContext context, UpdateStatement statement, CancellationToken cancellation) => check();
	}

	private sealed class ExplicitFeature(Func<ValueTask> check) : ReturningFeature, IReturningFeature
	{
		async ValueTask<bool> IReturningFeature.ExecuteAsync(IDataMutateContext context, IMutateStatement statement,
			Func<CancellationToken, ValueTask<bool>> execute,
			Func<DbDataReader, CancellationToken, ValueTask<bool>> populate, CancellationToken cancellation)
		{
			await check();
			return await execute(cancellation);
		}
	}

	private sealed class SessionFeature : ReturningFeature
	{
		protected override async ValueTask<bool> OnExecuteAsync(IDataMutateContext context, IMutateStatement statement,
			Func<CancellationToken, ValueTask<bool>> execute,
			Func<DbDataReader, CancellationToken, ValueTask<bool>> populate, CancellationToken cancellation)
		{
			await using var command = context.Session.Build(context, statement);
			await using var reader = await command.ExecuteReaderAsync(cancellation);

			try
			{
				return await populate(reader, cancellation);
			}
			finally { Assert.False(reader.IsClosed); }
		}
	}

	private sealed class CheckingExecutor(Func<DbDataReader, ValueTask> check) : DataUpdateExecutor
	{
		protected override async ValueTask<bool> OnMutatedAsync(IDataMutateContext context, UpdateStatement statement, int count, CancellationToken cancellation)
		{
			await check(null);
			return true;
		}

		protected override async ValueTask<bool> OnMutatedAsync(IDataMutateContext context, UpdateStatement statement, DbDataReader reader, CancellationToken cancellation)
		{
			await check(reader);
			return true;
		}
	}

	private sealed class LeasedFeature(bool simulated) : ReturningFeature
	{
		public DataConnectorTest.DbReaderMocker Reader { get; private set; }

		protected override async ValueTask<bool> OnExecuteAsync(IDataMutateContext context, IMutateStatement statement,
			Func<CancellationToken, ValueTask<bool>> execute,
			Func<DbDataReader, CancellationToken, ValueTask<bool>> populate, CancellationToken cancellation)
		{
			await using var lease = await context.Session.AcquireLeaseAsync(cancellation: cancellation);
			if(simulated)
			{
				await using var reader = this.Reader = new DataConnectorTest.DbReaderMocker((DataConnectorTest.DataDriverMocker)context.Source.Driver);
				return await populate(reader, cancellation);
			}

			var returning = statement.Returning;
			statement.Returning = null;

			try
			{
				return await execute(cancellation);
			}
			finally { statement.Returning = returning; }
		}
	}

	private sealed class InterceptingFeature : ReturningFeature
	{
		public int Count { get; private set; }
		public IMutateStatement Statement { get; private set; }
		protected override ValueTask<bool> OnExecuteAsync(IDataMutateContext context, IMutateStatement statement,
			Func<CancellationToken, ValueTask<bool>> execute,
			Func<DbDataReader, CancellationToken, ValueTask<bool>> populate, CancellationToken cancellation)
		{
			this.Count++;
			this.Statement = statement;
			return ValueTask.FromResult(false);
		}
	}

	private sealed class ReaderFeature(DbDataReader reader) : ReturningFeature
	{
		protected override async ValueTask<bool> OnExecuteAsync(IDataMutateContext context, IMutateStatement statement,
			Func<CancellationToken, ValueTask<bool>> execute,
			Func<DbDataReader, CancellationToken, ValueTask<bool>> populate, CancellationToken cancellation)
		{
			await using(reader)
				return await populate(reader, cancellation);
		}
	}

	private sealed class Fixture : IAsyncDisposable
	{
		private readonly DataAccess _access;
		public Fixture(bool suppressed = false)
		{
			var entity = new DataEntity(null, $"ReturningFeature{Guid.NewGuid():N}");
			entity.Properties.Simplex(nameof(Row.Value), DataType.Int32, false);
			Mapping.Entities.Add(entity);
			this.Driver = new DataConnectorTest.DataDriverMocker();
			this.Source = new DataConnectorTest.DataSourceMocker(this.Driver);

			if(suppressed)
				this.Source.Features.Set<ITransactionFeature>(new TransactionFeature(true));

			_access = new DataAccess("ReturningFeature");
			_access.Provider.Multiplexer = new Multiplexer(this.Source);
			this.Options = DataUpdateOptions.Return(ReturningKind.Newer, nameof(Row.Value)).Build();
			this.Context = new DataUpdateContext(_access, entity.Name, new Row { Value = 2 }, Condition.Equal(nameof(Row.Value), 1),
				SchemaParser.Instance.Parse(entity.Name, nameof(Row.Value), typeof(Row)), this.Options);
		}

		public DataConnectorTest.DataDriverMocker Driver { get; }
		public DataConnectorTest.DataSourceMocker Source { get; }
		public DataUpdateOptions Options { get; }
		public DataUpdateContext Context { get; }
		public async ValueTask DisposeAsync()
		{
			DataReturning.Discard(this.Context);
			await this.Context.Session.DisposeAsync();
			this.Context.Dispose();
			await _access.DisposeAsync();
			Mapping.Entities.Remove(this.Context.Name);
		}
	}

	private sealed class Row
	{
		public int Value { get; set; }
	}

	private sealed class Multiplexer(IDataSource source) : IDataMultiplexer
	{
		public IDataSourceProvider Provider => null;
		public IDataSourceSelector Selector => null;
		public IDataSource GetSource(IDataAccessContextBase context) => source;
	}
}
