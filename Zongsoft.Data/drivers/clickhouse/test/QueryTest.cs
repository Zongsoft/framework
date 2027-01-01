using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.ClickHouse.Tests;

[Collection("Database")]
public class QueryTest(DatabaseFixture database)
{
	[Fact]
	public async Task NavigationAggregatesAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");

		var cancellation = TestContext.Current.CancellationToken;
		var prefix = $"Query_{Guid.NewGuid():N}_";
		await using var connection = ClickHouseDriver.Instance.CreateConnection(database.ConnectionSettings.Value);
		await connection.OpenAsync(cancellation);
		await using var command = connection.CreateCommand();

		try
		{
			await ExecuteAsync($"CREATE TABLE {prefix}Sales(TenantId Int32, Id Int32, StoreNo Nullable(Int32), Amount Int32, Enabled Int32) ENGINE = Memory", cancellation);
			await ExecuteAsync($"CREATE TABLE {prefix}Stores(Id Int32, Code String) ENGINE = Memory", cancellation);
			await ExecuteAsync($"CREATE TABLE {prefix}Lines(Tenant Int32, OwnerId Int32, Kind Int32, Price Nullable(Int32)) ENGINE = Memory", cancellation);
			await Zongsoft.Data.Tests.NavigationAggregateTest.VerifyAsync(database.ConnectionSettings, command, prefix);
			await this.VerifyFiltersAsync(prefix, cancellation);
		}
		finally
		{
			await ExecuteAsync($"DROP TABLE IF EXISTS {prefix}Sales, {prefix}Stores, {prefix}Lines", CancellationToken.None);
		}

