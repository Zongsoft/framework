using System.IO;
using System.Threading.Tasks;

using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.DuckDB.Tests;

[CollectionDefinition(nameof(ExpressionVisitorCollection), DisableParallelization = true)]
public class ExpressionVisitorCollection { }

[Collection(nameof(ExpressionVisitorCollection))]
public class ExpressionVisitorTest() : Zongsoft.Data.Tests.ExpressionVisitorTestBase(new DuckDBExpressionVisitor())
{
	[Fact]
	public void Cast()
	{
		var visitor = new DuckDBExpressionVisitor();
		Assert.Equal("CAST(42 AS integer)", visitor.Visit(new CastFunctionExpression(Expression.Constant(42), DataType.Int32)));

		var query = new SelectStatement();
		query.Select.Members.Add(Expression.Constant(42));
		var sql = visitor.Visit(new CastFunctionExpression(query, DataType.Int32));
		Assert.StartsWith("CAST((", sql);
		Assert.Contains("SELECT 42", sql);
		Assert.EndsWith(") AS integer)", sql);
	}

	[Fact]
	public async Task StatisticsAsync()
	{
		var visitor = new DuckDBExpressionVisitor();
		var cancellation = TestContext.Current.CancellationToken;
		await using var connection = DuckDBDriver.Instance.CreateConnection("DataSource=:memory:");
		await connection.OpenAsync(cancellation);
		await using var command = connection.CreateCommand();

		foreach(var function in new[] { DataAggregateFunction.Median, DataAggregateFunction.Deviation, DataAggregateFunction.DeviationPopulation, DataAggregateFunction.Variance, DataAggregateFunction.VariancePopulation })
		{
			command.CommandText = $"SELECT {Render(function)} FROM (VALUES (1), (3), (5)) AS t(Price)";
			var result = await command.ExecuteScalarAsync(cancellation);
			Assert.NotNull(result);

			if(function == DataAggregateFunction.Median)
				Assert.Equal(3, System.Convert.ToInt32(result));
		}

		Assert.StartsWith("MEDIAN(", Render(DataAggregateFunction.Median));
		Assert.StartsWith("STDDEV_SAMP(", Render(DataAggregateFunction.Deviation));
		Assert.StartsWith("STDDEV_POP(", Render(DataAggregateFunction.DeviationPopulation));
		Assert.StartsWith("VAR_SAMP(", Render(DataAggregateFunction.Variance));
		Assert.StartsWith("VAR_POP(", Render(DataAggregateFunction.VariancePopulation));

		string Render(DataAggregateFunction function) => visitor.Visit(new AggregateExpression(function, false, new FieldIdentifier("Price")));
	}

	[Fact]
	public async Task NavigationAggregateAsync()
	{
		var directory = Directory.CreateTempSubdirectory();

		try
		{
			var settings = Configuration.DuckDBConnectionSettingsDriver.Instance.GetSettings("Test", $"DataSource={Path.Combine(directory.FullName, "sales.db")}");
			await Zongsoft.Data.Tests.NavigationAggregateTest.VerifyAsync(DuckDBDriver.Instance, settings);
		}
		finally
		{
			directory.Delete(true);
		}
	}

	[Fact]
	public async Task BooleanAndBitwiseOperatorsAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		await using var connection = DuckDBDriver.Instance.CreateConnection("DataSource=:memory:");
		await connection.OpenAsync(cancellation);
		await using var command = connection.CreateCommand();
		var visitor = new DuckDBExpressionVisitor();
		var a = new FieldIdentifier("A");
		var b = new FieldIdentifier("B");
		var and = visitor.Visit(Expression.Equal(Expression.AndAlso(a, b), Expression.Constant(false)));
		var or = visitor.Visit(Expression.OrElse(a, b));
		var xor = visitor.Visit(Expression.Xor(Expression.Constant(5), Expression.Constant(3)));

		command.CommandText = $"SELECT {and}, {or}, {xor} FROM (VALUES (false, NULL), (true, NULL)) AS t(A, B) ORDER BY A";
		await using var reader = await command.ExecuteReaderAsync(cancellation);
		Assert.True(await reader.ReadAsync(cancellation));
		Assert.True(reader.GetBoolean(0));
		Assert.True(await reader.IsDBNullAsync(1, cancellation));
		Assert.Equal(6, reader.GetInt32(2));
		Assert.True(await reader.ReadAsync(cancellation));
		Assert.True(await reader.IsDBNullAsync(0, cancellation));
		Assert.True(reader.GetBoolean(1));
	}

	[Fact]
	public async Task UnaryOperatorsAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		await using var connection = DuckDBDriver.Instance.CreateConnection("DataSource=:memory:");
		await connection.OpenAsync(cancellation);
		await using var command = connection.CreateCommand();
		var visitor = new DuckDBExpressionVisitor();
		var flags = Expression.BitwiseNot(new FieldIdentifier("Flags"));
		var enabled = Expression.Not(new FieldIdentifier("Enabled"));

		command.CommandText = $"SELECT {visitor.Visit(flags)}, {visitor.Visit(Expression.And(flags, Expression.Constant(7)))}, {visitor.Visit(enabled)} FROM (VALUES (4, true)) AS t(Flags, Enabled)";
		await using var reader = await command.ExecuteReaderAsync(cancellation);
		Assert.True(await reader.ReadAsync(cancellation));
		Assert.Equal(-5, reader.GetInt32(0));
		Assert.Equal(3, reader.GetInt32(1));
		Assert.False(reader.GetBoolean(2));
	}
}
