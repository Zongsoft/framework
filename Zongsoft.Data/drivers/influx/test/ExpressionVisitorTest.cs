using System;

using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Influx.Tests;

public class ExpressionVisitorTest() : Zongsoft.Data.Tests.ExpressionVisitorTestBase(new InfluxExpressionVisitor(), singleResult: true)
{
	[Fact]
	public void Cast()
	{
		var visitor = new InfluxExpressionVisitor();
		Assert.Equal("CAST(42 AS bigint)", visitor.Visit(new CastFunctionExpression(Expression.Constant(42), DataType.Int32)));
		Assert.Equal("CAST(42 AS bigint unsigned)", visitor.Visit(new CastFunctionExpression(Expression.Constant(42), DataType.UInt64)));
		Assert.Equal("CAST(42 AS varchar)", visitor.Visit(new CastFunctionExpression(Expression.Constant(42), DataType.String)));

		var query = new SelectStatement();
		query.Select.Members.Add(Expression.Constant(42));
		var sql = visitor.Visit(new CastFunctionExpression(query, DataType.Int32));
		Assert.StartsWith("CAST((", sql);
		Assert.Contains("SELECT 42", sql);
		Assert.EndsWith(") AS bigint)", sql);
	}

	[Fact]
	public void Statistics()
	{
		var visitor = new InfluxExpressionVisitor();

		Assert.StartsWith("MEDIAN(", Render(DataAggregateFunction.Median));
		Assert.StartsWith("STDDEV_SAMP(", Render(DataAggregateFunction.Deviation));
		Assert.StartsWith("STDDEV_POP(", Render(DataAggregateFunction.DeviationPopulation));
		Assert.StartsWith("VAR_SAMP(", Render(DataAggregateFunction.Variance));
		Assert.StartsWith("VAR_POP(", Render(DataAggregateFunction.VariancePopulation));

		string Render(DataAggregateFunction function) => visitor.Visit(new AggregateExpression(function, false, new FieldIdentifier("Price")));
	}

	[Fact]
	public void BinaryOperators()
	{
		var visitor = new InfluxExpressionVisitor();
		var enabled = new FieldIdentifier("Enabled");
		var approved = new FieldIdentifier("Approved");
		var one = Expression.Constant(1);
		var two = Expression.Constant(2);
		Assert.Equal("(\"Enabled\" AND \"Approved\")=1", visitor.Visit(Expression.Equal(Expression.AndAlso(enabled, approved), one)));
		Assert.Equal("1 | (2 & 4)", visitor.Visit(Expression.Or(one, Expression.And(two, Expression.Constant(4)))));
		Assert.Equal("1 ^ 2", visitor.Visit(Expression.Xor(one, two)));
	}

	[Fact]
	public void UnaryOperators()
	{
		var visitor = new InfluxExpressionVisitor();
		var value = Expression.Constant(1);
		Assert.Throws<NotSupportedException>(() => visitor.Visit(Expression.BitwiseNot(value)));
		Assert.Equal("NOT 1", visitor.Visit(Expression.Not(value)).Trim());
	}
}
