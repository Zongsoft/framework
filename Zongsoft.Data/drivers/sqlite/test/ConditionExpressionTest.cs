using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Microsoft.Data.Sqlite;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.SQLite.Tests;

[CollectionDefinition(nameof(ConditionExpressionCollection), DisableParallelization = true)]
public class ConditionExpressionCollection { }

[Collection(nameof(ConditionExpressionCollection))]
public class ConditionExpressionTest() : Zongsoft.Data.Tests.ExpressionVisitorTestBase(new SQLiteExpressionVisitor())
{
	[Fact]
	public void Cast()
	{
		var visitor = new SQLiteExpressionVisitor();
		Assert.Equal("CAST(42 AS int)", visitor.Visit(new CastFunctionExpression(Expression.Constant(42), DataType.Int32)));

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
		var visitor = new SQLiteExpressionVisitor();

		Assert.Throws<System.NotSupportedException>(() => Render(DataAggregateFunction.Median));
		Assert.Throws<System.NotSupportedException>(() => Render(DataAggregateFunction.Deviation));
		Assert.Throws<System.NotSupportedException>(() => Render(DataAggregateFunction.DeviationPopulation));
		Assert.Throws<System.NotSupportedException>(() => Render(DataAggregateFunction.Variance));
		Assert.Throws<System.NotSupportedException>(() => Render(DataAggregateFunction.VariancePopulation));

		string Render(DataAggregateFunction function) => visitor.Visit(new AggregateExpression(function, false, new FieldIdentifier("Price")));
	}

	[Theory]
	[InlineData("CAST(Code AS Int32) = ABS(-12)", 1)]
	[InlineData("(~Flags & 7) = 3", 1)]
	[InlineData("~(Flags & 7) = -6", 2)]
	[InlineData("~Flags + 1 = -6", 3)]
	[InlineData("8 | ~Flags & 7 = 11", 1)]
	[InlineData("!Enabled = true", 3)]
	[InlineData("Enabled & Approved = false", 3)]
	[InlineData("Enabled | Approved = true AND Id = 2", 2)]
	[InlineData("Enabled & Approved = null", 2)]
	[InlineData("Enabled | Approved = null", 3)]
	[InlineData("true = (Enabled & Approved)", 1)]
	[InlineData("1 | (2 & 4) = 1 AND Id = 3", 3)]
	[InlineData("Code + '!' = '013!'", 2)]
	[InlineData("Amount - (5 - 2) = 7", 1)]
	[InlineData("Amount - -Id = 11", 1)]
	[InlineData("Amount = #MAX(Amount WHERE Enabled = 1)", 2)]
	[InlineData("Id = #COUNT(*)", 3)]
	[InlineData("Id = #COUNT(DISTINCT *)", 3)]
	[InlineData("Id = #COUNT(* WHERE Enabled = 1)", 2)]
	[InlineData("Id = 3 AND #COUNT(* WHERE Enabled = 1) = 2", 3)]
	[InlineData("#SUM(Details.Price WHERE Canceled = 0) >= 10", 1)]
	[InlineData("#COUNT(DISTINCT Details.Price WHERE Canceled = 0) = 1", 2)]
	[InlineData("#COUNT(Details.*) = 3", 1)]
	[InlineData("#COUNT(DISTINCT Details.* WHERE Canceled = 0) = 2", 1)]
	[InlineData("#COUNT(Details.*) = 0", 3)]
	[InlineData("#COUNT(Details.* WHERE Canceled = 0) = 1", 2)]
	[InlineData("#COUNT(Details.* WHERE Canceled = 1) > #COUNT(Details.Price WHERE Canceled = 1)", 1)]
	[InlineData("Details EXISTS (Price = 15)", 1)]
	[InlineData("Details NOT EXISTS (Price > 0)", 3)]
	[InlineData("Details EXISTS (Price IN [10,15]) AND Amount BETWEEN (5~15)", 1)]
	public async Task FilterAsync(string text, int expected)
	{
		var statement = Create();
		var criteria = Condition.Expression.Parse(text).Bind();
		var original = criteria.ToString("X");
		statement.Where = statement.Where(criteria, new Aliaser());
		Assert.Equal(original, criteria.ToString("X"));
		Assert.Equal([expected], await ExecuteAsync(statement));
	}

	[Theory]
	[InlineData("@Value = Approved", 2, 3)]
	[InlineData("Approved = @Value", 2, 3)]
	[InlineData("@Value != Approved", 1)]
	[InlineData("Approved != @Value", 1)]
	[InlineData("null != Approved", 1)]
	public async Task NullComparisonAsync(string text, params int[] expected)
	{
		var statement = Create();
		var condition = Condition.Expression.Parse(text).Bind(new Zongsoft.Collections.Parameters { ["Value"] = null });
		statement.Where = statement.Where(condition, new Aliaser());
		Assert.Equal(expected, await ExecuteAsync(statement));
	}

