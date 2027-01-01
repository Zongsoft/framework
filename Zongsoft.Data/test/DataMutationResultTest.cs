using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

[Collection(nameof(DataConnectorCollection))]
public class DataMutationResultTest
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task BatchClonesRetainFieldAndBindingState(bool upsert)
	{
		await using var fixture = new Fixture(upsert, new[] { new Row { Label = "First" }, new Row { Label = "Second" } }, false);
		var cancellation = TestContext.Current.CancellationToken;
		var statements = upsert ?
			new UpsertStatementBuilder().BuildAsync((DataUpsertContext)fixture.Context, cancellation) :
			new InsertStatementBuilder().BuildAsync((DataInsertContext)fixture.Context, cancellation);
		await using var iterator = statements.GetAsyncEnumerator(cancellation);
		Assert.True(await iterator.MoveNextAsync());
		var labels = new List<ParameterExpression>();

		foreach(var parameter in iterator.Current.Parameters)
		{
			if(parameter.Field?.Name == nameof(Row.Label))
				labels.Add(parameter);
		}

		Assert.Equal(2, labels.Count);
		Assert.Same(labels[0].Schema, labels[1].Schema);
		Assert.Same(labels[0].Field, labels[1].Field);
		Assert.NotEqual(labels[0].Name, labels[1].Name);
		Assert.All(labels, parameter =>
		{
			Assert.False(parameter.IsChanged);
			Assert.Equal(DataType.String, parameter.Type);
			Assert.True(parameter.Nullable);
			Assert.Equal(100, parameter.Length);
		});
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ReturnedRowsPopulateSequencesAndPublishOnlyOnCompletion(bool upsert, bool returning)
	{
		var rows = new[] { new Row(), new Row() };
		var disposed = false;
		await using var fixture = new Fixture(upsert, Enumerate(), returning);
		fixture.Context.Count = 2;
		using var table = CreateTable();
		await using var reader = table.CreateDataReader();
		Assert.True(await ReadAsync(fixture, reader));
		Assert.Equal(11, rows[0].Value);
		Assert.Equal(23, rows[1].Value);
		Assert.True(disposed);
		Assert.Equal(2, fixture.Context.Count);
		Assert.Empty(fixture.Context.Returning.Rows);
		Assert.False(reader.IsClosed);
		DataReturning.Validate(fixture.Context);
		DataReturning.Complete(fixture.Context);

		if(returning)
		{
			Assert.Equal(2, fixture.Context.Returning.Rows.Count);
			Assert.True(fixture.Context.Returning.Rows[0].TryGetValue(nameof(Row.Label), ReturningKind.Newer, out var first));
			Assert.Equal("First", first);
			Assert.True(fixture.Context.Returning.Rows[1].TryGetValue(nameof(Row.Label), ReturningKind.Newer, out var second));
			Assert.Equal("Second", second);
		}
		else
			Assert.Empty(fixture.Context.Returning.Rows);

		IEnumerable<Row> Enumerate()
		{
			try
			{
				foreach(var row in rows)
					yield return row;
			}
			finally { disposed = true; }
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task FailedRowPopulationDisposesInputAndKeepsResultsUnpublished(bool upsert, bool canceled)
	{
		var first = new Row();
		var disposed = false;
		var failure = new InvalidOperationException();
		using var cancellation = new CancellationTokenSource();
		await using var fixture = new Fixture(upsert, Enumerate(), true);
		using var table = CreateTable();
		await using var reader = table.CreateDataReader();

		if(canceled)
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReadAsync(fixture, reader, cancellation.Token).AsTask());
		else
			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync(fixture, reader).AsTask()));

		Assert.Equal(11, first.Value);
		Assert.True(disposed);
		Assert.Empty(fixture.Context.Returning.Rows);
		Assert.False(reader.IsClosed);

		IEnumerable<Row> Enumerate()
		{
			try
			{
				if(canceled)
					cancellation.Cancel();
				yield return first;
				throw failure;
			}
			finally { disposed = true; }
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task SeparateSequenceQueryPreservesSingleAndBatchAssignment(bool upsert, bool multiple)
	{
		var rows = new[] { new Row(), new Row(), new Row() };
		await using var fixture = new Fixture(upsert, multiple ? rows : rows[0], false);
		Assert.True(await new DataSelectExecutor().ExecuteAsync(fixture.Context, new SelectStatement(), CancellationToken.None));
		Assert.Equal(1, rows[0].Value);
		Assert.Equal(multiple ? 2 : 0, rows[1].Value);
		Assert.Equal(multiple ? 3 : 0, rows[2].Value);
		var command = Assert.Single(fixture.Driver.Commands);
		Assert.Equal(1, command.DisposeCount);
		Assert.Equal(1, command.Reader.DisposeCount);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task ReturnedRowsRetainInputAndReaderCleanupFailures(bool upsert, bool cancel)
	{
		var read = new AggregateException(new ApplicationException());
		var input = new ApplicationException();
		var close = new ApplicationException();
		var command = new ApplicationException();
		using var cancellation = new CancellationTokenSource();
		var disposals = 0;
		var rows = Read();
		await using var fixture = new Fixture(upsert, rows, false);
		var index = 0;
		fixture.Driver.Read = _ =>
		{
			if(index++ == 0)
				return Task.FromResult(true);

			if(!cancel)
				throw read;

			cancellation.Cancel();
			return Task.FromCanceled<bool>(cancellation.Token);
		};
		fixture.Driver.ReaderDispose = () => throw close;
		fixture.Driver.CommandDispose = () => throw command;
		var context = fixture.Context;
		var error = await Assert.ThrowsAsync<AggregateException>(() => upsert ?
			new DataUpsertExecutor().ExecuteAsync(context, new UpsertStatement(context.Entity, null) { Returning = new() }, cancellation.Token).AsTask() :
			new DataInsertExecutor().ExecuteAsync(context, new InsertStatement(context.Entity, null) { Returning = new() }, cancellation.Token).AsTask());

		Assert.Equal(4, error.InnerExceptions.Count);
		if(cancel)
			Assert.Equal(cancellation.Token, Assert.IsAssignableFrom<OperationCanceledException>(error.InnerExceptions[0]).CancellationToken);
		else
			Assert.Same(read, error.InnerExceptions[0]);
		Assert.Same(input, error.InnerExceptions[1]);
		Assert.Same(close, error.InnerExceptions[2]);
		Assert.Same(command, error.InnerExceptions[3]);
		Assert.Equal(1, disposals);
		Assert.Same(rows, context.Data);
		Assert.Equal(1, Assert.Single(fixture.Driver.Commands).Reader.DisposeCount);
		Assert.Equal(1, Assert.Single(fixture.Driver.Commands).DisposeCount);

		IEnumerable<Row> Read()
		{
			try
			{
				yield return new Row();
			}
			finally
			{
				disposals++;
				throw input;
			}
		}
	}

	[Fact]
	public async Task SplitBatchRetainsWriteAndInputFailures()
	{
		var execution = new ApplicationException();
		var input = new ApplicationException();
		var rows = Read();
		await using var fixture = new Fixture(false, rows, false);
		var context = fixture.Context;
		var statement = new InsertStatement(context.Entity, null) { BatchSize = 1 };
		statement.Fields.Add(statement.Table.CreateField(context.Entity.Properties[nameof(Row.Value)]));
		statement.Values.Add(Expression.Constant(1));
		fixture.Driver.Execute = _ => throw execution;
		var error = await Assert.ThrowsAsync<AggregateException>(() => new DataInsertExecutor().ExecuteAsync(context, statement, default).AsTask());
		Assert.Equal(new Exception[] { execution, input }, error.InnerExceptions);
		Assert.Same(rows, context.Data);

		IEnumerable<Row> Read()
		{
			try
			{
				yield return new Row();
			}
			finally { throw input; }
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CountingAndSplittingPreserveInputFailures(bool count)
	{
		var source = new FailingInput();
		await using var fixture = new Fixture(false, source, false);
		var context = (DataInsertContext)fixture.Context;
		var statement = new InsertStatement(context.Entity, null) { BatchSize = 1 };
		statement.Fields.Add(statement.Table.CreateField(context.Entity.Properties[nameof(Row.Value)]));
		statement.Values.Add(Expression.Constant(1));
		await using var statements = new InsertStatementBuilder().BuildAsync(context).GetAsyncEnumerator();
		var error = await Assert.ThrowsAsync<AggregateException>(() => count ?
			statements.MoveNextAsync().AsTask() :
			new DataInsertExecutor().ExecuteAsync(context, statement, default).AsTask());
		Assert.Equal(new Exception[] { source.Read, source.Cleanup }, error.InnerExceptions);
		Assert.Equal(1, source.Disposals);
		Assert.Same(source, context.Data);
		Assert.Empty(fixture.Driver.Commands);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task UnsplitBindingRetainsInputAndCommandFailures(bool failCommand)
	{
		var source = new FailingInput();
		await using var fixture = new Fixture(false, source, false);
		var context = fixture.Context;
		var statement = new InsertStatement(context.Entity, null) { BatchSize = 2 };
		statement.Fields.Add(statement.Table.CreateField(context.Entity.Properties[nameof(Row.Value)]));
		statement.Values.Add(statement.Parameters.Add(nameof(Row.Value), DataType.Int32));
		var cleanup = new ApplicationException();

		if(failCommand)
			fixture.Driver.CommandDispose = () => throw cleanup;

		var error = await Assert.ThrowsAsync<AggregateException>(() => new DataInsertExecutor().ExecuteAsync(context, statement, default).AsTask());
		if(failCommand)
		{
			Assert.Equal(2, error.InnerExceptions.Count);
			Assert.Same(cleanup, error.InnerExceptions[1]);
			error = Assert.IsType<AggregateException>(error.InnerExceptions[0]);
		}

		Assert.Equal(new Exception[] { source.Read, source.Cleanup }, error.InnerExceptions);
		Assert.Equal(1, source.Disposals);
		Assert.Same(source, context.Data);
		Assert.Equal(1, Assert.Single(fixture.Driver.Commands).DisposeCount);
	}

	[Fact]
	public async Task DeleteRestrictionRetainsForeignKeyAndCommandFailures()
	{
		await using var fixture = new Fixture(false, new Row(), false);
		var entity = (DataEntity)fixture.Context.Entity;
		var parent = entity.Properties.Complex("Parent", entity.Name, DataEntityComplexPropertyBehaviors.Restricts);
		parent.Links = [new(parent, nameof(Row.Value))];
		using var context = new DataDeleteContext((DataAccessor)fixture.Context.Accessor, entity.Name, Condition.Equal(nameof(Row.Value), 1), null);
		await using var session = context.Session;
		var cleanup = new ApplicationException();
		fixture.Driver.CommandDispose = () => throw cleanup;

		var error = await Assert.ThrowsAsync<AggregateException>(() => new DataDeleteExecutor().ExecuteAsync(context, new DeleteStatement(entity), default).AsTask());
		Assert.Collection(error.InnerExceptions,
			failure => Assert.Equal(DataConstraintKind.ForeignKey, Assert.IsType<DataConstraintException>(failure).Kind),
			failure => Assert.Same(cleanup, failure));
		Assert.Equal(1, Assert.Single(fixture.Driver.Commands).DisposeCount);
	}

	private sealed class FailingInput : IEnumerable<Row>, IEnumerator<Row>
	{
		public Exception Read { get; } = new ApplicationException();
		public Exception Cleanup { get; } = new ApplicationException();
		public int Disposals { get; private set; }
		public Row Current => throw new InvalidOperationException();
		object IEnumerator.Current => this.Current;
		public IEnumerator<Row> GetEnumerator() => this;
		IEnumerator IEnumerable.GetEnumerator() => this;
		public bool MoveNext() => throw this.Read;
		public void Reset() => throw new NotSupportedException();
		public void Dispose()
		{
			this.Disposals++;
			throw this.Cleanup;
		}
	}

	private static DataTable CreateTable()
	{
		var table = new DataTable();
		table.Columns.Add(nameof(Row.Value), typeof(int));
		table.Columns.Add("Label@Newer", typeof(string));
		table.Rows.Add(11, "First");
		table.Rows.Add(23, "Second");
		return table;
	}

	private static ValueTask<bool> ReadAsync(Fixture fixture, DbDataReader reader, CancellationToken cancellation = default) =>
		fixture.Context is DataInsertContext ?
			new ReaderExecutor<InsertStatement>().ReadAsync(fixture.Context, new InsertStatement(fixture.Context.Entity, null), reader, cancellation) :
			new ReaderExecutor<UpsertStatement>().ReadAsync(fixture.Context, new UpsertStatement(fixture.Context.Entity, null), reader, cancellation);

	private sealed class ReaderExecutor<TStatement> : DataMutateExecutor<TStatement> where TStatement : IMutateStatement
	{
		public ValueTask<bool> ReadAsync(IDataMutateContext context, TStatement statement, DbDataReader reader, CancellationToken cancellation) =>
			this.OnMutatedAsync(context, statement, reader, cancellation);
	}

	private sealed class Row
	{
		public int Value { get; set; }
		public string Label { get; set; }
	}

	private sealed class Fixture : IAsyncDisposable
	{
		private readonly DataAccessor _access = new("MutationResults");
		public Fixture(bool upsert, object data, bool returning)
		{
			var entity = new DataEntity(null, $"MutationResults{Guid.NewGuid():N}");
			var sequence = entity.Properties.Simplex(nameof(Row.Value), DataType.Int32, false);
			sequence.Sequence = DataEntityPropertySequence.Create(sequence, new DataPropertySequence("*"));
			entity.Properties.Simplex(nameof(Row.Label), DataType.String, true);
			Mapping.Default.Entities.Add(entity);
			var source = new DataConnectorTest.DataSourceMocker(this.Driver);
			source.Features.Set<IReturningFeature>(ReturningFeature.Instance);
			_access.Provider.Multiplexer = new Multiplexer(source);
			var schema = new SchemaParser(Mapping.Default).Parse(entity.Name, "*", typeof(Row));
			this.Context = upsert ? new DataUpsertContext(_access, entity.Name, data is IEnumerable, data, schema) :
				new DataInsertContext(_access, entity.Name, data is IEnumerable, data, schema);

			if(returning)
				this.Context.Returning.Columns.Append(nameof(Row.Label), ReturningKind.Newer);
		}
		public IDataMutateContext Context { get; }
		public DataConnectorTest.DataDriverMocker Driver { get; } = new();
		public async ValueTask DisposeAsync()
		{
			DataReturning.Discard(this.Context);
			await this.Context.Session.DisposeAsync();
			((IDisposable)this.Context).Dispose();
			await _access.DisposeAsync();
			Mapping.Default.Entities.Remove(this.Context.Name);
		}
	}

	private sealed class Multiplexer(IDataSource source) : IDataMultiplexer
	{
		public IDataSourceProvider Provider => throw new NotSupportedException();
		public IDataSourceSelector Selector => throw new NotSupportedException();
		public IDataSource GetSource(IDataAccessContextBase context) => source;
	}
}
