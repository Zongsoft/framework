using System;
using System.Data;

namespace Zongsoft.Data.Tests;

public class DataUtilityTest
{
	[Theory]
	[InlineData(DbType.Date)]
	[InlineData(DbType.Time)]
	[InlineData(DbType.DateTimeOffset)]
	[InlineData(DbType.Int32)]
	[InlineData(DbType.Object)]
	public void ConvertNull(DbType type)
	{
		Assert.Same(DBNull.Value, type.ConvertValue(null));
		Assert.Same(DBNull.Value, type.ConvertValue(DBNull.Value));
	}

	[Fact]
	public void ConvertDateAndTime()
	{
		var date = new DateOnly(2024, 2, 29);
		var time = new TimeOnly(23, 59, 59).Add(TimeSpan.FromTicks(1234567));
		var timestamp = date.ToDateTime(time);
		var offset = new DateTimeOffset(timestamp, TimeSpan.FromHours(-8));

		Assert.Equal(date, DbType.Date.ConvertValue(date));
		Assert.Equal(date, DbType.Date.ConvertValue(timestamp));
		Assert.Equal(date, DbType.Date.ConvertValue(offset));

		Assert.Equal(time, DbType.Time.ConvertValue(time));
		Assert.Equal(time, DbType.Time.ConvertValue(time.ToTimeSpan()));
		Assert.Equal(time, DbType.Time.ConvertValue(timestamp));
		Assert.Equal(time, DbType.Time.ConvertValue(offset));
	}

	[Fact]
	public void ConvertTimeOfDay()
	{
		Assert.Equal(TimeOnly.MinValue, DbType.Time.ConvertValue(TimeSpan.Zero));
		Assert.Equal(TimeOnly.MaxValue, DbType.Time.ConvertValue(TimeOnly.MaxValue.ToTimeSpan()));

		Assert.Throws<ArgumentOutOfRangeException>(() => DbType.Time.ConvertValue(TimeSpan.FromTicks(-1)));
		Assert.Throws<ArgumentOutOfRangeException>(() => DbType.Time.ConvertValue(TimeSpan.FromDays(1)));
	}

	[Fact]
	public void ConvertTimestamp()
	{
		var utc = new DateTime(2024, 2, 29, 12, 34, 56, DateTimeKind.Utc);
		var offset = new DateTimeOffset(utc).ToOffset(TimeSpan.FromHours(8));

		var result = Assert.IsType<DateTimeOffset>(DbType.DateTimeOffset.ConvertValue(utc));

		Assert.Equal(TimeSpan.Zero, result.Offset);
		Assert.Equal(utc, result.UtcDateTime);
		Assert.True(offset.EqualsExact(Assert.IsType<DateTimeOffset>(DbType.DateTimeOffset.ConvertValue(offset))));
	}

	[Fact]
	public void ConvertOtherValues()
	{
		var value = new object();

		Assert.Same(value, DbType.Object.ConvertValue(value));
		Assert.Equal(42, DbType.Int32.ConvertValue("42"));
		Assert.Throws<InvalidOperationException>(() => DbType.Int32.ConvertValue("invalid"));
	}
}
