namespace Zongsoft.Data.DuckDB.Tests;

[Collection("Database")]
public class TemporalTest(DatabaseFixture database) : Zongsoft.Data.Tests.TemporalTestBase(
	database.Accessor, DuckDBDriver.Instance, database.ConnectionSettings.Value, "TIME", Global.IsTestingEnabled)
{
}
