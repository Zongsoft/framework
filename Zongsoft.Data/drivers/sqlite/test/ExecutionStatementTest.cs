using System;
using System.Data;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.SQLite.Tests;

[Collection("Database")]
public sealed class ExecutionStatementTest(DatabaseFixture database)
{
	[Fact]
	public async Task OmittedAndExplicitNullUseDifferentValuesAsync()
	{
		var command = Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT COALESCE(@text, 'empty')");
		command.Parameters.Add("Topic", DataType.String, 8, "default").Alias = "@text";

		var options = new DataExecuteOptions { Strict = true };
		var cancellation = TestContext.Current.CancellationToken;

		try
		{
			Assert.Equal("default", await database.Accessor.ExecuteScalarAsync(command.QualifiedName, options, cancellation));
			Assert.Equal("empty", await database.Accessor.ExecuteScalarAsync(command.QualifiedName, [new("Topic", null)], options, cancellation));
			Assert.Equal("empty", await database.Accessor.ExecuteScalarAsync(command.QualifiedName, [new("TOPIC", DBNull.Value)], options, cancellation));
			Assert.Equal("orders", await database.Accessor.ExecuteScalarAsync(command.QualifiedName, [new("topic", "orders")], options, cancellation));
		}
		finally
		{
			Mapping.Commands.Remove(command.QualifiedName);
		}
	}

	[Fact]
	public async Task RejectInvalidInputsAndKeepCompatibleModeAsync()
	{
		var command = Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT @Topic");
		command.Parameters.Add("@Topic", DataType.String, 6);

		var options = new DataExecuteOptions { Strict = true };
		var cancellation = TestContext.Current.CancellationToken;

		try
		{
			await Assert.ThrowsAsync<ArgumentException>(nameof(DataExecuteContext.Parameters), () => ExecuteAsync([null]));
			await Assert.ThrowsAsync<ArgumentException>("@Topic", () => ExecuteAsync());
			await Assert.ThrowsAsync<ArgumentException>("@Extra", () => ExecuteAsync(new Parameter("@Extra", 1)));
			await Assert.ThrowsAsync<ArgumentException>("@topic", () => ExecuteAsync(new("@Topic", "first"), new("@topic", "last")));
			await Assert.ThrowsAsync<ArgumentException>("@Topic", () => ExecuteAsync(Parameter.Output("@Topic")));
			await Assert.ThrowsAsync<ArgumentOutOfRangeException>("@Topic", () => ExecuteAsync(new Parameter("@Topic", "toolong")));

			options.Strict = false;
			Assert.Equal("last", await ExecuteAsync(new("@Topic", "first"), new("@topic", "last"), new("@Extra", 1)));
		}
		finally
		{
			Mapping.Commands.Remove(command.QualifiedName);
		}

		Task<object> ExecuteAsync(params Parameter[] parameters) =>
			database.Accessor.ExecuteScalarAsync(command.QualifiedName, parameters, options, cancellation).AsTask();
	}

	[Fact]
	public async Task StrictExecutionEnumeratesInputsOnceAsync()
	{
		var command = Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT @Topic");
		command.Parameters.Add("@Topic", DataType.String);

		var builder = DataExecuteOptions.Parameter(nameof(IDataExecuteOptions.Strict), false);
		builder.Strict = true;
		var count = 0;

		try
		{
			var result = await database.Accessor.ExecuteScalarAsync(command.QualifiedName, GetInputs(), builder.Build(), TestContext.Current.CancellationToken);

			Assert.Equal("orders", result);
			Assert.Equal(1, count);
		}
		finally
		{
			Mapping.Commands.Remove(command.QualifiedName);
		}

		IEnumerable<Parameter> GetInputs()
		{
			count++;
			yield return new Parameter("@Topic", "orders");
		}
	}

	[Theory]
	[InlineData(DateTimeKind.Unspecified)]
	[InlineData(DateTimeKind.Local)]
	[InlineData(DateTimeKind.Utc)]
	public async Task PreserveDeclaredTypesAndDirectionsAsync(DateTimeKind kind)
	{
		var command = Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT 1");
		command.Parameters.Add("Date", DataType.Date);
		command.Parameters.Add("Clock", DataType.Time);
		command.Parameters.Add("Stamp", DataType.DateTime);
		command.Parameters.Add("Offset", DataType.DateTimeOffset);
		command.Parameters.Add("Amount", DataType.Decimal);
		command.Parameters.Add("Status", DataType.Int32);
		command.Parameters.Add("Result", DataType.String, ParameterDirection.Output);
		command.Parameters.Add("Return", DataType.Int32, ParameterDirection.ReturnValue);
		command.Parameters.Add("Counter", DataType.Int32, ParameterDirection.InputOutput);

		var day = new DateOnly(2024, 2, 29);
		var time = new TimeOnly(16, 30, 45, 123, 456);
		var stamp = day.ToDateTime(time, kind);
		var offset = new DateTimeOffset(day.ToDateTime(time), TimeSpan.FromHours(8));
		var stampParameter = new Parameter("Stamp", stamp);
		Parameter[] inputs =
		[
			new("Status", DayOfWeek.Tuesday),
			new("Date", day),
			new("Clock", time),
			stampParameter,
			new("Offset", offset),
			new("Amount", 42),
			new("Counter", 7, ParameterDirection.InputOutput),
		];

		try
		{
			var parameters = await BindAsync();

			Assert.Equal(day, parameters[0].Value);
			Assert.Equal(time, parameters[1].Value);

			Assert.Equal(DataType.DateTime, parameters[2].Type);
			Assert.Equal(kind, Assert.IsType<DateTime>(parameters[2].Value).Kind);
			Assert.Equal(offset, parameters[3].Value);
			Assert.Equal(42M, parameters[4].Value);
			Assert.Equal(2, parameters[5].Value);

			Assert.Equal(ParameterDirection.Output, parameters[6].Direction);
			Assert.Equal(ParameterDirection.ReturnValue, parameters[7].Direction);
			Assert.Equal(ParameterDirection.InputOutput, parameters[8].Direction);
			Assert.Equal(7, parameters[8].Value);

			stampParameter.Value = offset;
			await Assert.ThrowsAsync<ArgumentException>("Stamp", BindAsync);

			stampParameter.Value = null;
			parameters = await BindAsync();

			Assert.Same(DBNull.Value, parameters[2].Value);
			Assert.Equal(DataType.DateTime, parameters[2].Type);
		}
		finally
		{
			Mapping.Commands.Remove(command.QualifiedName);
		}

		async Task<ParameterExpressionCollection> BindAsync()
		{
			var cancellation = TestContext.Current.CancellationToken;
			var options = new CustomOptions { Strict = true };
			using var context = new DataExecuteContext(database.Accessor, command.QualifiedName, true, typeof(int), inputs, options);
			await using var session = context.Session;

			var builder = new ExecutionStatementBuilder();
			await using var statements = builder.BuildAsync(context, cancellation).GetAsyncEnumerator(cancellation);

			Assert.True(await statements.MoveNextAsync());
			return Assert.IsType<ExecutionStatement>(statements.Current).Parameters;
		}
	}

	private sealed class CustomOptions : DataOptionsBase, IDataExecuteOptions
	{
		public bool Strict { get; set; }
	}
}
