using System;

using MySqlConnector;

using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.MySql.Tests;

public class DriverFeatureTest() : Zongsoft.Data.Tests.DriverFeatureTestBase(MySqlDriver.Instance, true, true, insertReturning: false)
{
	[Theory]
	[InlineData("中文", true)]
	[InlineData("Title", false)]
	[InlineData(null, false)]
	public void CollateAnsiConditionOnlyForNonAsciiText(string value, bool expected)
	{
		var statement = new SelectStatement();
		var parameter = new ParameterExpression("title", DataType.AnsiString, value);
		statement.Parameters.Add(parameter);
		statement.Select.Members.Add(Expression.Constant(1));
		statement.Where = ConditionExpression.And(Expression.Equal(new FieldIdentifier("Title"), parameter));

		using var command = MySqlDriver.Instance.CreateCommand(null, statement);

		Assert.Equal(expected, command.CommandText.Contains(" COLLATE utf8mb4_0900_ai_ci", StringComparison.Ordinal));
	}

	[Fact]
	public void NativeDateAndTimeParameters()
	{
		var statement = new SelectStatement();
		var day = statement.Parameters.Add("day", DataType.Date);
		var time = statement.Parameters.Add("clock", DataType.Time);

		day.Value = new DateOnly(2024, 2, 29);
		time.Value = new TimeOnly(23, 59, 59, 123, 456);

		statement.Select.Members.Add(day);
		statement.Select.Members.Add(time);

		using var command = MySqlDriver.Instance.CreateCommand(null, statement);

		Assert.Equal(MySqlDbType.Date, Assert.IsType<MySqlParameter>(command.Parameters[0]).MySqlDbType);
		Assert.Equal(MySqlDbType.Time, Assert.IsType<MySqlParameter>(command.Parameters[1]).MySqlDbType);
	}
}
