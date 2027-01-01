using System;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Influx.Tests;

[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class TemporalIntegrationTest(DatabaseFixture database)
{
	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task RoundTripTemporalFieldsAsync(bool import, bool tags)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "InfluxDB tests require ZONGSOFT_DATA_TESTS=1.");

		IDataAccessor accessor = database.Accessor;
		var cancellation = TestContext.Current.CancellationToken;

		var entity = new DataEntity(null, $"Temporal_{Guid.NewGuid():N}");
		entity.Properties.Simplex(nameof(Sample.Id), DataType.String, false).Hint = "tag";
		entity.Properties.Simplex(nameof(Sample.Value), DataType.Int64, false);

		var dateField = entity.Properties.Simplex(nameof(Sample.Day), DataType.Date, true);
		var timeField = entity.Properties.Simplex(nameof(Sample.Clock), DataType.Time, true);
		dateField.Alias = "EventDay";

		if(tags)
			dateField.Hint = timeField.Hint = "tag";

		entity.SetKey(nameof(Sample.Id));
		database.Accessor.Mapping.Entities.Add(entity);

		try
		{
			var day = new DateOnly(2024, 2, 29);
			var clock = new TimeOnly(23, 59, 59).Add(TimeSpan.FromTicks(1234567));
			var rows = new[]
			{
				new Sample { Id = "A", Value = 1 },
				new Sample { Id = "B", Value = 2, Day = day, Clock = clock },
				new Sample { Id = "C", Value = 3, Clock = TimeOnly.MinValue },
				new Sample { Id = "D", Value = 4, Day = day },
			};

			if(import)
				Assert.Equal(rows.Length, await accessor.ImportAsync(entity.Name, rows, cancellation));
			else
			{
				foreach(var row in rows)
					Assert.Equal(1, await accessor.InsertAsync(entity.Name, row, cancellation));
			}

			var missing = new { Id = "E", Value = 5L, Day = DBNull.Value, Clock = DBNull.Value };

			if(import)
				Assert.Equal(1, await accessor.ImportAsync(entity.Name, new[] { missing }, cancellation));
			else
				Assert.Equal(1, await accessor.InsertAsync(entity.Name, missing, cancellation));

			var results = new Dictionary<string, Sample>();

			await foreach(var sample in accessor.SelectAsync<Sample>(entity.Name, (ICondition)null, cancellation))
				results.Add(sample.Id, sample);

			Assert.Equal(rows.Length + 1, results.Count);
			Assert.Null(results["E"].Day);
			Assert.Null(results["E"].Clock);

			foreach(var row in rows)
			{
				Assert.Equal(row.Value, results[row.Id].Value);
				Assert.Equal(row.Day, results[row.Id].Day);
				Assert.Equal(row.Clock, results[row.Id].Clock);
			}

			var condition = Condition.Equal(nameof(Sample.Day), day) & Condition.Equal(nameof(Sample.Clock), clock);
			var matches = new List<TextSample>();

			await foreach(var sample in accessor.SelectAsync<TextSample>(entity.Name, condition, cancellation))
				matches.Add(sample);

			var match = Assert.Single(matches);
			Assert.Equal("B", match.Id);
			Assert.Equal("2024-02-29", match.Day);
			Assert.Equal("23:59:59.1234567", match.Clock);

			results.Clear();

			await foreach(var sample in accessor.SelectAsync<Sample>(entity.Name, Condition.Equal(nameof(Sample.Day), day.AddDays(1)), cancellation))
				results.Add(sample.Id, sample);

			Assert.Empty(results);
		}
		finally
		{
			database.Accessor.Mapping.Entities.Remove(entity.QualifiedName);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TimestampRequiresADateAsync(bool import)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "InfluxDB tests require ZONGSOFT_DATA_TESTS=1.");

		IDataAccessor accessor = database.Accessor;
		var cancellation = TestContext.Current.CancellationToken;

		var entity = new DataEntity(null, $"Timestamp_{Guid.NewGuid():N}");
		entity.Properties.Simplex(nameof(Observation.Timestamp), DataType.DateTime, false).Hint = "timestamp";
		entity.Properties.Simplex(nameof(Observation.Value), DataType.Int64, true);
		entity.SetKey(nameof(Observation.Timestamp));
		database.Accessor.Mapping.Entities.Add(entity);

		try
		{
			var day = new DateOnly(2024, 2, 29);

			Assert.Equal(1, await WriteAsync(day, 1));
			Assert.Equal(1, await WriteAsync(new DateOnly(1970, 1, 1), 2));
			await Assert.ThrowsAsync<NotSupportedException>(() => WriteAsync(TimeOnly.MinValue, 3));
			await Assert.ThrowsAsync<DataException>(() => WriteAsync(day.AddDays(1), null));

			var results = new Dictionary<long, DateTime>();

			await foreach(var row in accessor.SelectAsync<Observation>(entity.Name, (ICondition)null, cancellation))
				results.Add(row.Value, row.Timestamp);

			Assert.Equal(2, results.Count);
			Assert.Equal(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), results[1]);
			Assert.Equal(DateTime.UnixEpoch, results[2]);
			Assert.Equal(DateTimeKind.Utc, results[1].Kind);

			var matches = new List<long>();

			await foreach(var row in accessor.SelectAsync<Observation>(entity.Name, Condition.Equal(nameof(Observation.Timestamp), day), cancellation))
				matches.Add(row.Value);

			Assert.Equal(1, Assert.Single(matches));
		}
		finally
		{
			database.Accessor.Mapping.Entities.Remove(entity.QualifiedName);
		}

		async Task<int> WriteAsync(object timestamp, long? value)
		{
			var row = new { Timestamp = timestamp, Value = value };
			return import ?
				await accessor.ImportAsync(entity.Name, new[] { row }, cancellation) :
				await accessor.InsertAsync(entity.Name, row, cancellation);
		}
	}

	public sealed class Observation
	{
		public DateTime Timestamp { get; set; }
		public long Value { get; set; }
	}

	public sealed class TextSample
	{
		public string Id { get; set; }
		public string Day { get; set; }
		public string Clock { get; set; }
	}

	public sealed class Sample
	{
		public string Id { get; set; }
		public long Value { get; set; }
		public DateOnly? Day { get; set; }
		public TimeOnly? Clock { get; set; }
	}
}
