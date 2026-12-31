using System;
using System.Threading.Tasks;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;

namespace Zongsoft.Data.TDengine.Tests;

public class ProberTest
{
	[Fact]
	public async Task ParametersOnlyAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var feature = TDengineDriver.Instance.Features.Get<IProberFeature>();
		var source = new DataSource("Probe", "Unused", TDengineDriver.NAME);
		var operation = await feature.ProbeAsync(source, null, "SELECT ? AS Store, '?' AS Label -- ?", [], cancellation);
		var parameter = Assert.Single(operation.Parameters);
		Assert.Equal("p1", parameter.Name);
		Assert.Equal(DataType.Object, parameter.Type);
		Assert.Null(operation.Result);
		await Assert.ThrowsAsync<ArgumentException>(async () => await feature.ProbeAsync(source, null, "SELECT ?bad", [], cancellation));
	}
}