	[Fact]
	public async Task UpdateAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var mapping = new Mapping();
		var sales = new DataEntity(null, "Sales");
		sales.Property("Id", DataType.Int32).Property("Flags", DataType.Int32).Property("Enabled", DataType.Boolean).Property("Approved", DataType.Boolean);
		sales.SetKey("Id");
		mapping.Entities.Add(sales);

		var settings = Configuration.SQLiteConnectionSettingsDriver.Instance.GetSettings("Test", $"Database={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=false");
		await using var connection = SQLiteDriver.Instance.CreateConnection(settings.Value);
		await connection.OpenAsync(cancellation);
		await using var command = connection.CreateCommand();
		command.CommandText = "CREATE TABLE Sales(Id INTEGER PRIMARY KEY, Flags INTEGER, Enabled INTEGER, Approved INTEGER); INSERT INTO Sales VALUES (1,4,1,NULL),(2,5,0,NULL);";
		await command.ExecuteNonQueryAsync(cancellation);

		DataEnvironment.Drivers.Add(SQLiteDriver.Instance);

		try
		{
			await using var accessor = new DataAccessorProvider().Create("Test", new DataAccessOptions([settings], mapping: mapping));
			var data = new { Flags = ~Operand.Field("Flags"), Enabled = !Operand.Field("Enabled") };
			var criteria = Condition.Expression.Parse("(~Flags & 7) = 3").Bind();
			Assert.Equal(1, await accessor.UpdateAsync("Sales", data, criteria, cancellation));
			command.CommandText = "SELECT COUNT(*) FROM Sales WHERE Id = 1 AND Flags = -5 AND Enabled = 0";
			Assert.Equal(1L, await command.ExecuteScalarAsync(cancellation));

			var enabled = Operand.Field("Enabled");
			var approved = Operand.Field("Approved");
			var flags = Operand.Field("Flags");
			var update = new { Enabled = enabled & approved, Approved = approved | Operand.Constant<bool?>(true), Flags = flags | ((Operand)2 & (Operand)4) };
			Assert.Equal(2, await accessor.UpdateAsync("Sales", update, Condition.Expression.Parse("Enabled & Approved = false").Bind(), cancellation));
			command.CommandText = "SELECT COUNT(*) FROM Sales WHERE Enabled = 0 AND Approved = 1 AND Flags IN (-5,5)";
			Assert.Equal(2L, await command.ExecuteScalarAsync(cancellation));

			Assert.Equal(2, await accessor.UpdateAsync("Sales", new { Enabled = approved & Operand.Constant<bool?>(null) }, Condition.Equal("Approved", true), cancellation));
			command.CommandText = "SELECT COUNT(*) FROM Sales WHERE Enabled IS NULL";
			Assert.Equal(2L, await command.ExecuteScalarAsync(cancellation));
		}
		finally
		{
			DataEnvironment.Drivers.Remove(SQLiteDriver.Instance);
		}
	}

	[Fact]
	public Task NavigationAggregateAsync()
	{
		var settings = Configuration.SQLiteConnectionSettingsDriver.Instance.GetSettings("Test", $"Database={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=false");
		return Zongsoft.Data.Tests.NavigationAggregateTest.VerifyAsync(SQLiteDriver.Instance, settings);
	}

	[Fact]
	public async Task HavingAsync()
	{
		var statement = Create();
		statement.GroupBy = new GroupByClause();
		statement.GroupBy.Keys.Add(statement.Table.CreateField("Id"));
		statement.GroupBy.Having = statement.Where(Condition.Expression.Parse("#SUM(Amount) > 25").Bind(), new Aliaser(), false);
		Assert.Equal([3], await ExecuteAsync(statement));
	}

	[Fact]
	public async Task CountHavingAsync()
	{
		var statement = Create();
		var enabled = statement.Table.CreateField("Enabled");
		statement.Select.Members.Clear();
		statement.Select.Members.Add(enabled);
		statement.GroupBy = new GroupByClause();
		statement.GroupBy.Keys.Add(enabled);
		statement.GroupBy.Having = statement.Where(Condition.Expression.Parse("#COUNT(*) = 2").Bind(), new Aliaser(), false);
		Assert.Equal([1], await ExecuteAsync(statement));
	}

	[Fact]
	public void CountRelatedRows()
	{
		var statement = Create();
		var criteria = Condition.Expression.Parse("#COUNT(Details.*) > 1").Bind();
		var comparison = Assert.IsType<BinaryExpression>(statement.Where(criteria, new Aliaser()));
		var query = Assert.IsAssignableFrom<SelectStatement>(comparison.Left);
		Assert.Null(query.Paging);
		var count = Assert.IsType<AggregateExpression>(Assert.Single(query.Select.Members));
		Assert.Equal(DataAggregateFunction.Count, count.Function);
		Assert.False(count.Distinct);
		Assert.Null(count.Alias);
		Assert.Equal("*", Assert.IsType<LiteralExpression>(Assert.Single(count.Arguments)).Text);
		Assert.Throws<DataException>(() => statement.Where(criteria, new Aliaser(), false));
		Assert.Throws<DataException>(() => statement.Where(Condition.Expression.Parse("#COUNT(Details.Items.*) > 0").Bind(), new Aliaser()));
	}

	[Fact]
	public void Translation()
	{
		var statement = Create();
		var criteria = Condition.Equal("Amount", Range.Create(10, 20));
		var xor = statement.Where(Condition.Expression.Parse("Flags ^ 3 = 1").Bind(), new Aliaser());
		Assert.Throws<NotSupportedException>(() => new SQLiteExpressionVisitor().Visit(xor));
		var expression = Assert.IsType<BinaryExpression>(statement.Where(criteria, new Aliaser()));
		Assert.Equal(Operator.Between, expression.Operator);
		Assert.Equal(ConditionOperator.Equal, criteria.Operator);
		var direct = Assert.IsType<BinaryExpression>(statement.Where(Condition.Equal("Amount", 10), new Aliaser()));
		var wrapped = Assert.IsType<BinaryExpression>(statement.Where(new Condition("Amount", Operand.Constant(10)), new Aliaser()));
		Assert.Equal(Assert.IsType<ParameterExpression>(direct.Right).Type, Assert.IsType<ParameterExpression>(wrapped.Right).Type);
		Assert.Throws<DataException>(() => statement.Where(Condition.Expression.Parse("#SUM(Details.Items.Price) > 0").Bind(), new Aliaser()));
		Assert.Throws<DataException>(() => statement.Where(Condition.Expression.Parse("#SUM(Amount WHERE Enabled = 1) > 0").Bind(), new Aliaser(), false));
		Assert.Throws<DataException>(() => statement.Where(Condition.Expression.Parse("#COUNT(* WHERE Enabled = 1) > 0").Bind(), new Aliaser(), false));
	}

	private static SelectStatement Create()
	{
		var mapping = new Mapping();
		var sales = new DataEntity(null, "Sales");
		sales.Property("Id", DataType.Int32).Property("Code", DataType.String).Property("Amount", DataType.Int32).Property("Enabled", DataType.Boolean)
			.Property("Approved", DataType.Boolean).Property("Flags", DataType.Int32);
		var details = sales.Properties.Complex("Details", "Lines");
		details.Multiplicity = DataAssociationMultiplicity.Many;
		details.Links = [new DataAssociationLink(details, "SaleId", "Id")];
		details.Constraints = [
			new DataAssociationConstraint("Enabled", DataAssociationConstraintActor.Principal, 1),
			new DataAssociationConstraint("Visible", DataAssociationConstraintActor.Foreign, 1),
		];
		mapping.Entities.Add(sales);
		mapping.Entities.Add(new DataEntity(null, "Lines").Property("SaleId", DataType.Int32).Property("Price", DataType.Int32)
			.Property("Canceled", DataType.Int32).Property("Visible", DataType.Int32));
		var statement = new SelectStatement(sales);
		statement.Select.Members.Add(statement.Table.CreateField("Id"));
		return statement;
	}

	private static async Task<List<int>> ExecuteAsync(SelectStatement statement)
	{
		await using var connection = new SqliteConnection("Data Source=:memory:");
		await connection.OpenAsync();
		await using var command = connection.CreateCommand();
		command.CommandText = """
			CREATE TABLE Sales(Id INTEGER, Code TEXT, Amount INTEGER, Enabled INTEGER, Flags INTEGER, Approved INTEGER);
			CREATE TABLE Lines(SaleId INTEGER, Price INTEGER, Canceled INTEGER, Visible INTEGER);
			INSERT INTO Sales VALUES (1,'012',10,1,4,1), (2,'013',20,1,5,NULL), (3,'014',30,0,6,NULL);
			INSERT INTO Lines VALUES (1,10,0,1), (1,15,0,1), (1,NULL,1,1), (2,4,0,1), (2,15,0,0), (2,12,1,1), (3,15,0,1);
			""";
		await command.ExecuteNonQueryAsync();

		command.CommandText = new SQLiteExpressionVisitor().Visit(statement);
		foreach(var parameter in statement.Parameters)
			command.Parameters.AddWithValue("@" + parameter.Name, parameter.Value ?? DBNull.Value);

		var result = new List<int>();
		await using var reader = await command.ExecuteReaderAsync();
		while(await reader.ReadAsync())
			result.Add(reader.GetInt32(0));

		return result;
	}
}
