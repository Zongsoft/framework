using System;

namespace Zongsoft.Data.MsSql.Tests;

[Collection("Database")]
public class TemporalTest(DatabaseFixture database) : Zongsoft.Data.Tests.TemporalTestBase(
	database.Accessor, MsSqlDriver.Instance, database.ConnectionSettings.Value, "TIME(7)", Global.IsTestingEnabled)
{
	protected override TimeOnly Clock => new TimeOnly(23, 59, 59).Add(TimeSpan.FromTicks(1234567));
}
