using System;
using System.Data;

namespace Zongsoft.Data.Tests;

public class DataRecordExtensionTest
{
	[Fact]
	public void ReadDateAndTime()
	{
		var date = new DateOnly(2024, 2, 29);
		var time = new TimeOnly(23, 59, 59).Add(TimeSpan.FromTicks(1234567));

		using var table = new DataTable();
		table.Columns.Add("Day", typeof(DateOnly));
		table.Columns.Add("Clock", typeof(TimeOnly));
		table.Columns.Add("Duration", typeof(TimeSpan));
		table.Columns.Add("Stamp", typeof(DateTime));
		table.Rows.Add(date, time, time.ToTimeSpan(), date.ToDateTime(time));
		table.Rows.Add(DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value);

		using var reader = table.CreateDataReader();

		Assert.True(reader.Read());
		Assert.Equal(date, reader.GetValue<DateOnly>(0));
		Assert.Equal(date, reader.GetValue<DateOnly?>(0));
		Assert.Equal(date, reader.GetValue(0, DbType.Date));
		Assert.Equal(time, reader.GetValue<TimeOnly>(1));
		Assert.Equal(time, reader.GetValue<TimeOnly?>(1));
		Assert.Equal(time.ToTimeSpan(), reader.GetValue<TimeSpan>(1));

		Assert.Equal(time, reader.GetValue<TimeOnly>(2));
		Assert.Equal(time, reader.GetValue(2, DbType.Time));
		Assert.Equal(date, reader.GetValue<DateOnly>(3));
		Assert.Equal(time, reader.GetValue<TimeOnly>(3));

		Assert.True(reader.Read());
		Assert.Null(reader.GetValue<DateOnly?>(0));
		Assert.Null(reader.GetValue<TimeOnly?>(1));
		Assert.Null(reader.GetValue<TimeSpan?>(2));
		Assert.Null(reader.GetValue(0, DbType.Date, true));
		Assert.Null(reader.GetValue(2, DbType.Time, true));
	}

	[Fact]
	public void ReadTimestampWithOffset()
	{
		var timestamp = new DateTimeOffset(2024, 2, 29, 23, 45, 0, TimeSpan.FromHours(8));
		using var table = new DataTable();
		table.Columns.Add("Timestamp", typeof(DateTimeOffset));
		table.Rows.Add(timestamp);
		table.Rows.Add(DBNull.Value);

		using var reader = table.CreateDataReader();

		Assert.True(reader.Read());
		Assert.Equal(timestamp.Offset, reader.GetValue<DateTimeOffset>(0).Offset);
		Assert.Equal(timestamp, reader.GetValue<DateTimeOffset?>(0));
		Assert.True(reader.Read());
		Assert.Null(reader.GetValue<DateTimeOffset?>(0));
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(24)]
	public void DurationDoesNotWrapIntoTimeOfDay(int hours)
	{
		var duration = TimeSpan.FromHours(hours);
		using var table = new DataTable();
		table.Columns.Add("Duration", typeof(TimeSpan));
		table.Rows.Add(duration);

		using var reader = table.CreateDataReader();

		Assert.True(reader.Read());
		Assert.Equal(duration, reader.GetValue<TimeSpan>(0));
		Assert.Throws<ArgumentOutOfRangeException>(() => reader.GetValue<TimeOnly>(0));
		Assert.Throws<ArgumentOutOfRangeException>(() => reader.GetValue<TimeOnly?>(0));
	}
}
