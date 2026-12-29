using System;

using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Tests;

public class OperandTest
{
	[Theory]
	[InlineData("Enabled & Approved", Operator.AndAlso)]
	[InlineData("Enabled | Approved", Operator.OrElse)]
	[InlineData("Enabled | false", Operator.OrElse)]
	[InlineData("true & Approved", Operator.AndAlso)]
	[InlineData("Enabled | !Approved", Operator.OrElse)]
	[InlineData("CAST(Flags AS Boolean) & Enabled", Operator.AndAlso)]
	[InlineData("Enabled | CAST(Flags AS Boolean)", Operator.OrElse)]
	[InlineData("COALESCE(Enabled, false) & Approved", Operator.AndAlso)]
	[InlineData("Flags & 7", Operator.And)]
	[InlineData("1 | Flags", Operator.Or)]
	[InlineData("Flags ^ 3", Operator.Xor)]
	[InlineData("Flags & CAST(Enabled AS Int32)", Operator.And)]
	[InlineData("Code - 1", Operator.Subtract)]
	public void QueryAndUpdate(string text, Operator expected)
	{
		var field = Assert.IsType<Condition>(Condition.Expression.Parse(text + " = null").Bind()).Field;
		Verify(field, expected);
	}

	[Fact]
	public void NullableValues()
	{
		Assert.Equal(Operator.AndAlso, OperandType.And.GetOperator(typeof(bool?)));
		Assert.Equal(Operator.Or, OperandType.Or.GetOperator(typeof(int?)));
		Verify(Operand.Constant<bool?>(null) & Operand.Field("Approved"), Operator.AndAlso);
		Verify(Operand.Field("Enabled") | Operand.Constant<bool?>(true), Operator.OrElse);
		Verify(Operand.Constant<int?>(7) & Operand.Field("Flags"), Operator.And);
	}

	[Fact]
	public void GroupKeyAlias()
	{
		var statement = Create();
		var field = statement.Table.CreateField(statement.Table.Entity.Properties["Enabled"]);
		field.Alias = "Active";
		statement.Select.Members.Add(field);
		var filter = new Condition(Operand.Field("Active") & Operand.Field("Active"), false);
		var expression = Assert.IsType<BinaryExpression>(statement.Where(filter, new Aliaser(), false));
		Assert.Equal(Operator.AndAlso, Assert.IsType<BinaryExpression>(expression.Left).Operator);
		Assert.Equal(DataType.Boolean, Assert.IsType<ParameterExpression>(expression.Right).Type);
	}

	[Fact]
	public void StringAddition()
	{
		var field = Operand.Field("Flags") + Operand.Field("Code");
		var statement = Create();
		var query = Assert.IsType<BinaryExpression>(statement.Where(new Condition(field, "a"), new Aliaser()));
		Assert.Equal(Functions.Concat, Assert.IsType<MethodExpression>(query.Left).Name);
		Assert.Equal(Functions.Concat, Assert.IsType<MethodExpression>(new Converter().Convert(null, statement, field)).Name);
	}

	[Theory]
	[InlineData("Enabled", "Flags")]
	[InlineData("Flags", "Enabled")]
	[InlineData("Code", "Flags")]
	public void IncompatibleTypes(string first, string second)
	{
		var field = Operand.Field(first) | Operand.Field(second);
		var statement = Create();
		Assert.Throws<DataException>(() => statement.Where(new Condition(field, null), new Aliaser()));
		Assert.Throws<DataException>(() => new Converter().Convert(null, statement, field));
	}

	private static void Verify(Operand field, Operator expected)
	{
		var statement = Create();
		var filter = new Condition(field, null);

		foreach(bool expand in new[] { true, false })
		{
			var expression = Assert.IsType<BinaryExpression>(statement.Where(filter, new Aliaser(), expand));
			Assert.Equal(expected, Assert.IsType<BinaryExpression>(expression.Left).Operator);
		}

		var update = new Converter().Convert(null, statement, field);
		Assert.Equal(expected, Assert.IsType<BinaryExpression>(update).Operator);
	}

	private static SelectStatement Create()
	{
		var entity = new DataEntity(null, "Example");
		entity.Property("Enabled", DataType.Boolean).Property("Approved", DataType.Boolean).Property("Flags", DataType.Int32).Property("Code", DataType.String);
		return new SelectStatement(entity) { GroupBy = new GroupByClause() };
	}

	private sealed class Converter : OperandConverter<DataUpdateContext>
	{
		protected override Type GetOperandType(DataUpdateContext context, string name) => name switch
		{
			"Flags" => typeof(int?),
			"Code" => typeof(string),
			_ => typeof(bool?),
		};

		protected override IExpression GetField(DataUpdateContext context, IStatementBase statement, string name) => new FieldIdentifier(name);
		protected override IExpression GetValue(DataUpdateContext context, IStatementBase statement, object value) => Expression.Constant(value);
		protected override IDataEntity GetEntity(DataUpdateContext context) => throw new NotSupportedException();
	}
}
