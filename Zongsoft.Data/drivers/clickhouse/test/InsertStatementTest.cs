using System;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.ClickHouse.Tests;

public class InsertStatementTest
{
	[Fact]
	public void TypedTemporalParameters()
	{
		var statement = new SelectStatement();
		var day = statement.Parameters.Add("day", DataType.Date);
		var clock = statement.Parameters.Add("clock", DataType.Time);
		statement.Select.Members.Add(day);
		statement.Select.Members.Add(clock);
		day.Value = new DateOnly(2024, 2, 29);
		clock.Value = new TimeOnly(23, 59, 59);

		using var command = ClickHouseDriver.Instance.CreateCommand(null, statement);
		Assert.Contains("{day:Date}", command.CommandText);
		Assert.Contains("{clock:Time}", command.CommandText);
		Assert.Equal(day.Value, command.Parameters[0].Value);
		Assert.Equal(clock.Value, command.Parameters[1].Value);

		day.Value = null;
		clock.Value = DBNull.Value;
		using var empty = ClickHouseDriver.Instance.CreateCommand(null, statement);
		Assert.Contains("{day:Nullable(Date)}", empty.CommandText);
		Assert.Contains("{clock:Nullable(Time)}", empty.CommandText);
		Assert.Same(DBNull.Value, empty.Parameters[0].Value);
		Assert.Same(DBNull.Value, empty.Parameters[1].Value);
	}

	[Fact]
	public void InsertContainsAllRowsWithTypedParameters()
	{
		var entity = new DataEntity(null, "Batch");
		var property = entity.Properties.Simplex("Value", DataType.Int32, false);
		var statement = new InsertStatement(entity, null);
		statement.Fields.Add(statement.Table.CreateField(property));

		for(int index = 1; index <= 3; index++)
			statement.Values.Add(statement.Parameters.Add($"p{index}", DataType.Int32));

		var sql = new ClickHouseExpressionVisitor().Visit(statement);
		Assert.Contains("({p1:Int32}),({p2:Int32}),({p3:Int32})", sql);
	}
}
