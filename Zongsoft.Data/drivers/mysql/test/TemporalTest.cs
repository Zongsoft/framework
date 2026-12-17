using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Zongsoft.Data.MySql.Tests;

[Collection("Database")]
public class TemporalTest(DatabaseFixture database) : Zongsoft.Data.Tests.TemporalTestBase(
	database.Accessor, MySqlDriver.Instance, database.ConnectionSettings.Value, "TIME(6)", Global.IsTestingEnabled)
{
	protected override TimeOnly ImportClock => base.Clock.Add(TimeSpan.FromTicks(7));

	[Theory]
	[InlineData("en-US")]
	[InlineData("zh-CN")]
	[InlineData("ar-SA")]
	public async Task ImportPreservesMicrosecondsAcrossCulturesAsync(string culture)
	{
		var previous = CultureInfo.CurrentCulture;

		try
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
			await this.VerifyTemporalValuesAsync();
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}
}
