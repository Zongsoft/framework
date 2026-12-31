using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Exploring;
using Zongsoft.Data.Features;

namespace Zongsoft.Data.PostgreSql.Tests;

public class ProberRegistrationTest
{
	[Fact]
	public void DriverRegistersProber() => Assert.NotNull(PostgreSqlDriver.Instance.Features.Get<IProberFeature>());

	[Fact]
	public void NamedParameters()
	{
		var feature = PostgreSqlDriver.Instance.Features.Get<IProberFeature>();
		var method = feature.GetType().GetMethod("GetParameters", BindingFlags.NonPublic | BindingFlags.Static);
		var scan = method.CreateDelegate<Func<string, IReadOnlyList<Procedure.Parameter>, CancellationToken, IReadOnlyList<Procedure.Parameter>>>();
		var cancellation = TestContext.Current.CancellationToken;
		var script = """
			SELECT @store.id, :sales.amount, total$usd, payload @? '$.x', x <@ valueset,
				x[1:3], x[@index], @x::int, :ID, @id, $s$ :ignore $s$, $$ @ignore $$,
				payload @> '{}', payload @@ '$.x', @x /* a /* :ignore */ @ignore */
			FROM t
			""";
		var store = new Procedure.Parameter("Store", DataType.Int32) { Alias = ":store.id" };
		var parameters = scan(script, [store], cancellation);

		Assert.Equal(5, parameters.Count);
		Assert.Same(store, parameters[0]);
		Assert.Equal("sales.amount", parameters[1].Name);
		Assert.Equal("index", parameters[2].Name);
		Assert.Equal("x", parameters[3].Name);
		Assert.Equal("ID", parameters[4].Name);

		Assert.Single(scan("SELECT @id, @ID", [], cancellation));
		Assert.Empty(scan("SELECT x[1:3] FROM t", [], cancellation));
		Assert.Throws<NotSupportedException>(() => scan("SELECT $1", [], cancellation));
	}

	[Fact]
	public void NativeTypeTakesPrecedence()
	{
		var feature = PostgreSqlDriver.Instance.Features.Get<IProberFeature>();
		var method = feature.GetType().GetMethod("GetType", BindingFlags.NonPublic | BindingFlags.Static, [typeof(string), typeof(Type)]);
		var resolve = method.CreateDelegate<Func<string, Type, DataType>>();

		Assert.Equal(DataType.Binary, resolve("bytea", typeof(byte[])));
		Assert.Equal(DataType.Json, resolve("json", typeof(string)));
		Assert.Equal(DataType.Json, resolve("jsonb", null));
		Assert.Equal(DataType.DateTimeOffset, resolve("timestamptz", typeof(DateTime)));
		Assert.Equal(DataType.Get("Json[]"), resolve("_jsonb", typeof(string[])));
		Assert.Equal(DataType.Get("Int32[]"), resolve("_int4", null));
		Assert.Equal(DataType.Int32, resolve("custom", typeof(int)));
		Assert.Equal(DataType.Object, resolve("custom", null));
	}
}

[Collection("Database")]
public class ProberTest(DatabaseFixture database)
{
	[Fact]
	public async Task DescribeWithoutEvaluatingExpressionsAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var cancellation = TestContext.Current.CancellationToken;
		var prober = database.Accessor.Explorer.Probers[PostgreSqlDriver.NAME];
		var parameter = new Procedure.Parameter("Store", DataType.Int32) { Alias = "id" };
		var script = "SELECT @id AS StoreId, CAST(1 AS decimal(16,2)) AS Total, 1 / 0 AS Broken";
		var operation = await prober.ProbeAsync(script, [parameter], cancellation);
		Assert.Equal("Store", Assert.Single(operation.Parameters).Name);
		Assert.Equal(3, operation.Result.Count);
		Assert.Equal(DataType.Int32, operation.Result["StoreId"].Type);
		Assert.Equal(DataType.Decimal, operation.Result["Total"].Type);
		Assert.Equal((byte)16, operation.Result["Total"].Precision);
		Assert.Equal((byte)2, operation.Result["Total"].Scale);

		var unknown = await prober.ProbeAsync("SELECT CAST(@amount AS int) AS Amount", cancellation);
		Assert.Equal("amount", Assert.Single(unknown.Parameters).Name);
		Assert.Equal(DataType.Int32, Assert.Single(unknown.Result).Type);

		var typed = await prober.ProbeAsync("SELECT NULL::bytea AS Content, NULL::jsonb AS Payload, NULL::timestamptz AS Stamp, NULL::int[] AS Ids", cancellation);

		Assert.Equal(DataType.Binary, typed.Result["Content"].Type);
		Assert.Equal(DataType.Json, typed.Result["Payload"].Type);
		Assert.Equal(DataType.DateTimeOffset, typed.Result["Stamp"].Type);
		Assert.Equal(DataType.Get("Int32[]"), typed.Result["Ids"].Type);
	}
}
