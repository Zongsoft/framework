using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.MsSql.Tests;

public class ExpressionVisitorTest() : Zongsoft.Data.Tests.ExpressionVisitorTestBase(new MsSqlExpressionVisitor())
{
	[Fact]
	public void Statistics()
	{
		var visitor = new MsSqlExpressionVisitor();

		Assert.Throws<System.NotSupportedException>(() => Render(DataAggregateFunction.Median));
		Assert.StartsWith("STDEV(", Render(DataAggregateFunction.Deviation));
		Assert.StartsWith("STDEVP(", Render(DataAggregateFunction.DeviationPopulation));
		Assert.StartsWith("VAR(", Render(DataAggregateFunction.Variance));
		Assert.StartsWith("VARP(", Render(DataAggregateFunction.VariancePopulation));

		string Render(DataAggregateFunction function) => visitor.Visit(new AggregateExpression(function, false, new FieldIdentifier("Price")));
	}

	[Fact]
	public void DistinctPaging()
	{
		var visitor = new MsSqlExpressionVisitor();
		var entity = new DataEntity(null, "Sales");
		entity.Property("Id", DataType.Int32).Property("StoreId", DataType.Int32).Property("Amount", DataType.Int32);
		entity.SetKey("Id");

		var query = new SelectStatement(entity) { Paging = Paging.Page(1, 5) };
		query.Select.IsDistinct = true;
		query.Select.Members.Add(query.Table.CreateField("StoreId"));
		var sql = visitor.Visit(query);
		Assert.Contains("ORDER BY 1", sql);
		Assert.DoesNotContain("ORDER BY T.[Id]", sql);

		query.Select.Members.Add(query.Table.CreateField("Amount"));
		Assert.Contains("ORDER BY 1,2", visitor.Visit(query));
		query.OrderBy = new OrderByClause();
		query.OrderBy.Add(query.Table.CreateField("Amount"), SortingMode.Descending);
		Assert.Contains("ORDER BY T.[Amount] DESC", visitor.Visit(query));

		query.Select.IsDistinct = false;
		query.OrderBy = null;
		Assert.Contains("ORDER BY T.[Id]", visitor.Visit(query));
	}

