using System;
using System.Linq;
using System.Threading.Tasks;

using MySqlConnector;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Exploring;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;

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

	[Fact]
	public async Task ParametersOnlyAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var feature = MySqlDriver.Instance.Features.Get<IProberFeature>();
		var source = new DataSource("Probe", "Unused", MySqlDriver.NAME);
		var operation = await feature.ProbeAsync(source, null, "SELECT @store, @store, '@skip' /* ? */", [], cancellation);
		var parameter = Assert.Single(operation.Parameters);
		Assert.Equal("store", parameter.Name);
		Assert.Equal(DataType.Object, parameter.Type);
		Assert.Null(operation.Result);
		Assert.Null(operation.Mutability);
		await Assert.ThrowsAsync<ArgumentException>(async () => await feature.ProbeAsync(source, null, "SELECT @a, @A", [], cancellation));
	}

	[Theory]
	[InlineData(DataCommandMutability.None, "SELECT @id LIMIT invalid")]
	[InlineData(DataCommandMutability.None, "SELECT @id LIMIT 18446744073709551616")]
	[InlineData(DataCommandMutability.None, "SELECT @id LIMIT 1.")]
	[InlineData(DataCommandMutability.None, "SELECT @id LIMIT 5,")]
	[InlineData(DataCommandMutability.None, "SELECT @id LIMIT 1 OFFSET")]
	[InlineData(DataCommandMutability.None, "SELECT @id LIMIT 1,2,3")]
	[InlineData(DataCommandMutability.None, "SELECT @id LIMIT 1 LIMIT 2")]
	[InlineData(DataCommandMutability.None, "SELECT @id LIMIT -1")]
	[InlineData(DataCommandMutability.None, "SELECT @id LIMIT 1+2")]
	[InlineData(DataCommandMutability.None, "SELECT @id LIMIT 1.5")]
	[InlineData(DataCommandMutability.None, "SELECT @id OFFSET 1")]
	[InlineData(DataCommandMutability.None, "SELECT * FROM (SELECT 1 LIMIT @id) t")]
	[InlineData(DataCommandMutability.None, "WITH c AS (SELECT 1 LIMIT 10 OFFSET @id) SELECT * FROM c")]
	[InlineData(DataCommandMutability.None, "SELECT * FROM (SELECT 1 LIMIT 0, @id) t")]
	[InlineData(DataCommandMutability.None, "WITH c AS (SELECT @id) UPDATE t SET x=(SELECT 1)")]
	[InlineData(DataCommandMutability.None, "WITH c AS (SELECT @id) INSERT INTO t SELECT * FROM c")]
	[InlineData(DataCommandMutability.None, "SELECT @id FOR SHARE")]
	[InlineData(DataCommandMutability.None, "SELECT @id LOCK IN SHARE MODE")]
	[InlineData(DataCommandMutability.None, "SELECT @id := 2")]
	[InlineData(DataCommandMutability.None, "SELECT SQL_CALC_FOUND_ROWS @id")]
	[InlineData(DataCommandMutability.None, "SELECT SLEEP(@id)")]
	[InlineData(DataCommandMutability.None, "SELECT BENCHMARK(1,@id)")]
	[InlineData(DataCommandMutability.None, "SELECT RELEASE_LOCK(@id)")]
	[InlineData(DataCommandMutability.None, "SELECT @id, RELEASE_ALL_LOCKS()")]
	[InlineData(DataCommandMutability.None, "SELECT LOAD_FILE(@id)")]
	[InlineData(null, "SELECT @id")]
	[InlineData(DataCommandMutability.Update, "SELECT @id")]
	[InlineData(DataCommandMutability.None, "UPDATE Sales SET Amount = @id")]
	[InlineData(DataCommandMutability.None, "WITH c AS (SELECT @id) DELETE FROM Sales")]
	[InlineData(DataCommandMutability.None, "SELECT @id FOR UPDATE")]
	[InlineData(DataCommandMutability.None, "SELECT @id INTO OUTFILE 'ignored'")]
	[InlineData(DataCommandMutability.None, "SELECT GET_LOCK(@id, 0)")]
	[InlineData(DataCommandMutability.None, "CALL GetDailyNet(@id)")]
	public async Task SkipQueryAsync(DataCommandMutability? mutability, string script)
	{
		var feature = MySqlDriver.Instance.Features.Get<IProberFeature>();
		var source = new DataSource("Probe", "Unused", MySqlDriver.NAME);
		var operation = await feature.ProbeAsync(source, mutability, script, [], TestContext.Current.CancellationToken);
		Assert.Equal("id", Assert.Single(operation.Parameters).Name);
		Assert.Equal(mutability, operation.Mutability);
		Assert.Null(operation.Result);
	}

	[Theory]
	[InlineData("SELECT @id --not a comment")]
	[InlineData("SELECT @id /* unfinished")]
	[InlineData("SELECT 'ambiguous\\'quote', @id")]
	[InlineData("SELECT '@id")]
	[InlineData("SELECT 1\0, @id")]
	public async Task RejectAmbiguousTokensAsync(string script)
	{
		var feature = MySqlDriver.Instance.Features.Get<IProberFeature>();
		var source = new DataSource("Probe", "Unused", MySqlDriver.NAME);

		await Assert.ThrowsAsync<NotSupportedException>(async () =>
			await feature.ProbeAsync(source, DataCommandMutability.None, script, [], TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task RejectBatchesAndSkipStoredProceduresAsync()
	{
		var feature = MySqlDriver.Instance.Features.Get<IProberFeature>();
		var source = new DataSource("Probe", "Unused", MySqlDriver.NAME);
		var cancellation = TestContext.Current.CancellationToken;
		await Assert.ThrowsAsync<NotSupportedException>(async () => await feature.ProbeAsync(source, DataCommandMutability.None, "SELECT 1; UPDATE Sales SET Amount=1", [], cancellation));
		await Assert.ThrowsAsync<NotSupportedException>(async () => await feature.ProbeAsync(source, DataCommandMutability.None, "SELECT 1 /*! INTO OUTFILE 'ignored' */", [], cancellation));
		await Assert.ThrowsAsync<NotSupportedException>(async () => await feature.ProbeAsync(source, DataCommandMutability.None, "SELECT 1 /*M! INTO OUTFILE 'ignored' */", [], cancellation));
		var command = new DataCommand(null, "GetDailyNet") { Type = DataCommandType.Procedure };
		Assert.Null(await feature.ProbeAsync(source, command, cancellation));
	}

	[Theory]
	[InlineData("SELECT @name, ?")]
	[InlineData("SELECT ?, @name")]
	[InlineData("SELECT ?name, ?")]
	[InlineData("SELECT ?, ?name")]
	[InlineData("SELECT @p1, ?")]
	[InlineData("SELECT ? LIMIT @take")]
	[InlineData("SELECT @store LIMIT ?")]
	public async Task RejectMixedPlaceholdersAsync(string script)
	{
		var feature = MySqlDriver.Instance.Features.Get<IProberFeature>();
		var source = new DataSource("Probe", "Unused", MySqlDriver.NAME);
		var cancellation = TestContext.Current.CancellationToken;

		await Assert.ThrowsAsync<ArgumentException>(async () => await feature.ProbeAsync(source, null, script, [], cancellation));
		await Assert.ThrowsAsync<ArgumentException>(async () => await feature.ProbeAsync(source, DataCommandMutability.None, script, [], cancellation));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task BindingRejectsMixedPlaceholdersWithoutProbingAsync(bool named, bool strict)
	{
		var script = "SELECT @store LIMIT ?";
		var mapping = new Mapping();
		var store = new DataCommandParameter("store", DataType.Int32);
		var take = new DataCommandParameter("take", DataType.Int32) { Alias = "?" };
		var command = named ?
			mapping.Commands.Add("Daily").Script(MySqlDriver.NAME, script, store, take) :
			mapping.Commands.Script(MySqlDriver.NAME, script, store, take);

		DataEnvironment.Drivers.Add(MySqlDriver.Instance);

		try
		{
			var settings = Configuration.MySqlConnectionSettingsDriver.Instance.GetSettings("Probe", "Database=Probe");
			await using var access = new DataAccess(settings.Name, new DataAccessOptions([settings], mapping: mapping));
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
	public void ExecutionOnlyChecksPlaceholders(string script)
	{
		var command = new DataCommand(null, "Execute").Script(MySqlDriver.NAME, script);

		using var native = MySqlDriver.Instance.CreateCommand(null, new ExecutionStatement(command));

		Assert.Equal(script, native.CommandText.TrimEnd());
	}

	[Fact]
	public async Task CancellationPreventsQueryAsync()
	{
		var feature = MySqlDriver.Instance.Features.Get<IProberFeature>();
		var source = new DataSource("Probe", "Unused", MySqlDriver.NAME);
		var cancellation = new System.Threading.CancellationToken(true);

		var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
			await feature.ProbeAsync(source, DataCommandMutability.None, "SELECT 1 LIMIT 2", [], cancellation));

		Assert.Equal(cancellation, error.CancellationToken);
	}

	[Theory]
	[InlineData("SELECT 1", "SELECT 1", 0)]
	[InlineData("(SELECT 1)", "(SELECT 1)", 0)]
	[InlineData("SELECT 1 /* ? */ # @name", "SELECT 1 /* ? */ # @name", 0)]
	[InlineData("SELECT 1. LIMIT 5", "SELECT 1. ", 0)]
	[InlineData("SELECT id FROM t WHERE cost > 10. LIMIT 55", "SELECT id FROM t WHERE cost > 10. ", 0)]
	[InlineData("SELECT 1 AS offset", "SELECT 1 AS offset", 0)]
	[InlineData("SELECT offset FROM t ORDER BY offset LIMIT 1", "SELECT offset FROM t ORDER BY offset ", 0)]
	[InlineData("SELECT t.lock FROM t WHERE t.lock IN (1,2)", "SELECT t.lock FROM t WHERE t.lock IN (1,2)", 0)]
	[InlineData("SELECT t.$limit FROM t ORDER BY $limit", "SELECT t.$limit FROM t ORDER BY $limit", 0)]
	[InlineData("SELECT @id LIMIT 7; -- end", "SELECT NULL ", 1)]
	[InlineData("SELECT @id LIMIT @take OFFSET ?skip", "SELECT NULL ", 3)]
	[InlineData("SELECT ? LIMIT ?, ?", "SELECT NULL ", 3)]
	[InlineData("SELECT ?name LIMIT /* skip */ 0, 3", "SELECT NULL ", 1)]
	[InlineData("SELECT 1 -- LIMIT 7", "SELECT 1 -- LIMIT 7", 0)]
	[InlineData("SELECT t.limit, t.update, t.long$limit FROM t", "SELECT t.limit, t.update, t.long$limit FROM t", 0)]
	[InlineData("SELECT REPLACE(@s, 'x', 'y'), INSERT(@s,1,1,'x')", "SELECT REPLACE(NULL, 'x', 'y'), INSERT(NULL,1,1,'x')", 1)]
	[InlineData("SELECT SUBSTRING(Name FROM 2 FOR 3) FROM t", "SELECT SUBSTRING(Name FROM 2 FOR 3) FROM t", 0)]
	[InlineData("SELECT * FROM JSON_TABLE('[]','$[*]' COLUMNS(n FOR ORDINALITY)) t", "SELECT * FROM JSON_TABLE('[]','$[*]' COLUMNS(n FOR ORDINALITY)) t", 0)]
	[InlineData("(SELECT 1 LIMIT 1) UNION ALL (SELECT 2 LIMIT 2) LIMIT 3", "(SELECT 1 LIMIT 1) UNION ALL (SELECT 2 LIMIT 2) ", 0)]
	[InlineData("SELECT 1 UNION SELECT 2 LIMIT 0 OFFSET 2", "SELECT 1 UNION SELECT 2 ", 0)]
	[InlineData("WITH c AS (SELECT 1 LIMIT 1,2) SELECT * FROM c;", "WITH c AS (SELECT 1 LIMIT 1,2) SELECT * FROM c", 0)]
	public async Task OnlyRewritesOuterPaginationAsync(string script, string expected, int count)
	{
		DataEnvironment.Drivers.Add(MySqlDriver.Instance);

		try
		{
			string query = null;
			var replay = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
			{
				await using var access = new DataAccess(settings.Name, new DataAccessOptions([settings]));
				var prober = access.Explorer.Probers[MySqlDriver.NAME];

				var procedure = await prober.ProbeAsync(DataCommandMutability.None, script, cancellation: cancellation);

				Assert.Equal(count, procedure.Parameters.Count);
				Assert.Equal("Value", Assert.Single(procedure.Result).Name);

				if(count == 3)
				{
					if(script.Contains("@id"))
						Assert.Equal(["id", "take", "skip"], procedure.Parameters.Select(item => item.Name));
					else
						Assert.Equal(["p1", "p2", "p3"], procedure.Parameters.Select(item => item.Name));
				}
			}, async (server, sql) =>
			{
				if(!server.IsActive)
					return false;

				query = sql;
				await server.WriteColumnAsync("Value", 3);
				await server.WriteAsync(4, [0xFE, 0, 0, 3, 0]);
				return true;
			});

			Assert.Equal(expected + "\nLIMIT 0", query);
			Assert.True(replay.IsReadOnly);
			Assert.Equal(1, replay.Rollbacks);
			Assert.Equal(0, replay.Commits);
		}
		finally
		{
			DataEnvironment.Drivers.Remove(MySqlDriver.Instance);
		}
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
				await using var access = new DataAccess(settings.Name, new DataAccessOptions([settings], mapping: mapping));
				var prober = access.Explorer.Probers[MySqlDriver.NAME];
				var script = positional ? "SELECT ? LIMIT ?, ?" : "SELECT @store LIMIT ?skip, @take";
				var procedure = await prober.ProbeAsync(script, cancellation);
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

	[Fact]
	public async Task SchemaErrorRollsBackAsync()
	{
		DataEnvironment.Drivers.Add(MySqlDriver.Instance);

		try
		{
			string query = null;
			var replay = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
			{
				await using var access = new DataAccess(settings.Name, new DataAccessOptions([settings]));
				var prober = access.Explorer.Probers[MySqlDriver.NAME];
				var script = "SELECT Missing FROM Sales WHERE Id = ? -- limit 5";
				var unknown = await prober.ProbeAsync(script, cancellation);
				Assert.Null(unknown.Mutability);
				Assert.Null(unknown.Result);
				Assert.Equal("?", Assert.Single(unknown.Parameters).Alias);
				var error = await Assert.ThrowsAsync<MySqlException>(async () => await prober.ProbeAsync(DataCommandMutability.None, script, cancellation: cancellation));
				Assert.Equal(1054, error.Number);
			}, async (server, sql) =>
			{
				if(!server.IsActive)
					return false;

				query = sql;
				await server.WriteErrorAsync(1, 1054);
				return true;
			});

			Assert.Equal("SELECT Missing FROM Sales WHERE Id = NULL -- limit 5\nLIMIT 0", query);
			Assert.Equal(1, replay.Rollbacks);
			Assert.Equal(0, replay.Commits);
		}
		finally
		{
			DataEnvironment.Drivers.Remove(MySqlDriver.Instance);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReadOnlySchemaAsync(bool named)
	{
		DataEnvironment.Drivers.Add(MySqlDriver.Instance);

		try
		{
			string query = null;
			var replay = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
			{
				var mapping = new Mapping();
				await using var access = new DataAccess(settings.Name, new DataAccessOptions([settings], mapping: mapping));
				var script = """
					/* limit */ WITH totals AS (SELECT Amount FROM Sales WHERE StoreId = @id LIMIT 20)
					SELECT SUM(Amount) AS NetAmount FROM totals WHERE 'limit' <> ';' LIMIT 500;
					""";
				Procedure procedure;

				if(named)
				{
					var command = mapping.Commands.Add("Sales.GetDailyNet", DataCommandMutability.None).Script(MySqlDriver.NAME, script);
					command.Parameters.Add("Store", DataType.Int32).Alias = "id";
					procedure = await access.Explorer.GetProcedureAsync(command.QualifiedName, cancellation);
					Assert.Equal(command.QualifiedName, procedure.QualifiedName);
				}
				else
				{
					var prober = access.Explorer.Probers[MySqlDriver.NAME];
					var parameter = new Procedure.Parameter("Store", DataType.Int32) { Alias = "id", DefaultValue = 42 };
					procedure = await prober.ProbeAsync(DataCommandMutability.None, script, [parameter], cancellation);
					Assert.Same(parameter, Assert.Single(procedure.Parameters));
					var command = mapping.Commands.Script(prober.Driver, script, procedure);
					Assert.Equal(DataCommandMutability.None, command.Mutability);
				}

				Assert.Equal(DataCommandMutability.None, procedure.Mutability);
				Assert.Equal("id", procedure.Parameters["Store"].Alias);
				var field = Assert.Single(procedure.Result);
				Assert.Equal("NetAmount", field.Name);
				Assert.Equal(DataType.Decimal, field.Type);
				Assert.Equal((byte)2, field.Scale);
				Assert.False(field.Nullable);
			}, async (server, sql) =>
			{
				if(!server.IsActive)
					return false;

				query = sql;
				await server.WriteAsync(1, [1]);
				await server.WriteAsync(2, [3, .. "def"u8, 0, 0, 0, 9, .. "NetAmount"u8, 0, 12, 63, 0, 18, 0, 0, 0, 246, 1, 0, 2, 0, 0]);
				await server.WriteAsync(3, [0xFE, 0, 0, 3, 0]);
				await server.WriteAsync(4, [0xFE, 0, 0, 3, 0]);
				return true;
			});

			Assert.True(replay.IsReadOnly);
			Assert.Equal(1, replay.Rollbacks);
			Assert.Equal(0, replay.Commits);
			Assert.Contains("StoreId = NULL LIMIT 20", query, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("LIMIT 500", query);
			Assert.EndsWith("\nLIMIT 0", query);
		}
		finally
		{
			DataEnvironment.Drivers.Remove(MySqlDriver.Instance);
		}
	}
}

[Collection("Database")]
public class ProbeDatabaseTest(DatabaseFixture database)
{
	[Fact]
	public async Task ReadColumnTypesAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var prober = database.Accessor.Explorer.Probers[MySqlDriver.NAME];
		var script = "SELECT CAST(@amount AS DECIMAL(16,2)) AS NetAmount, CAST(NULL AS DATE) AS TradeDate LIMIT 5";
		var procedure = await prober.ProbeAsync(DataCommandMutability.None, script, cancellation: TestContext.Current.CancellationToken);
		Assert.Equal("amount", Assert.Single(procedure.Parameters).Name);
		Assert.Equal(DataType.Date, procedure.Result["TradeDate"].Type);
		var total = procedure.Result["NetAmount"];
		Assert.Equal(DataType.Decimal, total.Type);
		Assert.Equal((byte)16, total.Precision);
		Assert.Equal((byte)2, total.Scale);
	}
}
