using System;

using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Influx.Tests;

public class TemporalTest
{
	[Fact]
	public void BindNamedQueryParameters()
	{
		var statement = new SelectStatement();
		var day = statement.Parameters.Add("day", DataType.Date);
		var clock = statement.Parameters.Add("clock", DataType.Time);
		var stage = statement.Parameters.Add("stage", DataType.Int16);
		var nextTime = statement.Parameters.Add("nextTime", DataType.Int64);

		day.Value = new DateOnly(2024, 2, 29);
		clock.Value = new TimeOnly(23, 59, 59).Add(TimeSpan.FromTicks(1234567));
		stage.Value = (short)0;
		nextTime.Value = 0L;

		statement.Select.Members.Add(stage);
		statement.Select.Members.Add(nextTime);
		statement.Where = Expression.AndAlso(
			Expression.Equal(new FieldIdentifier("BusinessDay"), day),
			Expression.Equal(new FieldIdentifier("StartTime"), clock));

		using var command = InfluxDriver.Instance.CreateCommand(null, statement);

		Assert.Contains("$day", command.CommandText);
		Assert.Contains("$clock", command.CommandText);
		Assert.Contains("$stage", command.CommandText);
		Assert.Contains("$nextTime", command.CommandText);
		Assert.Equal(day.Value, command.Parameters[0].Value);
		Assert.Equal(clock.Value, command.Parameters[1].Value);
		Assert.Equal((short)0, command.Parameters[2].Value);
		Assert.Equal(0L, command.Parameters[3].Value);

		day.Value = null;
		clock.Value = DBNull.Value;
		stage.Value = null;
		nextTime.Value = DBNull.Value;

		using var empty = InfluxDriver.Instance.CreateCommand(null, statement);

		Assert.Same(DBNull.Value, empty.Parameters[0].Value);
		Assert.Same(DBNull.Value, empty.Parameters[1].Value);
		Assert.Same(DBNull.Value, empty.Parameters[2].Value);
		Assert.Same(DBNull.Value, empty.Parameters[3].Value);
	}
}
