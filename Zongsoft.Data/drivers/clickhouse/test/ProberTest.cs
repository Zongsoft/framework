using System;
using System.Threading.Tasks;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Exploring;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.ClickHouse.Tests;

[CollectionDefinition(nameof(ProberTest), DisableParallelization = true)]
[Collection(nameof(ProberTest))]
public class ProberTest
{
	[Fact]
	public async Task ParametersOnlyAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var feature = ClickHouseDriver.Instance.Features.Get<IProberFeature>();
		var source = new DataSource("Probe", "Unused", ClickHouseDriver.NAME);
		var operation = await feature.ProbeAsync(source, null, "SELECT {store:Nullable(Int32)}, '{ignore:Date}'", [], cancellation);
		var parameter = Assert.Single(operation.Parameters);
		Assert.Equal("store", parameter.Name);
		Assert.Equal(DataType.Int32, parameter.Type);
		Assert.Null(operation.Result);
		await Assert.ThrowsAsync<ArgumentException>(async () => await feature.ProbeAsync(source, null, "SELECT {bad}", [], cancellation));
	}

	[Fact]
	public async Task TypedParametersAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var feature = ClickHouseDriver.Instance.Features.Get<IProberFeature>();
		var source = new DataSource("Probe", "Unused", ClickHouseDriver.NAME);
		var script = """
			SELECT {x:Nullable(Decimal(16,2))}, {code:FixedString(8)}, {value:Tuple(Int32, String)},
				{x:Nullable(Decimal(16, 2))}, {price:Decimal64(0)}, $text${ignored:UInt8}$text$
				# {ignore:Int32}
				#!{ignore:Date}
				/* a /* {ignore:UUID} */ {ignore:UInt32} */
			""";
		var operation = await feature.ProbeAsync(source, null, script, [], cancellation);

		Assert.Equal(4, operation.Parameters.Count);
		Assert.Null(operation.Result);

		var amount = operation.Parameters[0];

		Assert.Equal("x", amount.Name);
		Assert.True(amount.Nullable);
		Assert.Equal(DataType.Decimal, amount.Type);
		Assert.Equal((byte)16, amount.Precision);
		Assert.Equal((byte)2, amount.Scale);

		Assert.Equal(8, operation.Parameters["code"].Length);
		Assert.False(operation.Parameters["code"].Nullable);
		Assert.Equal(DataType.Object, operation.Parameters["value"].Type);

		Assert.Equal((byte)18, operation.Parameters["price"].Precision);
		Assert.Equal((byte)0, operation.Parameters["price"].Scale);
	}

	[Theory]
	[InlineData("{x:String}, {x:Nullable(String)}")]
	[InlineData("{x:Decimal(16,2)}, {x:Decimal(9,4)}")]
	[InlineData("{x:UInt32}, {x:String}")]
	[InlineData("{x:Enum8('A B'=1)}, {x:Enum8('AB'=1)}")]
	[InlineData("{x: }")]
	[InlineData("{x:Nullable()}")]
	[InlineData("{x:Nullable(Int32}")]
	[InlineData("{x:Identifier}")]
	[InlineData("{x:Decimal(3,5)}")]
	[InlineData("{x:Decimal(16,2)}, {x:Decimal(1 6,2)}")]
	[InlineData("{x:FixedString(0)}")]
	public async Task InvalidOrConflictingTypesAsync(string expression)
	{
		var cancellation = TestContext.Current.CancellationToken;
		var feature = ClickHouseDriver.Instance.Features.Get<IProberFeature>();
		var source = new DataSource("Probe", "Unused", ClickHouseDriver.NAME);
		var script = "SELECT " + expression;

		await Assert.ThrowsAsync<ArgumentException>(async () => await feature.ProbeAsync(source, null, script, [], cancellation));
		await Assert.ThrowsAsync<ArgumentException>(async () => await feature.ProbeAsync(source, null, script, [new("x", DataType.String)], cancellation));
	}

	[Fact]
	public async Task DeclaredParametersKeepExplicitMetadataAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var feature = ClickHouseDriver.Instance.Features.Get<IProberFeature>();
		var source = new DataSource("Probe", "Unused", ClickHouseDriver.NAME);
		var amount = new Procedure.Parameter("Total", DataType.Decimal, System.Data.ParameterDirection.InputOutput)
		{
			Alias = "amount",
			Title = "Amount",
			Description = "Daily total",
			Scale = 0,
			Nullable = false,
			DefaultValue = null,
		};
		var code = new Procedure.Parameter("Code", DataType.Object) { Length = 0 };
		var other = new Procedure.Parameter("other", DataType.Int32);
		var script = "SELECT {amount:Nullable(Decimal(16,4))}, {code:FixedString(4)}, {other:Nullable(Decimal(12,2))}";

		var operation = await feature.ProbeAsync(source, null, script, [other, code, amount], cancellation);
		var resolved = operation.Parameters[0];

		Assert.Equal(amount.Name, resolved.Name);
		Assert.Equal(amount.Alias, resolved.Alias);
		Assert.Equal(amount.Direction, resolved.Direction);
		Assert.Equal(amount.Title, resolved.Title);
		Assert.Equal(amount.Description, resolved.Description);
		Assert.Equal((byte)16, resolved.Precision);
		Assert.Equal((byte)0, resolved.Scale);
		Assert.False(resolved.Nullable);
		Assert.True(resolved.HasDefaultValue);
		Assert.Null(resolved.DefaultValue);

		Assert.Equal(DataType.String, operation.Parameters[1].Type);
		Assert.Equal("code", operation.Parameters[1].Alias);
		Assert.Equal(0, operation.Parameters[1].Length);
		Assert.False(operation.Parameters[1].HasDefaultValue);
		Assert.False(operation.Parameters[1].Nullable);
		Assert.Same(other, operation.Parameters[2]);

		var inferred = await feature.ProbeAsync(source, null, script, [new("amount", DataType.Decimal)], cancellation);

		Assert.Equal((byte)16, inferred.Parameters[0].Precision);
		Assert.Equal((byte)4, inferred.Parameters[0].Scale);
		Assert.True(inferred.Parameters[0].Nullable);
		Assert.False(inferred.Parameters[0].HasDefaultValue);
	}

	[Fact]
	public async Task BindTypedParametersAsync()
	{
		DataEnvironment.Drivers.Add(ClickHouseDriver.Instance);

		try
		{
			var cancellation = TestContext.Current.CancellationToken;
			var settings = Configuration.ClickHouseConnectionSettingsDriver.Instance.GetSettings("Probe", "Database=Probe");
			var mapping = new Mapping();
			await using var access = new DataAccess(settings.Name, new DataAccessOptions([settings], mapping: mapping));
			var prober = Assert.Single(access.Explorer.Probers);
			var script = "SELECT {store:Int32}, {code:FixedString(4)}, {store:Int32}";
			var procedure = await prober.ProbeAsync(DataCommandMutability.None, script, [new("code", DataType.String)], cancellation);
			var command = mapping.Commands.Script(prober.Driver, script, procedure);

			Assert.Equal(4, procedure.Parameters["code"].Length);
			Assert.Equal(4, command.Parameters["code"].Length);
			Assert.False(command.Parameters["code"].HasDefaultValue);

			using(var invalid = new DataExecuteContext(access, command.QualifiedName, true, typeof(int),
				[new Parameter("code", "ABCDE"), new Parameter("store", 37)], new DataExecuteOptions { Strict = true }))
			{
				await using var lease = invalid.Session;
				await using var statements = new ClickHouseExecutionStatementBuilder().BuildAsync(invalid, cancellation).GetAsyncEnumerator(cancellation);

				await Assert.ThrowsAsync<ArgumentOutOfRangeException>("code", async () => await statements.MoveNextAsync());
			}

			using var context = new DataExecuteContext(access, command.QualifiedName, true, typeof(int),
				[new Parameter("code", "ABCD"), new Parameter("store", 37)], new DataExecuteOptions { Strict = true });
			await using var session = context.Session;
			await using var iterator = new ClickHouseExecutionStatementBuilder().BuildAsync(context, cancellation).GetAsyncEnumerator(cancellation);

			Assert.True(await iterator.MoveNextAsync());

			await using var native = ClickHouseDriver.Instance.CreateCommand(context, iterator.Current);

			Assert.Equal(2, native.Parameters.Count);
			Assert.Equal("store", native.Parameters[0].ParameterName);
			Assert.Equal(37, native.Parameters[0].Value);

			Assert.Equal("code", native.Parameters[1].ParameterName);
			Assert.Equal("ABCD", native.Parameters[1].Value);
		}
		finally
		{
			DataEnvironment.Drivers.Remove(ClickHouseDriver.Instance);
		}
	}
}
