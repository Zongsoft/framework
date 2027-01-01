using System;
using System.Reflection;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Exploring;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Influx.Tests;

[CollectionDefinition(nameof(ProberTest), DisableParallelization = true)]
[Collection(nameof(ProberTest))]
public class ProberTest
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task BindPhysicalNameAsync(bool strict)
	{
		DataEnvironment.Drivers.Add(InfluxDriver.Instance);

		try
		{
			var cancellation = TestContext.Current.CancellationToken;
			var settings = Configuration.InfluxConnectionSettingsDriver.Instance.GetSettings("Probe", "Database=Probe");
			var mapping = new Mapping();
			await using var access = new DataAccessor(settings.Name, new DataAccessOptions([settings], mapping: mapping));
			var prober = Assert.Single(access.Explorer.Probers);
			var script = "SELECT * FROM sales WHERE x=$store OR y=$store";
			var hint = new Procedure.Parameter("Store", DataType.Int32) { Alias = "store" };
			var procedure = await prober.ProbeAsync(DataCommandMutability.None, script, [hint], cancellation);
			var parameter = Assert.Single(procedure.Parameters);

			Assert.Null(procedure.Result);
			Assert.Same(hint, parameter);
			Assert.Equal("Store", parameter.Name);
			Assert.Equal("store", parameter.Alias);
			Assert.False(parameter.HasDefaultValue);

			var command = mapping.Commands.Script(prober.Driver, script, procedure);
			using var context = new DataExecuteContext(access, command.QualifiedName, true, typeof(int),
				[new Parameter("Store", 42)], new DataExecuteOptions { Strict = strict });
			await using var session = context.Session;
			await using var iterator = new InfluxExecutionStatementBuilder().BuildAsync(context, cancellation).GetAsyncEnumerator(cancellation);

			Assert.True(await iterator.MoveNextAsync());

			await using var native = InfluxDriver.Instance.CreateCommand(context, iterator.Current);
			var method = native.GetType().GetMethod("GetParameters", BindingFlags.Instance | BindingFlags.NonPublic);
			var dictionary = Assert.IsType<Dictionary<string, object>>(method.Invoke(native, null));

			Assert.Equal("store", Assert.Single(dictionary).Key);
			Assert.Equal(42, Convert.ToInt32(dictionary["store"]));
		}
		finally
		{
			DataEnvironment.Drivers.Remove(InfluxDriver.Instance);
		}
	}
}