	[Fact]
	public void IntegerAverage()
	{
		var visitor = new MsSqlExpressionVisitor();
		var entity = new DataEntity(null, "Lines");
		var price = entity.Properties.Simplex("Price", DataType.Int32, true);
		var amount = entity.Properties.Simplex("Amount", DataType.Decimal, true);
		var query = new AggregateStatement(entity);
		var field = query.Table.CreateField(price);
		var average = new AggregateExpression(DataAggregateFunction.Average, false, field);
		query.Select.Members.Add(average);
		Assert.Contains("AVG(CONVERT(decimal(38,10),T.[Price]))", visitor.Visit(query));
		Assert.Same(field, Assert.Single(average.Arguments));

		var grouped = new SelectStatement(entity) { GroupBy = new GroupByClause() };
		grouped.GroupBy.Keys.Add(grouped.Table.CreateField("StoreId"));
		grouped.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Average, true, grouped.Table.CreateField(price)) { Alias = "UniqueAverage" });
		grouped.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Average, false, grouped.Table.CreateField(amount)));
		var sql = visitor.Visit(grouped);
		Assert.Contains("AVG(DISTINCT CONVERT(decimal(38,10),T.[Price])) AS 'UniqueAverage'", sql);
		Assert.Contains("AVG(T.[Amount])", sql);
		Assert.DoesNotContain("COALESCE", sql);
	}

	[Fact]
	public void Cast()
	{
		var visitor = new MsSqlExpressionVisitor();
		var price = new FieldIdentifier("Price");
		Assert.Equal("CONVERT(int,[Price])", visitor.Visit(new CastFunctionExpression(price, DataType.Int32)));
		Assert.Equal("CONVERT(decimal,[Price])", visitor.Visit(new CastFunctionExpression(price, DataType.Decimal)));
		Assert.Equal("CONVERT(decimal(18,2),[Price])", visitor.Visit(new CastFunctionExpression(price, DataType.Decimal, 18, 2)));
		Assert.Equal("CONVERT(float,[Price])", visitor.Visit(new CastFunctionExpression(price, DataType.Double)));
		Assert.Equal("CONVERT(real,[Price])", visitor.Visit(new CastFunctionExpression(price, DataType.Single)));

		var query = new SelectStatement();
		query.Select.Members.Add(Expression.Constant(1));
		var cast = new CastFunctionExpression(query, DataType.Int32, style: "0") { Alias = "Value" };
		var sql = visitor.Visit(cast);
		Assert.StartsWith("CONVERT(int,(", sql);
		Assert.Contains("SELECT 1", sql);
		Assert.EndsWith("),0) AS 'Value'", sql);
	}

	public override void MixedPredicates()
	{
		base.MixedPredicates();

		var visitor = new MsSqlExpressionVisitor();
		var value = new FieldIdentifier("Enabled");
		var predicate = Expression.Equal(new FieldIdentifier("Approved"), Expression.Constant(0));
		Assert.Equal("([Enabled]=1 AND [Approved]=0)", visitor.Visit(Expression.AndAlso(value, predicate)));
		Assert.Equal("([Approved]=0 AND [Enabled]=1)", visitor.Visit(Expression.AndAlso(predicate, value)));
		Assert.Equal("([Approved]=0 OR NOT ([Enabled]=1))", visitor.Visit(Expression.OrElse(predicate, Expression.Not(value))));
		var nested = Expression.OrElse(Expression.AndAlso(value, predicate), predicate);
		Assert.Equal("(([Enabled]=1 AND [Approved]=0) OR [Approved]=0)", visitor.Visit(nested));
		var comparison = visitor.Visit(Expression.Equal(nested, Expression.Constant(false)));
		Assert.Contains("CASE WHEN (([Enabled]=1 AND [Approved]=0) OR [Approved]=0) THEN 1 WHEN NOT", comparison);
		Assert.Contains("THEN 0 END)", comparison);

		var negated = Expression.Not(Expression.AndAlso(value, predicate));
		Assert.Equal("NOT (([Enabled]=1 AND [Approved]=0))", visitor.Visit(negated).Trim());
		Assert.Contains("CASE WHEN NOT (([Enabled]=1 AND [Approved]=0)) THEN 1 WHEN NOT", visitor.Visit(Expression.Equal(negated, Expression.Constant(false))));
		Assert.Contains("CASE WHEN NOT (([Enabled]=1 AND [Approved]=0)) THEN 1 WHEN NOT", visitor.Visit(Expression.Assign(value, negated)));
	}

	[Fact]
	public void BooleanValuesAndPredicates()
	{
		var visitor = new MsSqlExpressionVisitor();
		var a = new FieldIdentifier("Enabled");
		var b = new FieldIdentifier("Approved");
		var and = Expression.AndAlso(a, b);
		var or = Expression.OrElse(a, b);
		Assert.Equal("CONVERT(bit,CASE WHEN ([Enabled]=1 AND [Approved]=1) THEN 1 WHEN NOT (([Enabled]=1 AND [Approved]=1)) THEN 0 END)", visitor.Visit(and));
		Assert.Contains("[Enabled]=1 OR [Approved]=1", visitor.Visit(Expression.Assign(a, or)));
		Assert.Contains("([Enabled]=1 AND [Approved]=1) OR [Enabled]=1", visitor.Visit(Expression.OrElse(and, a)));
		Assert.EndsWith(")=0", visitor.Visit(Expression.Equal(and, Expression.Constant(false))));
		var predicate = Expression.AndAlso(Expression.Equal(a, Expression.Constant(1)), Expression.Equal(b, Expression.Constant(0)));
		Assert.Equal("([Enabled]=1) AND ([Approved]=0)", visitor.Visit(predicate));
		Assert.Equal("1 | (2 & 4)", visitor.Visit(Expression.Or(Expression.Constant(1), Expression.And(Expression.Constant(2), Expression.Constant(4)))));
	}

	[Fact]
	public void UnaryOperators()
	{
		var visitor = new MsSqlExpressionVisitor();
		var enabled = new FieldIdentifier("Enabled");
		var flags = new FieldIdentifier("Flags");
		Assert.Equal("~[Flags]", visitor.Visit(Expression.BitwiseNot(flags)));
		Assert.Equal("CONVERT(bit,1-CONVERT(bit,[Enabled]))", visitor.Visit(Expression.Not(enabled)));
		Assert.Equal("NOT ([Enabled]=1)", visitor.Visit(Expression.Not(Expression.Equal(enabled, Expression.Constant(1)))).Trim());
	}
}
