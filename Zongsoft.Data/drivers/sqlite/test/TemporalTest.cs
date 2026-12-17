namespace Zongsoft.Data.SQLite.Tests;

[Collection("Database")]
public class TemporalTest(DatabaseFixture database) : Zongsoft.Data.Tests.TemporalTestBase(
	database.Accessor, SQLiteDriver.Instance, database.ConnectionSettings.Value, "TIME", Global.IsTestingEnabled)
{
}
