using System;
using System.Reflection;
using System.Threading.Tasks;

using Microsoft.Data.SqlClient;

using Zongsoft.Data.Exploring;
using Zongsoft.Data.Features;

namespace Zongsoft.Data.MsSql.Tests;

public class ProberRegistrationTest
{
	[Fact]
	public void DriverRegistersProber() => Assert.NotNull(MsSqlDriver.Instance.Features.Get<IProberFeature>());

	[Theory]
	[InlineData(34, 16, null)]
	[InlineData(35, 16, null)]
	[InlineData(99, 16, null)]
	[InlineData(165, 16, 16)]
	[InlineData(167, 24, 24)]
	[InlineData(173, 8, 8)]
	[InlineData(175, 8, 8)]
	[InlineData(231, 48, 24)]
	[InlineData(239, 20, 10)]
	[InlineData(231, -1, null)]
	public void NativeLength(int id, int length, int? expected)
	{
		var feature = MsSqlDriver.Instance.Features.Get<IProberFeature>();
		var method = feature.GetType().GetMethod("GetLength", BindingFlags.NonPublic | BindingFlags.Static);
		var actual = (int?)method.Invoke(null, [id, (short)length]);

		Assert.Equal(expected, actual);
	}

	[Fact]
	public void OnlyIndeterminateResultsAreSuppressed()
	{
		var feature = MsSqlDriver.Instance.Features.Get<IProberFeature>();
		var method = feature.GetType().GetMethod("IsUnknownResult", BindingFlags.NonPublic | BindingFlags.Static, [typeof(int), typeof(bool)]);
		var unknown = method.CreateDelegate<Func<int, bool, bool>>();

		foreach(var code in new[] { 11509, 11512, 11513, 11514, 11515, 11518, 11519, 11520, 11523, 11524, 11525, 11526, 11527, 11528 })
			Assert.True(unknown(code, false));

		foreach(var code in new[] { -2, 102, 229, 11501, 11502, 11503, 11506, 11507, 11508, 11521, 11522, 11529 })
			Assert.False(unknown(code, false));

		foreach(var code in new[] { 3, 4, 5, 6, 7, 9, 10, 11, 12 })
			Assert.True(unknown(code, true));

		foreach(var code in new[] { 1, 2, 8, 13 })
			Assert.False(unknown(code, true));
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
		var prober = database.Accessor.Explorer.Probers[MsSqlDriver.NAME];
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

		var repeated = "SELECT CAST(@id AS int) AS Id, CAST(@id AS int) AS OtherId";
		var error = await Assert.ThrowsAsync<ArgumentException>(async () => await prober.ProbeAsync(repeated, cancellation));

		Assert.Equal("parameters", error.ParamName);
		Assert.Equal(11508, Assert.IsType<SqlException>(error.InnerException).Number);

		var declared = await prober.ProbeAsync(repeated, [parameter], cancellation);

		Assert.Same(parameter, Assert.Single(declared.Parameters));
		Assert.Equal(2, declared.Result.Count);

		await Assert.ThrowsAsync<SqlException>(async () => await prober.ProbeAsync("SELECT FROM", cancellation));
	}
}
