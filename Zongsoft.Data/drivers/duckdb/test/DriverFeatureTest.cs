using System.Threading.Tasks;

namespace Zongsoft.Data.DuckDB.Tests;

public class DriverFeatureTest() : Zongsoft.Data.Tests.DriverFeatureTestBase(DuckDBDriver.Instance, false, false)
{
	[Fact]
	public Task DateAndTimeRoundTripAsync() => this.ReadDateAndTimeAsync();
}
