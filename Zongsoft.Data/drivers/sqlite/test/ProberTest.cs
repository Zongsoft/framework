using System;
using System.Threading.Tasks;

using Microsoft.Data.Sqlite;

using Zongsoft.Data.Exploring;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.SQLite.Tests;

[CollectionDefinition(nameof(ProberTest), DisableParallelization = true)]
[Collection(nameof(ProberTest))]
public class ProberTest
{
	[Fact]
	public async Task DeclaredFieldsAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var settings = new SqliteConnectionStringBuilder
		{
			DataSource = Guid.NewGuid().ToString("N"),
			Mode = SqliteOpenMode.Memory,
			Cache = SqliteCacheMode.Shared,
			Pooling = false,
		};
		await using var connection = new SqliteConnection(settings.ConnectionString);
		await connection.OpenAsync(cancellation);
		await using var command = connection.CreateCommand();
		command.CommandText = """
			CREATE TABLE Report(
				Name NVARCHAR(30), Total DECIMAL(18,4), Stamp TIME, Active TINYINT(1),
				Code NCHAR(6), Content VARBINARY(40), Fingerprint BINARY(16),
				A UNSIGNED TINYINT, B UNSIGNED SMALLINT, C UNSIGNED INT, D UNSIGNED BIGINT)
			""";
		await command.ExecuteNonQueryAsync(cancellation);
		DataEnvironment.Drivers.Add(SQLiteDriver.Instance);

