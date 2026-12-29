using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.ClickHouse.Tests;

public class ExpressionVisitorTest() : Zongsoft.Data.Tests.ExpressionVisitorTestBase(new ClickHouseExpressionVisitor(), singleResult: true, aggregateSuffix: "OrNull")
{
	[Fact]
	public void Statistics()
	{
		var visitor = new ClickHouseExpressionVisitor();

		Assert.StartsWith("medianOrNull(", Render(DataAggregateFunction.Median));
		Assert.StartsWith("stddevSampOrNull(", Render(DataAggregateFunction.Deviation));
		Assert.StartsWith("stddevPopOrNull(", Render(DataAggregateFunction.DeviationPopulation));
		Assert.StartsWith("varSampOrNull(", Render(DataAggregateFunction.Variance));
		Assert.StartsWith("varPopOrNull(", Render(DataAggregateFunction.VariancePopulation));

		string Render(DataAggregateFunction function) => visitor.Visit(new AggregateExpression(function, false, new FieldIdentifier("Price")));
	}

	[Fact]
	public void FunctionsWithoutArgumentsAndConcat()
	{
		var visitor = new ClickHouseExpressionVisitor();
		Assert.Equal("F()", visitor.Visit(MethodExpression.Function("F", (IExpression[])null)));
		Assert.Equal("concat(`A`,`B`)", visitor.Visit(MethodExpression.Function(Functions.Concat, new FieldIdentifier("A"), new FieldIdentifier("B"))));
	}

	[Fact]
	public void Cast()
	{
		var visitor = new ClickHouseExpressionVisitor();
		var field = new FieldIdentifier("Price");
		Assert.Equal("CAST(`Price` AS Int32)", visitor.Visit(new CastFunctionExpression(field, DataType.Int32)));
		Assert.Equal("CAST(`Price` AS String)", visitor.Visit(new CastFunctionExpression(field, DataType.String, 32)));
		Assert.Equal("CAST(`Price` AS Decimal(12,3))", visitor.Visit(new CastFunctionExpression(field, DataType.Decimal, 12, 3)));
	}

	[Fact]
	public void EmptyAggregates()
	{
		var visitor = new ClickHouseExpressionVisitor();
		var price = new FieldIdentifier("Price");
		Assert.Equal("COUNT(`Price`)", visitor.Visit(new AggregateExpression(DataAggregateFunction.Count, false, price)));
		Assert.Equal("sumOrNull(`Price`)", visitor.Visit(new AggregateExpression(DataAggregateFunction.Sum, false, price)));
		Assert.Equal("avgOrNull(DISTINCT `Price`)", visitor.Visit(new AggregateExpression(DataAggregateFunction.Average, true, price)));
		Assert.Equal("minOrNull(`Price`)", visitor.Visit(new AggregateExpression(DataAggregateFunction.Minimum, false, price)));
		Assert.Equal("maxOrNull(`Price`)", visitor.Visit(new AggregateExpression(DataAggregateFunction.Maximum, false, price)));
	}

	[Fact]
	public void OptionalGrouping()
	{
		var visitor = new ClickHouseExpressionVisitor();
		var query = new SelectStatement(new DataEntity(null, "Sales"), "Groups");
		var stores = new TableIdentifier(new DataEntity(null, "Stores"), "S");
		var join = new JoinClause("Store", stores, JoinType.Left);
		join.Conditions.Add(Expression.Equal(query.Table.CreateField("StoreId"), join.CreateField("Id")));
		query.From.Add(join);
		var key = join.CreateField("Code");
		query.Select.Members.Add(key);
		Assert.DoesNotContain("join_use_nulls", visitor.Visit(query));

		query.GroupBy = new GroupByClause();
		query.GroupBy.Keys.Add(key);
		query.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Count, false, Expression.Literal("*")));
		Assert.Contains(" SETTINGS join_use_nulls = 1", visitor.Visit(query));

		var total = new SelectStatement();
		total.From.Add(query);
		total.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Count, false, Expression.Literal("*")));
		var sql = visitor.Visit(total);
		Assert.Contains(") AS Groups SETTINGS join_use_nulls = 1", sql);
		Assert.DoesNotContain("join_use_nulls", visitor.Visit(new SelectStatement(new DataEntity(null, "Sales"))));
	}

	[Fact]
	public void NavigationCount()
	{
		var sum = new AggregateExpression(DataAggregateFunction.Sum, false, new FieldIdentifier("Quantity"));
		var count = MethodExpression.Function(Functions.Coalesce, sum, Expression.Constant(0));
		var text = new ClickHouseExpressionVisitor().Visit(count);
		Assert.StartsWith("coalesce(sumOrNull(", text);
		Assert.EndsWith("(`Quantity`),0)", text);
	}

	[Fact]
	public void UnaryOperators()
	{
		var visitor = new ClickHouseExpressionVisitor();
		var flags = new FieldIdentifier("Flags");
		var mask = Expression.Constant(7);
		var inverted = Expression.BitwiseNot(flags);
		Assert.Equal("bitNot(`Flags`)", visitor.Visit(inverted));
		Assert.Equal("bitAnd(bitNot(`Flags`),7)=3", visitor.Visit(Expression.Equal(Expression.And(inverted, mask), Expression.Constant(3))));
		Assert.Equal("bitOr(bitNot(`Flags`),7)", visitor.Visit(Expression.Or(inverted, mask)));
		Assert.Equal("bitXor(bitNot(`Flags`),7)", visitor.Visit(Expression.Xor(inverted, mask)));
		Assert.Equal("NOT `Flags`", visitor.Visit(Expression.Not(flags)).Trim());
		var enabled = new FieldIdentifier("Enabled");
		var approved = new FieldIdentifier("Approved");
		Assert.Equal("(`Enabled` AND `Approved`)=0", visitor.Visit(Expression.Equal(Expression.AndAlso(enabled, approved), Expression.Constant(0))));
	}
}
