using System;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.ClickHouse.Tests;

public class InsertStatementTest
{
	[Fact]
	public void UpsertWithOnlyImmutableColumnsDoesNotReplaceStoredValues()
	{
		var entity = new DataEntity(null, "Sample");
		var id = entity.Properties.Simplex("Id", DataType.Int32, false, true);
		var owner = entity.Properties.Simplex("Owner", DataType.Int32, false, true);
		entity.SetKey("Id");
		var statement = new UpsertStatement(entity, null);
		statement.Fields.Add(statement.Table.CreateField(id));
		statement.Fields.Add(statement.Table.CreateField(owner));
		statement.Values.Add(Expression.Constant(1));
		statement.Values.Add(Expression.Constant(2));

		using var command = ClickHouseDriver.Instance.CreateCommand(null, statement);
		Assert.Contains("Owner", command.CommandText);
		Assert.Contains("Id`=`Id", command.CommandText);
	}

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
	public void NullableIntegerParameters()
	{
		var statement = new SelectStatement();
		var stage = statement.Parameters.Add("stage", DataType.Int16);
		var nextTime = statement.Parameters.Add("nextTime", DataType.Int64);
		statement.Select.Members.Add(stage);
		statement.Select.Members.Add(nextTime);

		stage.Value = null;
		nextTime.Value = DBNull.Value;
		using var empty = ClickHouseDriver.Instance.CreateCommand(null, statement);
		Assert.Contains("{stage:Nullable(Int16)}", empty.CommandText);
		Assert.Contains("{nextTime:Nullable(Int64)}", empty.CommandText);
		Assert.Same(DBNull.Value, empty.Parameters[0].Value);
		Assert.Same(DBNull.Value, empty.Parameters[1].Value);

		stage.Value = (short)0;
		nextTime.Value = 0L;
		using var command = ClickHouseDriver.Instance.CreateCommand(null, statement);
		Assert.Contains("{stage:Int16}", command.CommandText);
		Assert.Contains("{nextTime:Int64}", command.CommandText);
		Assert.Equal((short)0, command.Parameters[0].Value);
		Assert.Equal(0L, command.Parameters[1].Value);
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