		async Task ExecuteAsync(string sql, CancellationToken token)
		{
			command.CommandText = sql;
			await command.ExecuteNonQueryAsync(token);
		}
	}

	private async Task VerifyFiltersAsync(string prefix, CancellationToken cancellation)
	{
		var mapping = new Mapping();
		var sales = new DataEntity(null, "Sale") { Alias = $"{database.ConnectionSettings.Database}.{prefix}Sales" };
		sales.Property("TenantId", DataType.Int32).Property("Id", DataType.Int32).Property("Amount", DataType.Int32);
		sales.Properties.Simplex("StoreId", DataType.Int32, true).Alias = "StoreNo";
		sales.SetKey("TenantId", "Id");
		mapping.Entities.Add(sales);
		var stores = new DataEntity(null, "Store") { Alias = prefix + "Stores" };
		stores.Property("Id", DataType.Int32).Property("Code", DataType.String);
		stores.SetKey("Id");
		mapping.Entities.Add(stores);
		var lines = new DataEntity(null, "Line") { Alias = prefix + "Lines" };
		lines.Property("Tenant", DataType.Int32).Property("OwnerId", DataType.Int32);
		lines.Properties.Simplex("Kind", DataType.Int32, false).Sortable = true;
		mapping.Entities.Add(lines);

		var store = sales.Properties.Complex("Store", "Store");
		store.Multiplicity = DataAssociationMultiplicity.ZeroOrOne;
		store.Links = [new(store, "Id", "StoreId")];
		var details = sales.Properties.Complex("Lines", "Line");
		details.Multiplicity = DataAssociationMultiplicity.Many;
		details.Links = [new(details, "Tenant", "TenantId"), new(details, "OwnerId", "Id")];

		await using var accessor = new DataAccessorProvider().Create("Test", new DataAccessOptions([database.ConnectionSettings], mapping: mapping));
		var tenant = Condition.Equal("TenantId", 1);
		var filter = ConditionCollection.And(tenant, Condition.In("Id", 1, 2, 3), Condition.NotIn("Amount", 70, 80),
			Condition.Between("Amount", 20, 30), Condition.Like("Store.Code", "Al%"));
		Assert.True(await accessor.ExistsAsync("Line", Condition.Equal("Kind", 1), cancellation));
		Assert.True(await accessor.ExistsAsync("Sale", filter, cancellation));
		Assert.False(await accessor.ExistsAsync("Sale", filter & Condition.NotExists("Lines"), cancellation));
		Assert.Equal(1, await accessor.CountAsync("Sale", "*", filter & Condition.Exists("Lines", Condition.Equal("Kind", 2)), cancellation));
		Assert.Equal(25, await accessor.AggregateAsync<double>("Sale", DataAggregate.Median("Amount"), filter, cancellation));
		Assert.Equal(50, await accessor.AggregateAsync<double>("Sale", DataAggregate.Variance("Amount"), filter, cancellation));
		Assert.Equal(5, await accessor.AggregateAsync<double>("Sale", DataAggregate.DeviationPopulation("Amount"), filter, cancellation));
		Assert.Null(await accessor.AggregateAsync<double>("Sale", DataAggregate.Deviation("Amount"), tenant & Condition.Equal("Id", 1), cancellation));

		var records = await accessor.SelectAsync<Sale>("Sale", filter, "Id,Store{Code},Lines:1(~Kind)", Paging.Limit(2),
			[Sorting.Ascending("Id")], cancellation).ToArrayAsync(cancellation);
		Assert.Equal(2, records.Length);
		Assert.Equal("Alpha", records[0].Store.Code);
		Assert.Equal(2, Assert.Single(records[0].Lines).Kind);
		Assert.Equal(1, Assert.Single(records[1].Lines).Kind);

		var far = Paging.Page(100001, 50000);
		Assert.Empty(await accessor.SelectAsync<Sale>("Sale", filter, "Id", far, cancellation).ToArrayAsync(cancellation));
		Assert.Equal(2, far.Total);

		var missing = Condition.Equal("TenantId", 5) & Condition.Equal("Store.Code", null);
		var unmatched = await accessor.SelectAsync<Sale>("Sale", missing, "Id,Store{Code}", cancellation).ToArrayAsync(cancellation);
		Assert.Equal(5, unmatched.Length);
		Assert.All(unmatched, item => Assert.Null(item.Store));
	}

	[Fact]
	public async Task FunctionsAndParametersAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");

		var statement = new SelectStatement();
		var amount = statement.Parameters.Add("amount", DataType.Decimal);
		amount.Value = 123456789012345.123456m;
		var instant = statement.Parameters.Add("instant", DataType.DateTimeOffset);
		var timestamp = new DateTimeOffset(2024, 2, 29, 12, 34, 56, TimeSpan.FromHours(8)).AddTicks(1234567);
		instant.Value = timestamp;
		var enabled = statement.Parameters.Add("enabled", DataType.Boolean);
		enabled.Value = true;
		var text = Expression.Constant("中'文\\本");
		var date = MethodExpression.Function(Functions.Date, Expression.Constant("2024-02-29"));
		var members = statement.Select.Members;
		members.Add(amount);
		members.Add(MethodExpression.Function("toUnixTimestamp64Nano", instant));
		members.Add(enabled);
		members.Add(MethodExpression.Function(Functions.Length, text));
		members.Add(MethodExpression.Function(Functions.Substring, text, Expression.Constant(2), Expression.Constant(2)));
		members.Add(MethodExpression.Function(Functions.Stuff, text, Expression.Constant(2), Expression.Constant(3), Expression.Constant("国")));
		members.Add(MethodExpression.Function(Functions.IsNull, Expression.Constant(null)));
		members.Add(MethodExpression.Function(Functions.IsNull, Expression.Constant(null), Expression.Constant("missing")));
		members.Add(MethodExpression.Function(Functions.IsDate, date));
		members.Add(MethodExpression.Function(Functions.IsNumeric, Expression.Constant("invalid")));
		members.Add(MethodExpression.Function(Functions.Choose, Expression.Constant(2), Expression.Constant("a"), Expression.Constant("b")));
		members.Add(MethodExpression.Function(Functions.Year, date));
		members.Add(MethodExpression.Function(Functions.Day, date));
		members.Add(MethodExpression.Function(Functions.Guid));
		members.Add(MethodExpression.Function(Functions.Replicate, Expression.Constant("a"), Expression.Constant(3)));
		members.Add(new CastFunctionExpression(Expression.Constant(null), DataType.Int32));

		var cancellation = TestContext.Current.CancellationToken;
		await using var connection = ClickHouseDriver.Instance.CreateConnection(database.ConnectionSettings.Value);
		await connection.OpenAsync(cancellation);
		await using var command = ClickHouseDriver.Instance.CreateCommand(null, statement);
		command.Connection = connection;
		await using var reader = await command.ExecuteReaderAsync(cancellation);
		Assert.True(await reader.ReadAsync(cancellation));
		Assert.Equal(amount.Value, ClickHouseDriver.Instance.Getter.GetValue<decimal>(reader, 0));
		Assert.Equal((timestamp.UtcTicks - DateTime.UnixEpoch.Ticks) * 100, reader.GetInt64(1));
		Assert.True(ClickHouseDriver.Instance.Getter.GetValue<bool>(reader, 2));
		Assert.Equal(5, Convert.ToInt32(reader.GetValue(3)));
		Assert.Equal("'文", reader.GetString(4));
		Assert.Equal("中国本", reader.GetString(5));
		Assert.True(Convert.ToBoolean(reader.GetValue(6)));
		Assert.Equal("missing", reader.GetString(7));
		Assert.True(Convert.ToBoolean(reader.GetValue(8)));
		Assert.False(Convert.ToBoolean(reader.GetValue(9)));
		Assert.Equal("b", reader.GetString(10));
		Assert.Equal(2024, Convert.ToInt32(reader.GetValue(11)));
		Assert.Equal(29, Convert.ToInt32(reader.GetValue(12)));
		Assert.NotEqual(Guid.Empty, reader.GetGuid(13));
		Assert.Equal("aaa", reader.GetString(14));
		Assert.True(reader.IsDBNull(15));
	}

	[Fact]
	public async Task LargeFilterAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");

		var cancellation = TestContext.Current.CancellationToken;
		var value = new string('测', 10000) + "\\'\n";
		var statement = new SelectStatement();
		var parameter = statement.Parameters.Add("filter", DataType.String);
		parameter.Value = value;
		statement.Select.Members.Add(parameter);
		await using var connection = ClickHouseDriver.Instance.CreateConnection(database.ConnectionSettings.Value);
		await connection.OpenAsync(cancellation);
		await using var command = ClickHouseDriver.Instance.CreateCommand(null, statement);
		command.Connection = connection;
		Assert.DoesNotContain(value, command.CommandText);
		Assert.Equal(value, await command.ExecuteScalarAsync(cancellation));
	}

	[Fact]
	public async Task NamedReportAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");

		var command = new DataCommand(null, $"Report_{Guid.NewGuid():N}");
		command.Parameters.Add("cities", DataType.Get("string[]"));
		command.Parameters.Add("minimum", DataType.Decimal);
		command.Scriptor.SetScript(ClickHouseDriver.NAME, """
			SELECT City, count() AS Quantity, sum(Amount) AS Revenue, groupArray(City) AS Cities,
				row_number() OVER (ORDER BY sum(Amount) DESC) AS Ranking
			FROM values('City String, Amount Decimal(18,4)', ('A', 3.1415), ('B', 1.5000), ('A', 4), ('C', 15))
			WHERE City IN {cities:Array(String)} AND Amount >= {minimum:Decimal(18,4)}
			GROUP BY City ORDER BY Ranking
			""");

		var mapping = new Mapping();
		mapping.Commands.Add(command);
		await using var accessor = new DataAccessorProvider().Create("Test", new DataAccessOptions([database.ConnectionSettings], mapping: mapping));
		var cancellation = TestContext.Current.CancellationToken;
		Parameter[] parameters = [new("cities", new[] { "A", "B" }), new("minimum", 1.5000m)];
		var rows = await accessor.ExecuteAsync<RevenueRow>(command.Name, parameters, new DataExecuteOptions { Strict = true }, cancellation).ToArrayAsync(cancellation);
		Assert.Equal(2, rows.Length);
		Assert.Equal("A", rows[0].City);
		Assert.Equal(2, rows[0].Quantity);
		Assert.Equal(7.1415m, rows[0].Revenue);
		Assert.Equal(["A", "A"], rows[0].Cities);
		Assert.Equal(1, rows[0].Ranking);
		Assert.Equal("B", rows[1].City);
		Assert.Equal(1.5m, rows[1].Revenue);
		Assert.Equal(2, rows[1].Ranking);

		var counts = new DataCommand(null, $"Count_{Guid.NewGuid():N}");
		counts.Scriptor.SetScript(ClickHouseDriver.NAME, "SELECT count() FROM numbers(5)");
		mapping.Commands.Add(counts);
		Assert.Equal(5L, await accessor.ExecuteAsync<long>(counts.Name, cancellation).SingleAsync(cancellation));

		var oversized = new DataCommand(null, $"Overflow_{Guid.NewGuid():N}");
		oversized.Scriptor.SetScript(ClickHouseDriver.NAME, "SELECT toUInt64(2147483648)");
		mapping.Commands.Add(oversized);
		await Assert.ThrowsAsync<OverflowException>(() => accessor.ExecuteAsync<int>(oversized.Name, cancellation).SingleAsync(cancellation).AsTask());
	}

	public sealed class Sale
	{
		public int Id { get; set; }
		public Store Store { get; set; }
		public Line[] Lines { get; set; }
	}

	public sealed class Store
	{
		public int Id { get; set; }
		public string Code { get; set; }
	}

	public sealed class Line
	{
		public int Kind { get; set; }
	}

	public sealed class RevenueRow
	{
		public string City { get; set; }
		public string[] Cities { get; set; }
		public int Quantity { get; set; }
		public decimal Revenue { get; set; }
		public long Ranking { get; set; }
	}
}
