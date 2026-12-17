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

		day.Value = new DateOnly(2024, 2, 29);
		clock.Value = new TimeOnly(23, 59, 59).Add(TimeSpan.FromTicks(1234567));

		statement.Select.Members.Add(Expression.Constant(1));
		statement.Where = Expression.AndAlso(
			Expression.Equal(new FieldIdentifier("BusinessDay"), day),
			Expression.Equal(new FieldIdentifier("StartTime"), clock));

		using var command = InfluxDriver.Instance.CreateCommand(null, statement);

		Assert.Contains("$day", command.CommandText);
		Assert.Contains("$clock", command.CommandText);
		Assert.Equal(day.Value, command.Parameters[0].Value);
		Assert.Equal(clock.Value, command.Parameters[1].Value);

		day.Value = null;
		clock.Value = DBNull.Value;

		using var empty = InfluxDriver.Instance.CreateCommand(null, statement);

		Assert.Same(DBNull.Value, empty.Parameters[0].Value);
		Assert.Same(DBNull.Value, empty.Parameters[1].Value);
	}
}
