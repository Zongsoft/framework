using System;
using System.Threading.Tasks;

using Zongsoft.Data.Exploring;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.DuckDB.Tests;

[CollectionDefinition(nameof(ProberTest), DisableParallelization = true)]
[Collection(nameof(ProberTest))]
public class ProberTest
{
	[Fact]
	public async Task PrepareWithoutExecutingAsync()
	{
		DataEnvironment.Drivers.Add(DuckDBDriver.Instance);

		try
		{
			var cancellation = TestContext.Current.CancellationToken;
			var settings = Configuration.DuckDBConnectionSettingsDriver.Instance.GetSettings("Probe", "DataSource=:memory:");
			var mapping = new Mapping();
			var secondary = Configuration.DuckDBConnectionSettingsDriver.Instance.GetSettings("Probe#2", "DataSource=:memory:");
			await using var access = new DataAccess("Probe", new DataAccessOptions([settings, secondary], mapping: mapping));
			var prober = Assert.Single(access.Explorer.Probers);
			Assert.Equal(DuckDBDriver.NAME, prober.Driver);
			Assert.Same(prober, access.Explorer.Probers["duckdb"]);

			var script = "SELECT CAST($id AS INTEGER) AS Id, error('no execution') AS Broken, '$ignore' AS Label";
			var operation = await prober.ProbeAsync(script, cancellation);
			Assert.Null(operation.Name);
			Assert.Equal("id", Assert.Single(operation.Parameters).Name);
			Assert.Equal(3, operation.Result.Count);
			Assert.Same(operation.Result[0], operation.Result["id"]);
			Assert.Equal("Broken", operation.Result[1].Name);
			Assert.Equal(DataType.Int32, operation.Result[0].Type);

			var hint = new Procedure.Parameter("Store", DataType.Int32) { Alias = "id", DefaultValue = null };
			var described = await prober.ProbeAsync(script, [hint], cancellation);
			Assert.Same(hint, Assert.Single(described.Parameters));
			var command = mapping.Commands.Script(prober.Driver, script, described.Parameters);
			Assert.Equal("id", command.Parameters["Store"].Alias);
			Assert.True(command.Parameters["Store"].HasDefaultValue);
			Assert.True(command.IsAnonymous);
			Assert.Null(await access.Explorer.GetProcedureAsync(command.Name, cancellation));

			var query = "SELECT CAST($id AS INTEGER) AS StoreId";
			var named = mapping.Commands.Add("Sales.Daily").Script(prober.Driver, query, (DataCommandParameter)hint);
			var count = 0;

			await foreach(var listed in access.Explorer.GetProceduresAsync(cancellation))
			{
				Assert.Equal(named.QualifiedName, listed.QualifiedName);
				Assert.Null(listed.Result);
				count++;
			}

			Assert.Equal(1, count);
			var daily = await access.Explorer.GetProcedureAsync(named.QualifiedName, cancellation);
			Assert.Equal("Store", Assert.Single(daily.Parameters).Name);
			Assert.Equal("StoreId", Assert.Single(daily.Result).Name);
			var options = new DataExecuteOptions { Strict = true };
			var registered = mapping.Commands.Script(prober.Driver, query, daily.Parameters);
			var scalar = await access.ExecuteScalarAsync(registered.QualifiedName, [new Parameter("Store", 42)], options, cancellation);
			Assert.Equal(42, Convert.ToInt32(scalar));

			var untyped = "SELECT $id AS Id, 1 AS N";
			var pending = await prober.ProbeAsync(DataCommandMutability.None, untyped, [hint], cancellation);

			Assert.Equal(DataCommandMutability.None, pending.Mutability);
			Assert.Same(hint, Assert.Single(pending.Parameters));
			Assert.Null(pending.Result);

			var deferred = mapping.Commands.Script(prober.Driver, untyped, pending);
			var value = await access.ExecuteScalarAsync(deferred.QualifiedName, [new Parameter("Store", 57)], options, cancellation);

			Assert.Equal(57, Convert.ToInt32(value));

			var predicate = await prober.ProbeAsync("SELECT 1 AS N WHERE $x IS NULL", cancellation);

			Assert.Equal("x", Assert.Single(predicate.Parameters).Name);
			Assert.Null(predicate.Result);

			var mixedCase = mapping.Commands.Add("Sales.Mixed").Script(prober.Driver, query, new DataCommandParameter("Id", DataType.Int32));
			var mixed = await access.Explorer.GetProcedureAsync(mixedCase.QualifiedName, cancellation);
			var actual = await access.ExecuteScalarAsync(mixedCase.QualifiedName, [new Parameter("Id", 64)], options, cancellation);

			Assert.Null(mixed.Parameters["Id"].Alias);
			Assert.Equal(64, Convert.ToInt32(actual));

			var known = await prober.ProbeAsync("SELECT 1 AS unknown", cancellation);

			Assert.Equal(DataType.Int32, known.Result["unknown"].Type);

			var casts = await prober.ProbeAsync("SELECT $x::VARCHAR AS A, $x::INTEGER AS B", cancellation);

			Assert.Equal(DataType.String, casts.Result["A"].Type);
			Assert.Equal(DataType.Int32, casts.Result["B"].Type);

			var payment = "SELECT CAST($amount AS DECIMAL(16,4)) AS Total";
			var money = await prober.ProbeAsync(DataCommandMutability.None, payment, [new("amount", DataType.Decimal)], cancellation);

			Assert.Equal((byte)16, money.Parameters["amount"].Precision);
			Assert.Equal((byte)4, money.Parameters["amount"].Scale);

			Assert.Equal((byte)16, money.Result["Total"].Precision);
			Assert.Equal((byte)4, money.Result["Total"].Scale);

			var amount = mapping.Commands.Script(prober.Driver, payment, money);
			var total = await access.ExecuteScalarAsync(amount.QualifiedName, [new Parameter("amount", 12.3456m)], options, cancellation);

			Assert.Equal((byte)16, amount.Parameters["amount"].Precision);
			Assert.Equal((byte)4, amount.Parameters["amount"].Scale);
			Assert.Equal(12.3456m, total);

			var report = mapping.Commands.Add("Sales.Total").Script(prober.Driver, payment, new DataCommandParameter("amount", DataType.Decimal));
			var mapped = await access.Explorer.GetProcedureAsync(report.QualifiedName, cancellation);

			Assert.Null(mapped.Parameters["amount"].Precision);
			Assert.Null(mapped.Parameters["amount"].Scale);
			Assert.Equal((byte)16, mapped.Result["Total"].Precision);

			await Assert.ThrowsAsync<NotSupportedException>(async () => await prober.ProbeAsync("SELECT 1 AS X; SELECT 2 AS Y", cancellation));
			await Assert.ThrowsAsync<ArgumentException>(async () => await prober.ProbeAsync("SELECT 1 AS X, 2 AS x", cancellation));
			await Assert.ThrowsAsync<ArgumentException>(async () => await prober.ProbeAsync("SELECT 1 AS X", [hint], cancellation));
		}
		finally
		{
			DataEnvironment.Drivers.Remove(DuckDBDriver.Instance);
		}
	}
}
