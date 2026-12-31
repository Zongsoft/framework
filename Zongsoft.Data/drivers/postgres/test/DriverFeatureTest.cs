using System;

using Npgsql;
using NpgsqlTypes;

using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.PostgreSql.Tests;

public class DriverFeatureTest() : Zongsoft.Data.Tests.DriverFeatureTestBase(PostgreSqlDriver.Instance, true, false)
{
	[Fact]
	public void LoadedPackageAssembliesMatch() => AssertPackageAssemblies<PostgreSqlDriver>();

	[Fact]
	public void DriverRegistersCommitValidation()
	{
		Assert.NotNull(PostgreSqlDriver.Instance.Features.Get<Zongsoft.Common.IValidator<System.Data.Common.DbTransaction>>());
	}

	[Theory]
	[InlineData("中文")]
	[InlineData("Title")]
	[InlineData(null)]
	public void AnsiConditionUsesDatabaseCollation(string value)
	{
		var statement = new SelectStatement();
		var parameter = new ParameterExpression("title", DataType.AnsiString, value);
		statement.Parameters.Add(parameter);
		statement.Select.Members.Add(Expression.Constant(1));
		statement.Where = ConditionExpression.And(Expression.Equal(new FieldIdentifier("Title"), parameter));

		using var command = PostgreSqlDriver.Instance.CreateCommand(null, statement);

		Assert.Contains("@title", command.CommandText);
		Assert.DoesNotContain(" COLLATE ", command.CommandText, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void TimestampsPreserveWallTimeOrInstant()
	{
		var driver = PostgreSqlDriver.Instance;
		var parameter = new NpgsqlParameter();
		var offset = new DateTimeOffset(2024, 2, 29, 23, 59, 59, TimeSpan.FromHours(8));

		driver.Setter.SetValue(parameter, offset, DataType.DateTimeOffset);

		Assert.Equal(NpgsqlDbType.TimestampTz, parameter.NpgsqlDbType);
		Assert.Equal(offset.UtcDateTime, parameter.Value);
		Assert.Equal(DateTimeKind.Utc, Assert.IsType<DateTime>(parameter.Value).Kind);

		driver.Setter.SetValue(parameter, offset.AddHours(1));

		Assert.Equal(NpgsqlDbType.TimestampTz, parameter.NpgsqlDbType);
		Assert.Equal(offset.UtcDateTime.AddHours(1), parameter.Value);
		Assert.Equal(DateTimeKind.Utc, Assert.IsType<DateTime>(parameter.Value).Kind);

		driver.Setter.SetValue(parameter, offset.UtcDateTime, DataType.DateTime2);

		Assert.Equal(NpgsqlDbType.Timestamp, parameter.NpgsqlDbType);
		Assert.Equal(offset.UtcDateTime.Ticks, Assert.IsType<DateTime>(parameter.Value).Ticks);
		Assert.Equal(DateTimeKind.Unspecified, Assert.IsType<DateTime>(parameter.Value).Kind);
	}

	[Fact]
	public void DistinguishTimeFromInterval()
	{
		var driver = PostgreSqlDriver.Instance;
		var parameter = new NpgsqlParameter();
		var clock = new TimeOnly(17, 38, 45, 123, 456);
		var duration = TimeSpan.FromHours(36);

		driver.Setter.SetValue(parameter, clock, DataType.Time);

		Assert.Equal(NpgsqlDbType.Time, parameter.NpgsqlDbType);
		Assert.Equal(clock, parameter.Value);
		Assert.Equal("time", driver.Visitor.Dialect.GetDataType(DataType.Time, 0, 0, 0));

		driver.Setter.SetValue(parameter, duration, DataType.Get("interval"));

		Assert.Equal(NpgsqlDbType.Interval, parameter.NpgsqlDbType);
		Assert.Equal(duration, parameter.Value);

		driver.Setter.SetValue(parameter, null);

		Assert.Equal(NpgsqlDbType.Interval, parameter.NpgsqlDbType);
		Assert.Same(DBNull.Value, parameter.Value);
	}

	[Fact]
	public void BindDateTimeAndDurationAsDateAndTime()
	{
		var setter = PostgreSqlDriver.Instance.Setter;
		var parameter = new NpgsqlParameter();
		var day = new DateOnly(2024, 2, 29);
		var clock = new TimeOnly(23, 59, 59, 123, 456);

		setter.SetValue(parameter, day.ToDateTime(clock), DataType.Date);

		Assert.Equal(NpgsqlDbType.Date, parameter.NpgsqlDbType);
		Assert.Equal(day, parameter.Value);

		setter.SetValue(parameter, clock.ToTimeSpan(), DataType.Time);

		Assert.Equal(NpgsqlDbType.Time, parameter.NpgsqlDbType);
		Assert.Equal(clock, parameter.Value);
	}
}
