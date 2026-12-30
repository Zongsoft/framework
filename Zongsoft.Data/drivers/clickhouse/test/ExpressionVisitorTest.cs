using System;
using System.Data;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.ClickHouse.Tests;

public class ExpressionVisitorTest() : Zongsoft.Data.Tests.ExpressionVisitorTestBase(new ClickHouseExpressionVisitor(), singleResult: true, aggregateSuffix: "OrNull")
{
	[Fact]
	public void CharacterConstants()
	{
		var visitor = new ClickHouseExpressionVisitor();
		Assert.Equal("'A'", visitor.Visit(Expression.Constant('A')));
		Assert.Equal("'\\''", visitor.Visit(Expression.Constant('\'')));
		Assert.Equal("'\\\\'", visitor.Visit(Expression.Constant('\\')));
	}

	[Fact]
	public void Statistics()
	{
		var visitor = new ClickHouseExpressionVisitor();

		Assert.StartsWith("quantileExactInclusiveOrNull(0.5)(", Render(DataAggregateFunction.Median));
		Assert.StartsWith("ifNotFinite(stddevSampOrNull(", Render(DataAggregateFunction.Deviation));
		Assert.StartsWith("stddevPopOrNull(", Render(DataAggregateFunction.DeviationPopulation));
		Assert.StartsWith("ifNotFinite(varSampOrNull(", Render(DataAggregateFunction.Variance));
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

	[Theory]
	[InlineData(Functions.Length, "lengthUTF8")]
	[InlineData(Functions.Lower, "lowerUTF8")]
	[InlineData(Functions.Upper, "upperUTF8")]
	[InlineData(Functions.Reverse, "reverseUTF8")]
	[InlineData(Functions.TrimStart, "trimLeft")]
	[InlineData(Functions.TrimEnd, "trimRight")]
	[InlineData(Functions.Day, "toDayOfMonth")]
	[InlineData(Functions.Month, "toMonth")]
	[InlineData(Functions.Week, "toWeek")]
	[InlineData(Functions.Hour, "toHour")]
	[InlineData(Functions.Minute, "toMinute")]
	[InlineData(Functions.Second, "toSecond")]
	[InlineData(Functions.Ceiling, "ceil")]
	[InlineData("toStartOfMonth", "toStartOfMonth")]
	public void ScalarFunctions(string name, string expected)
	{
		var visitor = new ClickHouseExpressionVisitor();
		Assert.Equal($"{expected}(`X`)", visitor.Visit(MethodExpression.Function(name, new FieldIdentifier("X"))));
	}

	[Fact]
	public void ParameterTypes()
	{
		var visitor = new ClickHouseExpressionVisitor();
		Assert.Equal("{amount:Decimal(38,5)}", visitor.Visit(new ParameterExpression("amount", DataType.Decimal, 23.01234m)));
		Assert.Equal("{enabled:Bool}", visitor.Visit(new ParameterExpression("enabled", DataType.Boolean, true)));
		Assert.Equal("{text:String}", visitor.Visit(new ParameterExpression("text", DataType.StringFixedLength, "A")));
		Assert.Equal("{items:Array(Int32)}", visitor.Visit(new ParameterExpression("items", DataType.Get("int[]"), new[] { 1, 2 })));
		Assert.Equal("{day:Date}", visitor.Visit(new ParameterExpression("day", DataType.Date, DateTime.UnixEpoch)));
		Assert.Equal("{instant:DateTime64(7,'UTC')}", visitor.Visit(new ParameterExpression("instant", DataType.DateTimeOffset, DateTimeOffset.UnixEpoch)));
	}

	[Fact]
	public void UnsupportedSequences()
	{
		var visitor = new ClickHouseExpressionVisitor();
		Assert.Throws<DataException>(() => visitor.Visit(SequenceExpression.Next("Number")));
		Assert.Throws<DataException>(() => visitor.Visit(SequenceExpression.Current("Number")));
	}

	[Fact]
	public void NamedCommandsRequireTextAndInputs()
	{
		var visitor = new ClickHouseExpressionVisitor();
		var procedure = new DataCommand(null, "Totals") { Type = DataCommandType.Procedure };
		Assert.Throws<NotSupportedException>(() => visitor.Visit(new ExecutionStatement(procedure)));
		var statement = new ExecutionStatement(new DataCommand(null, "Totals"));
		statement.Parameters.Add("count", DataType.Int32, ParameterDirection.Output);
		Assert.Throws<NotSupportedException>(() => visitor.Visit(statement));
	}

	[Fact]
	public void NestedQuerySettingsAndPaging()
	{
		var visitor = new ClickHouseExpressionVisitor();
		var entity = new DataEntity(null, "Sales") { Alias = "Analytics.Sales" };
		var inner = new SelectStatement(entity, "Rows");
		inner.Select.Members.Add(new CastFunctionExpression(inner.Table.CreateField("Amount"), DataType.Int32) { Alias = "Total" });
		var join = new JoinClause("Store", new TableIdentifier(new DataEntity(null, "Stores"), "S"), JoinType.Left);
		join.Conditions.Add(Expression.Equal(inner.Table.CreateField("StoreId"), join.CreateField("Id")));
		inner.From.Add(join);
		var query = new SelectStatement { Paging = Paging.Page(100001, 50000) };
		query.From.Add(inner);
		var sql = visitor.Visit(query);
		Assert.Contains("`Analytics`.`Sales` AS T", sql);
		Assert.Contains("LIMIT 50000 OFFSET 5000000000 SETTINGS join_use_nulls = 1, cast_keep_nullable = 1", sql);
		Assert.Equal(2, sql.Split("SETTINGS").Length);
		Assert.DoesNotContain("SETTINGS", visitor.Visit(new SelectStatement(entity)));
	}

	[Fact]
	public void Cast()
	{
		var visitor = new ClickHouseExpressionVisitor();
		var field = new FieldIdentifier("Price");
		Assert.Equal("CAST(`Price` AS Array(Int32))", visitor.Visit(new CastFunctionExpression(field, DataType.Get("int[]"))));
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
		Assert.Contains(" SETTINGS join_use_nulls = 1", visitor.Visit(query));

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
