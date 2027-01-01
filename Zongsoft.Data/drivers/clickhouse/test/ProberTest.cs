using System;
using System.Threading.Tasks;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.ClickHouse.Tests;

[CollectionDefinition(nameof(ProberTest), DisableParallelization = true)]
[Collection(nameof(ProberTest))]
public class ProberTest
{
	[Fact]
	public async Task BindTypedParametersAsync()
	{
		DataEnvironment.Drivers.Add(ClickHouseDriver.Instance);

		try
		{
			var cancellation = TestContext.Current.CancellationToken;
			var settings = Configuration.ClickHouseConnectionSettingsDriver.Instance.GetSettings("Probe", "Database=Probe");
			var mapping = new Mapping();
			await using var access = new DataAccessor(settings.Name, new DataAccessOptions([settings], mapping: mapping));
			var prober = Assert.Single(access.Explorer.Probers);
			var script = "SELECT {store:Int32}, {code:FixedString(4)}, {store:Int32}";
			var procedure = await prober.ProbeAsync(DataCommandMutability.None, script,
				[new("store", DataType.Int32), new("code", DataType.String) { Length = 4 }], cancellation);
			var command = mapping.Commands.Script(prober.Driver, script, procedure);

			Assert.Null(procedure.Result);
			Assert.Empty((await prober.ProbeAsync(script, cancellation)).Parameters);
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
