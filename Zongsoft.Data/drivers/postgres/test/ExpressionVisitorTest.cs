using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.PostgreSql.Tests;

public class ExpressionVisitorTest() : Zongsoft.Data.Tests.ExpressionVisitorTestBase(new PostgreSqlExpressionVisitor())
{
	[Fact]
	public void Cast()
	{
		var visitor = new PostgreSqlExpressionVisitor();
		Assert.Equal("CAST(42 AS int)", visitor.Visit(new CastFunctionExpression(Expression.Constant(42), DataType.Int32)));
		Assert.Equal("CAST(42 AS double precision)", visitor.Visit(new CastFunctionExpression(Expression.Constant(42), DataType.Double)));
		Assert.Equal("CAST(42 AS numeric)", visitor.Visit(new CastFunctionExpression(Expression.Constant(42), DataType.Decimal)));

		var query = new SelectStatement();
		query.Select.Members.Add(Expression.Constant(42));
		var sql = visitor.Visit(new CastFunctionExpression(query, DataType.Int32));
		Assert.StartsWith("CAST((", sql);
		Assert.Contains("SELECT 42", sql);
		Assert.EndsWith(") AS int)", sql);
	}

	[Fact]
	public void Statistics()
	{
		var visitor = new PostgreSqlExpressionVisitor();

		Assert.StartsWith("PERCENTILE_CONT(0.5) WITHIN GROUP (ORDER BY ", Render(DataAggregateFunction.Median));
		Assert.StartsWith("STDDEV_SAMP(", Render(DataAggregateFunction.Deviation));
		Assert.StartsWith("STDDEV_POP(", Render(DataAggregateFunction.DeviationPopulation));
		Assert.StartsWith("VAR_SAMP(", Render(DataAggregateFunction.Variance));
		Assert.StartsWith("VAR_POP(", Render(DataAggregateFunction.VariancePopulation));

		string Render(DataAggregateFunction function) => visitor.Visit(new AggregateExpression(function, false, new FieldIdentifier("Price")));
	}

	[Fact]
	public void BinaryOperators()
	{
		var visitor = new PostgreSqlExpressionVisitor();
		var enabled = new FieldIdentifier("Enabled");
		var approved = new FieldIdentifier("Approved");
		var one = Expression.Constant(1);
		var two = Expression.Constant(2);
		Assert.Equal("(\"Enabled\" AND \"Approved\")=1", visitor.Visit(Expression.Equal(Expression.AndAlso(enabled, approved), one)));
		Assert.Equal("1 | (2 & 4)", visitor.Visit(Expression.Or(one, Expression.And(two, Expression.Constant(4)))));
		Assert.Equal("1 # 2", visitor.Visit(Expression.Xor(one, two)));
	}
}
