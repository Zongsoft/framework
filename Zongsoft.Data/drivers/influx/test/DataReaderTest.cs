using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using InfluxDB3.Client.Write;

namespace Zongsoft.Data.Influx.Tests;

public class DataReaderTest
{
	[Fact]
	public async Task SingleResultHonorsCancellationAndDisposal()
	{
		var reader = new Common.InfluxDataReader(AsyncEnumerable.Empty<PointDataValues>());

		await using(reader)
		{
			Assert.False(await reader.ReadAsync(TestContext.Current.CancellationToken));
			Assert.False(await reader.NextResultAsync(TestContext.Current.CancellationToken));
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.NextResultAsync(new CancellationToken(true)));
		}

		await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.NextResultAsync(TestContext.Current.CancellationToken));
	}
}
