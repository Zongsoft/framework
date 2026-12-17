using System;

namespace Zongsoft.Data.ClickHouse.Tests;

[Collection("Database")]
public class TemporalTest(DatabaseFixture database) : Zongsoft.Data.Tests.TemporalTestBase(
	database.Accessor, ClickHouseDriver.Instance, database.ConnectionSettings?.Value, "Time", Global.IsTestingEnabled)
{
	protected override TimeOnly Clock => new(23, 59, 59);
	protected override string GetTableDefinition(string id, string day, string time) =>
		$"({id} Int32, {day} Nullable(Date), {time} Nullable(Time)) ENGINE = Memory";
}
