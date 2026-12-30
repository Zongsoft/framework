using System;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

public abstract class ExpressionVisitorTestBase(ExpressionVisitorBase visitor, bool singleResult = false, string aggregateSuffix = "")
{
	[Fact]
	public void FunctionArguments()
	{
		Assert.Equal("F()", visitor.Visit(MethodExpression.Function("F", (IExpression[])null)));
		var concat = MethodExpression.Function(Functions.Concat, new FieldIdentifier("A"), new FieldIdentifier("B"));
		Assert.StartsWith("concat(", visitor.Visit(concat), StringComparison.OrdinalIgnoreCase);

		var query = new SelectStatement();
		query.Select.Members.Add(Expression.Constant(42));
		var sql = visitor.Visit(MethodExpression.Function("F", query));
		Assert.StartsWith("F((", sql);
		Assert.Contains("SELECT 42", sql);
		Assert.EndsWith("))", sql);
	}

	[Fact]
	public void CastRelatedCount()
	{
		var mapping = new Mapping();
		var sale = new DataEntity(null, "Sales");
		sale.Property("Id", DataType.Int32);
		mapping.Entities.Add(sale);
		var lines = new DataEntity(null, "Lines");
		lines.Property("SaleId", DataType.Int32);
		mapping.Entities.Add(lines);
		var details = sale.Properties.Complex("Details", "Lines");
		details.Multiplicity = DataAssociationMultiplicity.Many;
		details.Links = [new(details, "SaleId", "Id")];

		var query = new SelectStatement(sale);
		query.Select.Members.Add(query.Table.CreateField("Id"));
		query.Where = query.Where(Condition.Expression.Parse("CAST(#COUNT(Details.*) AS Int32) > 1").Bind(), new Aliaser());
		var sql = visitor.Visit(query);
		Assert.Matches(@"(?:CAST\(|CONVERT\(int,)\((?:coalesce\(\()?\s*SELECT COUNT\(\*\)", sql);
		Assert.Contains("SaleId", sql);
		Assert.DoesNotContain("LIMIT 1", sql);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void DistinctProjection(bool multiple)
	{
		var entity = new DataEntity(null, "Sales");
		entity.Property("Id", DataType.Int32).Property("Store", DataType.Int32).Property("Amount", DataType.Int32);
		entity.SetKey("Id");
		var query = new SelectStatement(entity) { Paging = singleResult ? Paging.Limit(5) : Paging.Page(1, 5) };
		query.Select.IsDistinct = true;
		query.Select.Members.Add(query.Table.CreateField("Store"));

		if(multiple)
			query.Select.Members.Add(query.Table.CreateField("Amount"));

		query.Where = Expression.GreaterThan(query.Table.CreateField("Amount"), Expression.Constant(42));
		query.OrderBy = new OrderByClause();
		query.OrderBy.Add(query.Table.CreateField("Store"));
		var sql = visitor.Visit(query);
		var parts = sql.Split("SELECT DISTINCT ");
		Assert.Equal(singleResult ? 2 : 3, parts.Length);
		Assert.Equal(!singleResult, parts[0].Contains("COUNT(*)"));
		Assert.Equal(2, sql.Split("ORDER BY").Length);

		foreach(var part in parts.AsSpan(1))
		{
			var projection = part[..part.IndexOf(" FROM ", StringComparison.Ordinal)];
			Assert.Contains("Store", projection);
			Assert.Equal(multiple, projection.Contains("Amount"));
			Assert.DoesNotContain("Id", projection);
			Assert.Contains("42", part);
		}
	}

	[Fact]
	public void GroupedAggregates()
	{
		var entity = new DataEntity(null, "Sales");
		var price = entity.Properties.Simplex("Price", DataType.Int32, true);
		var statement = new AggregateStatement(entity);
		statement.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Average, false, statement.Table.CreateField(price)));
		Assert.Contains($"AVG{aggregateSuffix}(", visitor.Visit(statement), StringComparison.OrdinalIgnoreCase);

