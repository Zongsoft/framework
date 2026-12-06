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
			try { foreach(var row in rows) yield return row; }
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
		private readonly DataAccess _access = new("MutationResults");
		public Fixture(bool upsert, object data, bool returning)
		{
			var entity = new DataEntity(null, $"MutationResults{Guid.NewGuid():N}");
			var sequence = entity.Properties.Simplex(nameof(Row.Value), DataType.Int32, false);
			sequence.Sequence = DataEntityPropertySequence.Create(sequence, new DataPropertySequence("*"));
			entity.Properties.Simplex(nameof(Row.Label), DataType.String, true);
			Mapping.Entities.Add(entity);
			var source = new DataConnectorTest.DataSourceMocker(this.Driver);
			source.Features.Set<IReturningFeature>(ReturningFeature.Instance);
			_access.Provider.Multiplexer = new Multiplexer(source);
			var schema = SchemaParser.Instance.Parse(entity.Name, "*", typeof(Row));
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
			Mapping.Entities.Remove(this.Context.Name);
		}
	}

	private sealed class Multiplexer(IDataSource source) : IDataMultiplexer
	{
		public IDataSourceProvider Provider => throw new NotSupportedException();
		public IDataSourceSelector Selector => throw new NotSupportedException();
		public IDataSource GetSource(IDataAccessContextBase context) => source;
	}
}
