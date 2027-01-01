using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.MySql.Tests;

[CollectionDefinition(nameof(ProberTest), DisableParallelization = true)]
[Collection(nameof(ProberTest))]
public class ProberTest
{
	[Fact]
	public void CommandUsesSnapshotOfOutputFacets()
	{
		var metadata = new DataCommand(null, "GetDailyNet") { Type = DataCommandType.Procedure };
		var declaration = metadata.Parameters.Add("Amount", DataType.Decimal, 18, System.Data.ParameterDirection.Output);
		declaration.Precision = 16;
		declaration.Scale = 0;
		declaration.Nullable = false;
		var statement = new ExecutionStatement(metadata);
		statement.Parameters.Add(Expression.Parameter(declaration).Clone());
		declaration.Length = 0;
		declaration.Precision = 10;
		declaration.Scale = 2;
		declaration.Nullable = true;
		using var command = MySqlDriver.Instance.CreateCommand(null, statement);
		var parameter = command.Parameters["Amount"];
		Assert.Equal(18, parameter.Size);
		Assert.Equal((byte)16, parameter.Precision);
		Assert.Equal((byte)0, parameter.Scale);
		Assert.False(parameter.IsNullable);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task BindingRejectsMixedPlaceholdersWithoutProbingAsync(bool named, bool strict)
	{
		var script = strict ? "SELECT ? LIMIT @store" : "SELECT @store LIMIT ?";
		var mapping = new Mapping();
		var store = new DataCommandParameter("store", DataType.Int32);
		var take = new DataCommandParameter("take", DataType.Int32) { Alias = "?" };
		DataCommandParameter[] parameters = strict ? [take, store] : [store, take];

		var command = named ?
			mapping.Commands.Add("Daily").Script(MySqlDriver.NAME, script, parameters) :
			mapping.Commands.Script(MySqlDriver.NAME, script, parameters);

		DataEnvironment.Drivers.Add(MySqlDriver.Instance);

		try
		{
			var settings = Configuration.MySqlConnectionSettingsDriver.Instance.GetSettings("Probe", "Database=Probe");
			await using var access = new DataAccessor(settings.Name, new DataAccessOptions([settings], mapping: mapping));
			using var context = new DataExecuteContext(access, command.QualifiedName, true, typeof(int),
				[new Parameter("store", 10), new Parameter("take", 20)], new DataExecuteOptions { Strict = strict });
			await using var session = context.Session;
			var cancellation = TestContext.Current.CancellationToken;
			await using var iterator = new MySqlExecutionStatementBuilder().BuildAsync(context, cancellation).GetAsyncEnumerator(cancellation);

			Assert.True(await iterator.MoveNextAsync());
			Assert.Throws<ArgumentException>(() => MySqlDriver.Instance.CreateCommand(context, iterator.Current));
		}
		finally
		{
			DataEnvironment.Drivers.Remove(MySqlDriver.Instance);
		}
	}

	[Theory]
	[InlineData("SELECT '?', @store, `?`; UPDATE t SET x=@store /* ? */")]
	[InlineData("SELECT @@version, ?, '@name', `@id` # @skip")]
	[InlineData("SELECT ?store, @amount, 'it''s ?' -- ?")]
	[InlineData("SELECT ? /* @id */; SELECT ? /*! STRAIGHT_JOIN */")]
	public void ExecutionPreservesCommandText(string script)
	{
		var command = new DataCommand(null, "Execute").Script(MySqlDriver.NAME, script);

		using var native = MySqlDriver.Instance.CreateCommand(null, new ExecutionStatement(command));

		Assert.Equal(script, native.CommandText.TrimEnd());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecuteOriginalPaginationAsync(bool positional)
	{
		DataEnvironment.Drivers.Add(MySqlDriver.Instance);

		try
		{
			string query = null;
			await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
			{
				var mapping = new Mapping();
				await using var access = new DataAccessor(settings.Name, new DataAccessOptions([settings], mapping: mapping));
				var prober = access.Explorer.Probers[MySqlDriver.NAME];
				var script = positional ? "SELECT ? LIMIT ?, ?" : "SELECT @store LIMIT ?skip, @take";
				var alias = positional ? "?" : null;
				var procedure = await prober.ProbeAsync(script, [
					new("store", DataType.Int32) { Alias = alias },
					new("skip", DataType.Int32) { Alias = alias },
					new("take", DataType.Int32) { Alias = alias },
				], cancellation);
				var command = mapping.Commands.Script(prober.Driver, DataCommandMutability.None, script, procedure.Parameters);
				var inputs = procedure.Parameters.Select((item, index) => new Parameter(item.Name, (index + 1) * 10)).ToArray();

				var result = await access.ExecuteScalarAsync(command.QualifiedName, inputs, new DataExecuteOptions { Strict = true }, cancellation);

				Assert.Equal(1, result);
			}, (server, sql) =>
			{
				if(sql.StartsWith("SELECT ", StringComparison.OrdinalIgnoreCase))
					query = sql.TrimEnd();

				return Task.FromResult(false);
			});

			Assert.Equal("SELECT 10 LIMIT 20, 30", query);
		}
		finally
		{
			DataEnvironment.Drivers.Remove(MySqlDriver.Instance);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task OnlyExecutionDescribesFieldsAsync(bool named)
	{
		DataEnvironment.Drivers.Add(MySqlDriver.Instance);

		try
		{
			var count = 0;
			var observer = new FieldObserver();
			await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
			{
				var mapping = new Mapping();
				await using var access = new DataAccessor(settings.Name, new DataAccessOptions([settings], mapping: mapping));
				access.Interceptors.Add(observer);
				var script = "SELECT SUM(Amount) AS NetAmount, TradeDate FROM Sales WHERE StoreId = @id GROUP BY TradeDate LIMIT 500";
				IDataCommand command;
				Procedure procedure;

				if(named)
				{
					command = mapping.Commands.Add("Sales.GetDailyNet", DataCommandMutability.None).Script(MySqlDriver.NAME, script);
					command.Parameters.Add("Store", DataType.Int32).Alias = "id";
					procedure = await access.Explorer.GetProcedureAsync(command.QualifiedName, cancellation);

					Assert.Equal(command.QualifiedName, procedure.QualifiedName);
				}
				else
				{
					var prober = access.Explorer.Probers[MySqlDriver.NAME];
					var parameter = new Procedure.Parameter("Store", DataType.Int32) { Alias = "id", DefaultValue = 42 };
					procedure = await prober.ProbeAsync(DataCommandMutability.None, script, [parameter], cancellation);
					command = mapping.Commands.Script(prober.Driver, script, procedure);

					Assert.Same(parameter, Assert.Single(procedure.Parameters));
					Assert.Empty((await prober.ProbeAsync(script, cancellation)).Parameters);
				}

				Assert.Equal(DataCommandMutability.None, procedure.Mutability);
				Assert.Equal("id", procedure.Parameters["Store"].Alias);
				Assert.Null(procedure.Result);
				Assert.Null(observer.Fields);

				var rows = access.ExecuteAsync<decimal>(command.QualifiedName, [new Parameter("Store", 42)], new DataExecuteOptions { Strict = true }, cancellation);

				await foreach(var row in rows)
					Assert.Fail("The response contains no rows.");

				Assert.Null(procedure.Result);
			}, async (server, sql) =>
			{
				if(!sql.StartsWith("SELECT ", StringComparison.OrdinalIgnoreCase))
					return false;

				count++;
				Assert.EndsWith("StoreId = 42 GROUP BY TradeDate LIMIT 500", sql.TrimEnd());
				await server.WriteAsync(1, [2]);
				await server.WriteAsync(2, [3, .. "def"u8, 0, 0, 0, 9, .. "NetAmount"u8, 0, 12, 63, 0, 18, 0, 0, 0, 246, 1, 0, 2, 0, 0]);
				await server.WriteAsync(3, [3, .. "def"u8, 0, 0, 0, 9, .. "TradeDate"u8, 0, 12, 63, 0, 10, 0, 0, 0, 10, 0, 0, 0, 0, 0]);
				await server.WriteAsync(4, [0xFE, 0, 0, 3, 0]);
				await server.WriteAsync(5, [0xFE, 0, 0, 3, 0]);
				return true;
			});

			Assert.Equal(1, count);
			Assert.Equal(2, observer.Fields.Count);
			Assert.Equal("NetAmount", observer.Fields[0].Name);
			Assert.Equal(DataType.Decimal, observer.Fields[0].Type);
			Assert.Equal((byte)2, observer.Fields[0].Scale);
			Assert.False(observer.Fields[0].Nullable);

			Assert.Equal("TradeDate", observer.Fields[1].Name);
			Assert.Equal(DataType.Date, observer.Fields[1].Type);
		}
		finally
		{
			DataEnvironment.Drivers.Remove(MySqlDriver.Instance);
		}
	}
}

internal sealed class FieldObserver : IDataInterceptor
{
	public IReadOnlyList<Field> Fields { get; private set; }

	public async ValueTask OnFetchingAsync(DataInterceptionContext context, CancellationToken cancellation) =>
		this.Fields = await context.Reader.GetFieldsAsync(cancellation);
}

[Collection("Database")]
public class ProbeDatabaseTest(DatabaseFixture database)
{
	[Fact]
	public async Task ReadColumnTypesAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var cancellation = TestContext.Current.CancellationToken;
		var observer = new FieldObserver();
		var access = database.Accessor;
		var prober = access.Explorer.Probers[MySqlDriver.NAME];
		var script = "SELECT CAST(@amount AS DECIMAL(16,2)) AS NetAmount, CAST(NULL AS DATE) AS TradeDate WHERE FALSE";
		var procedure = await prober.ProbeAsync(DataCommandMutability.None, script, [new("amount", DataType.Decimal)], cancellation);
		var command = access.Mapping.Commands.Script(prober.Driver, script, procedure);

		Assert.Null(procedure.Result);
		access.Interceptors.Add(observer);

		try
		{
			await foreach(var row in access.ExecuteAsync<decimal>(command.QualifiedName, [new Parameter("amount", 1m)], new DataExecuteOptions { Strict = true }, cancellation))
				Assert.Fail("The response contains no rows.");

			Assert.Equal(DataType.Date, observer.Fields[1].Type);
			var total = observer.Fields[0];

			Assert.Equal(DataType.Decimal, total.Type);
			Assert.Equal((byte)16, total.Precision);
			Assert.Equal((byte)2, total.Scale);
		}
		finally
		{
			access.Interceptors.Remove(observer);
		}
	}
}