		var query = new SelectStatement(entity) { GroupBy = new GroupByClause() };
		var store = new JoinClause("Store", new TableIdentifier(new DataEntity(null, "Stores"), "S"), JoinType.Left);
		store.Conditions.Add(Expression.Equal(query.Table.CreateField("StoreId"), store.CreateField("Id")));
		query.From.Add(store);
		var key = store.CreateField("Code");
		query.Select.Members.Add(key);
		query.GroupBy.Keys.Add(key);
		var value = query.Table.CreateField(price);
		query.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Count, false, value));
		query.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Sum, false, value));
		query.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Average, true, value) { Alias = "Mean" });
		query.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Minimum, false, value));
		query.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Maximum, false, value));
		var sql = visitor.Visit(query);
		Assert.Contains("LEFT JOIN", sql);
		Assert.Contains("GROUP BY S.", sql);
		Assert.Contains("COUNT(T.", sql);
		Assert.Contains($"AVG{aggregateSuffix}(DISTINCT ", sql, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("Mean", sql);
		Assert.DoesNotContain("COALESCE", sql, StringComparison.OrdinalIgnoreCase);

		foreach(var function in new[] { "SUM", "MIN", "MAX" })
			Assert.Contains($"{function}{aggregateSuffix}(T.", sql, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public virtual void MixedPredicates()
	{
		var value = new FieldIdentifier("Enabled");
		var predicate = Expression.Equal(new FieldIdentifier("Approved"), Expression.Constant(0));
		var left = Expression.AndAlso(value, predicate);
		var right = Expression.AndAlso(predicate, value);

		foreach(var expression in new[] { left, right, Expression.OrElse(value, predicate), Expression.OrElse(predicate, value) })
		{
			var sql = visitor.Visit(expression);
			Assert.Contains("Enabled", sql);
			Assert.Contains("Approved", sql);
			Assert.Contains(expression.Operator == Operator.AndAlso ? " AND " : " OR ", sql);
			Assert.DoesNotContain("=0=1", sql);
		}

		var comparison = visitor.Visit(Expression.Equal(Expression.Not(Expression.OrElse(left, right)), Expression.Constant(false)));
		Assert.Contains("NOT", comparison);
		Assert.Contains(" OR ", comparison);
		Assert.Contains(" AND ", comparison);
		Assert.DoesNotContain("=0=1", comparison);
	}

	[Fact]
	public void RepeatedNavigation()
	{
		var mapping = new Mapping();
		var order = new DataEntity(null, "Orders");
		order.Property("Id", DataType.Int32);
		var link = new DataEntity(null, "Links");
		link.Property("OrderId", DataType.Int32).Property("UserId", DataType.Int32);
		var user = new DataEntity(null, "Users");
		user.Property("Id", DataType.Int32).Property("Nickname", DataType.String);
		mapping.Entities.Add(order);
		mapping.Entities.Add(link);
		mapping.Entities.Add(user);
		var owner = order.Properties.Complex("Owner", "Links:Contact");
		owner.Links = [new(owner, "OrderId", "Id")];
		var contact = link.Properties.Complex("Contact", "Users");
		contact.Links = [new(contact, "Id", "UserId")];

		var query = new SelectStatement(order);
		var aliaser = new Aliaser();
		var source = query.From("Owner.Nickname", aliaser, null, out var property);
		query.Select.Members.Add(source.CreateField(property));
		query.Where = query.Where(Condition.Equal("Owner.Nickname", "Alex"), aliaser);
		var sql = visitor.Visit(query);
		var column = source.Alias + "." + visitor.Dialect.GetIdentifier("Nickname");
		Assert.Equal(3, sql.Split(" JOIN ").Length);
		Assert.Equal(3, sql.Split(column).Length);
	}

	[Fact]
	public virtual void CommonTableJoin()
	{
		var query = new SelectStatement(new DataEntity(null, "Sales"));
		var lines = new SelectStatement(new DataEntity(null, "Lines"), "L");
		var common = new CommonTableExpression("FilteredLines", lines);
		query.With = new() { common };
		var join = new JoinClause("Details", common, JoinType.Left);
		join.Conditions.Add(Expression.Equal(query.Table.CreateField("Id"), join.CreateField("SaleId")));
		query.From.Add(join);
		var sql = visitor.Visit(query);
		Assert.Contains("WITH FilteredLines", sql);
		Assert.Contains("LEFT JOIN FilteredLines AS L ON", sql);
		Assert.Contains("SaleId", sql);
	}
}
