using System;
using System.Data;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

public sealed class ParameterExpressionTest
{
	[Fact]
	public void InferDateOnly()
	{
		var value = new DateOnly(2024, 2, 29);
		Assert.Equal(DbType.Date, Expression.Parameter(value).Type.DbType);

		var parameter = Expression.Parameter(new DataCommandParameter("day", DataType.Date));
		parameter.Value = value;

		Assert.Equal(DbType.Date, parameter.Type.DbType);
		Assert.Equal(value, parameter.Value);
	}

	[Fact]
	public void InferTimeOnly()
	{
		var value = new TimeOnly(23, 59, 59, 123);
		Assert.Equal(DbType.Time, Expression.Parameter(value).Type.DbType);

		var parameter = Expression.Parameter(new DataCommandParameter("time", DataType.Time));
		parameter.Value = value;

		Assert.Equal(DbType.Time, parameter.Type.DbType);
		Assert.Equal(value, parameter.Value);
	}

	[Fact]
	public void TimeSpanPreservesDeclaredClockAndDurationTypes()
	{
		var time = Expression.Parameter("clock", DataType.Time);
		var interval = Expression.Parameter("duration", DataType.Get("interval"));

		time.Value = TimeSpan.FromHours(12);
		interval.Value = TimeSpan.FromHours(36);

		Assert.Equal(DataType.Time, time.Type);
		Assert.Equal(DataType.Get("interval"), interval.Type);
	}

	[Theory]
	[InlineData(DbType.Date)]
	[InlineData(DbType.Time)]
	public void NullPreservesParameterType(DbType type)
	{
		var parameter = Expression.Parameter("value", type);
		Assert.False(parameter.IsChanged);

		parameter.Value = DBNull.Value;

		Assert.True(parameter.IsChanged);
		Assert.Equal(type, parameter.Type.DbType);
		Assert.Same(DBNull.Value, parameter.Value);

		parameter.Value = type == DbType.Date ? new DateOnly(2024, 2, 29) : TimeOnly.MinValue;
		parameter.Value = null;

		Assert.Equal(type, parameter.Type.DbType);
		Assert.Null(parameter.Value);
	}
}
