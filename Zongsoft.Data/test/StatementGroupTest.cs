using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

[Collection(nameof(DataConnectorCollection))]
public class StatementGroupTest
{
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public async Task InsertBindsGroupedNavigationParameters(int grouping)
	{
		await using var scope = new Scope();
		var schema = new SchemaParser(Mapping.Default).Parse(scope.Root.Name, "Value,Children{Value}", typeof(Row));
		var data = new Row { Value = 17, Children = [new()] };
		using var context = new DataInsertContext(scope.Access, scope.Root.Name, false, data, schema);
		await using var session = context.Session;
		var statement = new InsertStatement(scope.Root, null);
		var child = new UpsertStatement(scope.Child, schema.Find(nameof(Row.Children)));
		var parameter = child.Parameters.Add(nameof(Row.Value), DataType.Int32);
		statement.Slaves.Add(Wrap(child, grouping));

		Assert.True(await new DataInsertExecutor().ExecuteAsync(context, statement, CancellationToken.None));
		Assert.Equal(17, parameter.Value);
		Assert.Same(data, context.Data);
		Assert.Single(scope.Driver.Commands);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public async Task SelectPopulatesGroupedNavigation(int grouping)
	{
		await using var scope = new Scope();
		var schema = new SchemaParser(Mapping.Default).Parse(scope.Root.Name, "Value,Children{Value}", typeof(Row));
		using var context = new DataSelectContext(scope.Access, scope.Root.Name, typeof(Row), null, null, schema, null, null);
		await using var session = context.Session;
		var statement = new SelectStatement(scope.Root);
		statement.Slaves.Add(Wrap(new SelectStatement(scope.Child, nameof(Row.Children)), grouping));
		await DataExecutorUtility.ExecuteAsync(context, statement, DataExecutor.Instance);
		var rows = new List<Row>();

		await foreach(var row in Assert.IsAssignableFrom<IAsyncEnumerable<Row>>(context.Result))
			rows.Add(row);

		var parent = Assert.Single(rows);
		Assert.Equal(1, parent.Value);
		Assert.NotNull(parent.Children);
		Assert.Equal(1, Assert.Single(parent.Children).Value);
		Assert.Equal(2, scope.Driver.Commands.Length);
		Assert.All(scope.Driver.Commands, command =>
		{
			Assert.Equal(1, command.Reader.DisposeCount);
			Assert.Equal(1, command.DisposeCount);
		});
	}

	[Theory]
	[InlineData(0, false)]
	[InlineData(1, false)]
	[InlineData(2, false)]
	[InlineData(0, true)]
	[InlineData(1, true)]
	[InlineData(2, true)]
	public async Task UpdateRetainsCollectedKeysForGroupedNavigation(int grouping, bool dynamic)
	{
		await using var scope = new Scope();
		var schema = new SchemaParser(Mapping.Default).Parse(scope.Root.Name, nameof(Row.Value), typeof(Row));
		using var context = new DataUpdateContext(scope.Access, scope.Root.Name, new Row { Value = 17 }, null, schema);
		await using var session = context.Session;
		var statement = new UpdateStatement(scope.Root) { Returning = new() };
		var child = new UpdateStatement(scope.Child);
		var link = new UpdateStatement.Link(child);
		link.Fields.Add(new(statement.Table.CreateField(nameof(Row.Value), nameof(Row.Value)), child.Table.CreateField(scope.Child.Properties[nameof(Row.Value)])));
		statement.Links.Add(link);
		var slave = Wrap(child, grouping);
		var feature = new ExecutionFeature();
		var existing = slave.Features.Get<IStatementExecutionFeature>();
		slave.Features.Set<IStatementExecutionFeature>(existing == null ? feature : new StatementExecutionFeature(existing, feature));

		if(!dynamic)
			statement.Slaves.Add(slave);

		var childExecuted = false;
		scope.Driver.Build = current =>
		{
			if(dynamic && current == statement)
				statement.Slaves.Add(slave);
			if(current != child)
				return;

			Assert.Equal(1, feature.Preparations);
			Assert.Equal(0, feature.Completions);
			childExecuted = true;
			Assert.NotNull(child.Where);
			Assert.Equal(1, Assert.Single(child.Parameters).Value);
		};

		await DataExecutorUtility.ExecuteAsync(context, statement, DataExecutor.Instance);
		Assert.True(childExecuted);
		Assert.Equal(1, feature.Preparations);
		Assert.Equal(1, feature.Completions);
		Assert.Equal(2, scope.Driver.Commands.Length);
		Assert.Null(child.Where);
		Assert.Empty(child.Parameters);
		Assert.Empty(link.Keys);
	}

	[Theory]
	[InlineData(DataAccessMethod.Update, false)]
	[InlineData(DataAccessMethod.Update, true)]
	[InlineData(DataAccessMethod.Upsert, false)]
	[InlineData(DataAccessMethod.Upsert, true)]
	[InlineData(DataAccessMethod.Delete, false)]
	[InlineData(DataAccessMethod.Delete, true)]
	public async Task InsertContextCannotBypassImmutableTarget(DataAccessMethod method, bool typed)
	{
		await using var scope = new Scope();
		scope.Child.Immutable = true;
		var schema = new SchemaParser(Mapping.Default).Parse(scope.Root.Name, nameof(Row.Value), typeof(Row));
		using var context = new DataInsertContext(scope.Access, scope.Root.Name, false, new Row(), schema);
		await using var session = context.Session;
		IMutateStatement statement = method switch
		{
			DataAccessMethod.Update => new UpdateStatement(scope.Child),
			DataAccessMethod.Upsert => new UpsertStatement(scope.Child, null),
			_ => new DeleteStatement(scope.Child),
		};

		await Assert.ThrowsAsync<DataException>(async () =>
		{
			if(!typed)
				await DataExecutor.Instance.ExecuteAsync(context, new StatementGroup([new InsertStatement(scope.Root, null), statement]));
			else if(statement is UpdateStatement update)
				await new DataUpdateExecutor().ExecuteAsync(context, update, CancellationToken.None);
			else if(statement is UpsertStatement upsert)
				await new DataUpsertExecutor().ExecuteAsync(context, upsert, CancellationToken.None);
			else
				await new DataDeleteExecutor().ExecuteAsync(context, (DeleteStatement)statement, CancellationToken.None);
		});
		Assert.Empty(scope.Driver.Commands);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task EveryMutationTargetIsChecked(bool deletion)
	{
		await using var scope = new Scope();
		scope.Child.Immutable = true;
		var schema = new SchemaParser(Mapping.Default).Parse(scope.Root.Name, nameof(Row.Value), typeof(Row));
		using var context = new DataUpdateContext(scope.Access, scope.Root.Name, new Row(), null, schema);
		await using var session = context.Session;
		var update = new UpdateStatement(scope.Root);
		var delete = new DeleteStatement(scope.Root);
		update.Tables.Add(new TableIdentifier(scope.Child));
		delete.Tables.Add(new TableIdentifier(scope.Child));
		await Assert.ThrowsAsync<DataException>(() => DataExecutor.Instance.ExecuteAsync(context, deletion ? delete : update).AsTask());
		Assert.Empty(scope.Driver.Commands);
	}

	[Fact]
	public async Task ImmutableContextDoesNotBlockAllowedOperationsOnActualTargets()
	{
		await using var scope = new Scope();
		scope.Root.Immutable = true;
		var schema = new SchemaParser(Mapping.Default).Parse(scope.Root.Name, nameof(Row.Value), typeof(Row));
		using var context = new DataUpdateContext(scope.Access, scope.Root.Name, new Row(), null, schema);
		await using var session = context.Session;
		await DataExecutor.Instance.ExecuteAsync(context, new StatementGroup([new InsertStatement(scope.Root, null), new UpdateStatement(scope.Child)]));
		Assert.Equal(2, scope.Driver.Commands.Length);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task GeneratedSequenceWritebackChecksItsActualTarget(bool immutable)
	{
		await using var scope = new Scope();
		scope.Root.Immutable = immutable;
		scope.Root.SetKey(nameof(Row.Value));
		var sequence = (IDataEntitySimplexProperty)scope.Child.Properties[nameof(Row.Value)];
		sequence.Sequence = DataEntityPropertySequence.Create(sequence, new DataPropertySequence("*"));
		var schema = new SchemaParser(Mapping.Default).Parse(scope.Root.Name, "Value,Children{Value}", typeof(Row));
		var data = new Row { Value = 17, Children = [new()] };
		using var context = new DataInsertContext(scope.Access, scope.Root.Name, false, data, schema);
		await using var session = context.Session;
		var parent = new InsertStatement(scope.Root, null);
		var child = new UpsertStatement(scope.Child, schema.Find(nameof(Row.Children)));
		child.Parameters.Add(nameof(Row.Value), DataType.Int32);
		parent.Slaves.Add(child);

		if(immutable)
			await Assert.ThrowsAsync<DataException>(() => DataExecutor.Instance.ExecuteAsync(context, parent).AsTask());
		else
			await DataExecutor.Instance.ExecuteAsync(context, parent);

		var writeback = Assert.IsType<UpdateStatement>(Assert.Single(child.Slaves));
		Assert.Same(scope.Root, writeback.Table.Entity);
		Assert.Equal(immutable ? 2 : 3, scope.Driver.Commands.Length);
		Assert.Same(data, context.Data);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task MutationExecutorPreservesContinuationAndFeatureCallbacks(bool continued, bool dispatched)
	{
		await using var scope = new Scope();
		var schema = new SchemaParser(Mapping.Default).Parse(scope.Root.Name, nameof(Row.Value), typeof(Row));
		using var context = new DataInsertContext(scope.Access, scope.Root.Name, false, new Row(), schema);
		await using var session = context.Session;
		var parent = new InsertStatement(scope.Root, null);
		var child = new InsertStatement(scope.Child, null);
		parent.Slaves.Add(child);
		var feature = new ExecutionFeature();
		parent.Features.Set<IStatementExecutionFeature>(feature);
		child.Features.Set<IStatementExecutionFeature>(feature);
		var executor = new MutationExecutor(continued);

		if(dispatched)
			await new Dispatcher(executor).ExecuteAsync(context, parent);
		else
			Assert.Equal(continued, await executor.ExecuteAsync(context, parent, CancellationToken.None));

		Assert.Equal(dispatched && continued ? new[] { parent, child } : [parent], executor.Statements);
		Assert.Equal(1, feature.Preparations);
		Assert.Equal(1, feature.Completions);
		Assert.Empty(scope.Driver.Commands);
	}

	private static IStatementBase Wrap(IStatementBase statement, int grouping)
	{
		if(grouping == 0)
			return statement;

		if(grouping == 1)
			return new StatementGroup([new StatementGroup([statement])]);

		var group = new StatementGroup([]);
		group.Slaves.Add(new StatementGroup([statement]));
		return group;
	}

	public sealed class Row
	{
		public int Value { get; set; }
		public List<Row> Children { get; set; }
	}

	private sealed class MutationExecutor(bool continued) : DataInsertExecutor
	{
		public List<InsertStatement> Statements { get; } = [];
		protected override ValueTask<bool> OnExecuteAsync(IDataMutateContext context, InsertStatement statement, CancellationToken cancellation)
		{
			this.Statements.Add(statement);
			return ValueTask.FromResult(continued);
		}
	}

	private sealed class Dispatcher(IDataExecutor<InsertStatement> executor) : DataExecutor
	{
		protected override IDataExecutor<InsertStatement> CreateInsertExecutor() => executor;
	}

	private sealed class ExecutionFeature : IStatementExecutionFeature
	{
		public int Preparations { get; private set; }
		public int Completions { get; private set; }
		public ValueTask OnExecutingAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default)
		{
			this.Preparations++;
			return ValueTask.CompletedTask;
		}
		public ValueTask OnExecutedAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default)
		{
			this.Completions++;
			return ValueTask.CompletedTask;
		}
	}

	private sealed class Scope : IAsyncDisposable
	{
		public Scope()
		{
			this.Root = new DataEntity(null, $"GroupRoot{Guid.NewGuid():N}");
			this.Child = new DataEntity(null, $"GroupChild{Guid.NewGuid():N}");
			this.Root.Properties.Simplex(nameof(Row.Value), DataType.Int32, false);
			this.Child.Properties.Simplex(nameof(Row.Value), DataType.Int32, false);
			Mapping.Default.Entities.Add(this.Root);
			Mapping.Default.Entities.Add(this.Child);
			var navigation = this.Root.Properties.Complex(nameof(Row.Children), this.Child.Name, false, DataAssociationMultiplicity.Many);
			navigation.Links = [new DataAssociationLink(navigation, nameof(Row.Value))];
			this.Access = new DataAccessor("Groups");
			this.Access.Provider.Multiplexer = new Multiplexer(new DataConnectorTest.DataSourceMocker(this.Driver));
		}
		public DataEntity Root { get; }
		public DataEntity Child { get; }
		public Driver Driver { get; } = new();
		public DataAccessor Access { get; }
		public async ValueTask DisposeAsync()
		{
			try { await this.Access.DisposeAsync(); }
			finally
			{
				Mapping.Default.Entities.Remove(this.Root.Name);
				Mapping.Default.Entities.Remove(this.Child.Name);
			}
		}
	}

	private sealed class Driver : DataConnectorTest.DataDriverMocker, IStatementBinder
	{
		public Action<IStatementBase> Build { get; set; }
		public override DbCommand CreateCommand(IDataAccessContextBase context, IStatementBase statement)
		{
			this.Build?.Invoke(statement);
			return base.CreateCommand(context, statement);
		}
		protected override IStatementBinder CreateBinder() => this;
		ValueTask IStatementBinder.BindAsync(IDataMutateContextBase context, IStatementBase statement, DbCommand command, CancellationToken cancellation) => ValueTask.CompletedTask;
	}

	private sealed class Multiplexer(IDataSource source) : IDataMultiplexer
	{
		public IDataSourceProvider Provider => throw new NotSupportedException();
		public IDataSourceSelector Selector => throw new NotSupportedException();
		public IDataSource GetSource(IDataAccessContextBase context) => source;
	}
}