		try
		{
			var source = new Common.DataSource("Probe", settings.ConnectionString, SQLiteDriver.NAME);
			var feature = SQLiteDriver.Instance.Features.Get<Features.IProberFeature>();
			var probe = await feature.ProbeAsync(source, null, "SELECT *, 1 AS X FROM Report", [], cancellation);
			var fields = probe.Result;

			Assert.Equal(DataType.String, fields["Name"].Type);
			Assert.Equal(30, fields["Name"].Length);

			Assert.Equal(DataType.Decimal, fields["Total"].Type);
			Assert.Equal((byte)18, fields["Total"].Precision);
			Assert.Equal((byte)4, fields["Total"].Scale);

			Assert.Equal(DataType.Time, fields["Stamp"].Type);
			Assert.Equal(DataType.Boolean, fields["Active"].Type);
			Assert.Equal(DataType.StringFixedLength, fields["Code"].Type);
			Assert.Equal(6, fields["Code"].Length);

			Assert.Equal(DataType.Binary, fields["Content"].Type);
			Assert.Equal(40, fields["Content"].Length);
			Assert.Equal(DataType.Binary, fields["Fingerprint"].Type);
			Assert.Equal(16, fields["Fingerprint"].Length);

			Assert.Equal(DataType.Byte, fields["A"].Type);
			Assert.Equal(DataType.UInt16, fields["B"].Type);
			Assert.Equal(DataType.UInt32, fields["C"].Type);
			Assert.Equal(DataType.UInt64, fields["D"].Type);
			Assert.Equal(DataType.Object, fields["X"].Type);
		}
		finally
		{
			DataEnvironment.Drivers.Remove(SQLiteDriver.Instance);
		}
	}

	[Fact]
	public async Task PrepareWithoutExecutingAsync()
	{
		DataEnvironment.Drivers.Add(SQLiteDriver.Instance);

		try
		{
			var cancellation = TestContext.Current.CancellationToken;
			var settings = Configuration.SQLiteConnectionSettingsDriver.Instance.GetSettings("Probe", "DataSource=:memory:");
			var mapping = new Mapping();
			var secondary = Configuration.SQLiteConnectionSettingsDriver.Instance.GetSettings("Probe#2", "DataSource=:memory:");
			await using var access = new DataAccessor("Probe", new DataAccessOptions([settings, secondary], mapping: mapping));
			var prober = Assert.Single(access.Explorer.Probers);
			Assert.Equal(SQLiteDriver.NAME, prober.Driver);
			Assert.Same(prober, access.Explorer.Probers["sqlite"]);

			var script = "SELECT @id AS Id, abs(-9223372036854775808) AS Broken, '@ignore' AS Label";
			var operation = await prober.ProbeAsync(script, cancellation);
			Assert.Null(operation.Name);
			Assert.Null(operation.Mutability);
			var declared = await prober.ProbeAsync(DataCommandMutability.None, script, cancellation: cancellation);
			Assert.Equal(DataCommandMutability.None, declared.Mutability);
			Assert.Equal("id", Assert.Single(operation.Parameters).Name);
			Assert.Equal(3, operation.Result.Count);
			Assert.Same(operation.Result[0], operation.Result["id"]);
			Assert.Equal("Broken", operation.Result[1].Name);
			Assert.Equal(DataType.Object, operation.Result[0].Type);

			var hint = new Procedure.Parameter("Store", DataType.Int32) { Alias = "id", DefaultValue = null };
			var described = await prober.ProbeAsync(script, [hint], cancellation);
			Assert.Same(hint, Assert.Single(described.Parameters));
			var command = mapping.Commands.Script(prober.Driver, script, described.Parameters);
			Assert.Equal("id", command.Parameters["Store"].Alias);
			Assert.True(command.Parameters["Store"].HasDefaultValue);
			Assert.True(command.IsAnonymous);
			Assert.Null(await access.Explorer.GetProcedureAsync(command.Name, cancellation));

			var query = "SELECT @id AS StoreId";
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
			var registered = mapping.Commands.Script(prober.Driver, query, daily);
			var scalar = await access.ExecuteScalarAsync(registered.QualifiedName, [new Parameter("Store", 42)], options, cancellation);
			Assert.Equal(42, Convert.ToInt32(scalar));

			await Assert.ThrowsAsync<ArgumentException>(async () => await prober.ProbeAsync("SELECT @id AS LeftId, :id AS RightId", cancellation));
			await Assert.ThrowsAsync<NotSupportedException>(async () => await prober.ProbeAsync("PRAGMA user_version = 5", cancellation));
			await Assert.ThrowsAsync<NotSupportedException>(async () => await prober.ProbeAsync("/* empty */", cancellation));
			await Assert.ThrowsAsync<NotSupportedException>(async () => await prober.ProbeAsync("SELECT 1; SELECT 2", cancellation));
			await Assert.ThrowsAsync<NotSupportedException>(async () => await prober.ProbeAsync("SELECT 1; -- x\n SELECT 2;", cancellation));
			await Assert.ThrowsAsync<NotSupportedException>(async () => await prober.ProbeAsync("CREATE TABLE Scratch(Id INTEGER)", cancellation));
			var report = "/* report */ SELECT @store AS StoreId; -- end";
			var store = new Procedure.Parameter("Store", DataType.Int32)
			{
				Title = "Store",
				Description = "Store identifier",
				Length = 4,
				Precision = 10,
				Scale = 0,
				Nullable = false,
				DefaultValue = null,
			};
			var resolved = await prober.ProbeAsync(DataCommandMutability.None, report, [store], cancellation);
			var parameter = Assert.Single(resolved.Parameters);

			Assert.Equal("Store", parameter.Name);
			Assert.Equal("@store", parameter.Alias);
			Assert.Equal(store.Title, parameter.Title);
			Assert.Equal(store.Description, parameter.Description);
			Assert.Equal(store.Direction, parameter.Direction);
			Assert.Equal(store.Type, parameter.Type);
			Assert.Equal(store.Length, parameter.Length);
			Assert.Equal(store.Precision, parameter.Precision);
			Assert.Equal(store.Scale, parameter.Scale);
			Assert.False(parameter.Nullable);
			Assert.True(parameter.HasDefaultValue);
			Assert.Null(parameter.DefaultValue);

			var bound = mapping.Commands.Script(prober.Driver, report, resolved);
			var value = await access.ExecuteScalarAsync(bound.QualifiedName, [new Parameter("Store", 57)], options, cancellation);

			Assert.Equal(57, Convert.ToInt32(value));

			var missing = mapping.Commands.Add("Sales.Missing").Script(prober.Driver, report, new DataCommandParameter("Store", DataType.Int32));

			await Assert.ThrowsAsync<ArgumentException>(async () => await access.Explorer.GetProcedureAsync(missing.QualifiedName, cancellation));
			Assert.Null(missing.Parameters["Store"].Alias);

			foreach(var alias in new[] { "store", "@store" })
			{
				var mapped = mapping.Commands.Add(alias == "store" ? "Sales.Short" : "Sales.Full")
					.Script(prober.Driver, report, new DataCommandParameter("Store", DataType.Int32) { Alias = alias });
				var description = await access.Explorer.GetProcedureAsync(mapped.QualifiedName, cancellation);
				var result = await access.ExecuteScalarAsync(mapped.QualifiedName, [new Parameter("Store", 64)], options, cancellation);

				Assert.Equal(alias, description.Parameters["Store"].Alias);
				Assert.Equal(64, Convert.ToInt32(result));
			}

			var wrong = new Procedure.Parameter("Store", DataType.Int32) { Alias = ":store" };

			await Assert.ThrowsAsync<ArgumentException>(async () => await prober.ProbeAsync(report, [wrong], cancellation));
			await Assert.ThrowsAsync<ArgumentException>(async () => await prober.ProbeAsync("SELECT ? AS Id", cancellation));
			await Assert.ThrowsAsync<ArgumentException>(async () => await prober.ProbeAsync("SELECT ?1 AS Id", cancellation));
			await Assert.ThrowsAsync<NotSupportedException>(async () => await prober.ProbeAsync("-- pre\n PRAGMA user_version = 5", cancellation));
			await Assert.ThrowsAsync<NotSupportedException>(async () => await prober.ProbeAsync("SELECT 1; /* next */ PRAGMA user_version = 5", cancellation));
			await Assert.ThrowsAsync<NotSupportedException>(async () => await prober.ProbeAsync("SELECT 1 AS X; SELECT 2 AS Y", cancellation));
			await Assert.ThrowsAsync<ArgumentException>(async () => await prober.ProbeAsync("SELECT 1 AS X, 2 AS x", cancellation));
			await Assert.ThrowsAsync<ArgumentException>(async () => await prober.ProbeAsync("SELECT 1 AS X", [hint], cancellation));
		}
		finally
		{
			DataEnvironment.Drivers.Remove(SQLiteDriver.Instance);
		}
	}
}
