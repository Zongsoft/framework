using System;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.PostgreSql.Tests;

[Collection("Database")]
public class TemporalTest(DatabaseFixture database) : Zongsoft.Data.Tests.TemporalTestBase(
	database.Accessor, PostgreSqlDriver.Instance, database.ConnectionSettings.Value, "TIME(6)", Global.IsTestingEnabled)
{
	[Fact]
	public async Task BinaryImportPreservesDateTimeAndIntervalAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");

		var entity = new DataEntity(null, $"Interval_{Guid.NewGuid():N}");
		entity.Properties.Simplex(nameof(Sample.Day), DataType.Date, false);
		entity.Properties.Simplex(nameof(Sample.Clock), DataType.Time, false);
		entity.Properties.Simplex(nameof(Sample.Duration), DataType.Get("interval"), false);
		entity.SetKey(nameof(Sample.Day));

		const string DEFINITION = """("Day" DATE PRIMARY KEY, "Clock" TIME(6), "Duration" INTERVAL)""";

		await this.WithTableAsync(entity, DEFINITION, async (accessor, cancellation) =>
		{
			var day = new DateOnly(2024, 2, 29);
			var clock = new TimeOnly(23, 59, 59, 123, 456);
			var duration = TimeSpan.FromHours(36);
			var row = new { Day = day.ToDateTime(clock), Clock = clock.ToTimeSpan(), Duration = duration };

			var count = await accessor.ImportAsync(entity.Name, new[] { row }, cancellation);

			Assert.Equal(1, count);

			var results = new List<Sample>();

			await foreach(var sample in accessor.SelectAsync<Sample>(entity.Name, (ICondition)null, cancellation))
				results.Add(sample);

			var result = Assert.Single(results);
			Assert.Equal(day, result.Day);
			Assert.Equal(clock, result.Clock);
			Assert.Equal(duration, result.Duration);
		});
	}

	public sealed class Sample
	{
		public DateOnly Day { get; set; }
		public TimeOnly Clock { get; set; }
		public TimeSpan Duration { get; set; }
	}
}
