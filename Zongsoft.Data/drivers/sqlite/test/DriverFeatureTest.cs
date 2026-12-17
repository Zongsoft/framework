using System.Threading.Tasks;

namespace Zongsoft.Data.SQLite.Tests;

public class DriverFeatureTest() : Zongsoft.Data.Tests.DriverFeatureTestBase(SQLiteDriver.Instance, false, false)
{
	[Fact]
	public Task DateAndTimeRoundTripAsync() => this.ReadDateAndTimeAsync();
}
