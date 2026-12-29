using System;
using System.Data;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.SQLite.Tests;

[Collection("Database")]
public sealed class ExecutionStatementTest(DatabaseFixture database)
{
	[Fact]
	public async Task OmittedAndExplicitNullUseDifferentValuesAsync()
	{
		var command = database.Accessor.Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT COALESCE(@text, 'empty')");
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
			database.Accessor.Mapping.Commands.Remove(command.QualifiedName);
		}
	}

	[Fact]
	public async Task RejectInvalidInputsAndKeepCompatibleModeAsync()
	{
		var command = database.Accessor.Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT @Topic");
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
			database.Accessor.Mapping.Commands.Remove(command.QualifiedName);
		}

		Task<object> ExecuteAsync(params Parameter[] parameters) =>
			database.Accessor.ExecuteScalarAsync(command.QualifiedName, parameters, options, cancellation).AsTask();
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecutionEnumeratesInputsOnceAsync(bool strict)
	{
		var command = database.Accessor.Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT @Topic");
		command.Parameters.Add("@Topic", DataType.String);

		var builder = DataExecuteOptions.Parameter(nameof(IDataExecuteOptions.Strict), false);
		builder.Strict = strict;
		var count = 0;

		try
		{
			var result = await database.Accessor.ExecuteScalarAsync(command.QualifiedName, GetInputs(), builder.Build(), TestContext.Current.CancellationToken);

			Assert.Equal("orders", result);
			Assert.Equal(1, count);
		}
		finally
		{
			database.Accessor.Mapping.Commands.Remove(command.QualifiedName);
		}

		IEnumerable<Parameter> GetInputs()
		{
			count++;
			yield return new Parameter("@Topic", "orders");
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task AnonymousAliasUsesSameParameterForInputAndOutputAsync(bool strict, bool preset)
	{
		var sql = preset ? "SELECT @Tenant * 100 + @p1" : "SELECT @p1";
		var command = database.Accessor.Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, sql);
		command.Parameters.Add("Amount", DataType.Int32, ParameterDirection.InputOutput).Alias = "?";
		var input = new Parameter("AMOUNT", 17, ParameterDirection.InputOutput);
		var cancellation = TestContext.Current.CancellationToken;

		try
		{
			using var context = new DataExecuteContext(database.Accessor, command.QualifiedName, true, typeof(int), [input], new DataExecuteOptions { Strict = strict });
			await using var session = context.Session;
			var builder = preset ? new TenantStatementBuilder() : new ExecutionStatementBuilder();
			await using var statements = builder.BuildAsync(context, cancellation).GetAsyncEnumerator(cancellation);
			Assert.True(await statements.MoveNextAsync());
			var statement = Assert.IsType<ExecutionStatement>(statements.Current);

			if(preset)
				Assert.Equal(42, statement.Parameters["@Tenant"].Value);

			var parameter = statement.Parameters[^1];
			Assert.Equal("p1", parameter.Name);
			Assert.Equal(ParameterDirection.InputOutput, parameter.Direction);
			Assert.Equal(17, parameter.Value);

			// SQLite 只支持输入参数，用同名参数模拟提供程序写回 86。
			statement.Parameters[^1] = new ParameterExpression(parameter.Name, parameter.Type, 86);
			await new DataExecuteExecutor().ExecuteAsync(context, statement, cancellation);
			Assert.Equal(preset ? 4286L : 86L, context.Result);
			Assert.Equal(86, input.Value);
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }
	}

	[Fact]
	public async Task UndeclaredInputCannotOverrideBuilderParameterAsync()
	{
		var command = database.Accessor.Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT @Tenant * 100 + @Amount");
		command.Parameters.Add("@Amount", DataType.Int32);
		var cancellation = TestContext.Current.CancellationToken;

		try
		{
			using var context = new DataExecuteContext(database.Accessor, command.QualifiedName, true, typeof(int), [new("@Tenant", 31), new("@Amount", 17)]);
			await using var session = context.Session;
			await using var statements = new TenantStatementBuilder().BuildAsync(context, cancellation).GetAsyncEnumerator(cancellation);
			Assert.True(await statements.MoveNextAsync());
			await new DataExecuteExecutor().ExecuteAsync(context, Assert.IsType<ExecutionStatement>(statements.Current), cancellation);
			Assert.Equal(4217L, context.Result);
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExplicitPrefixesDisambiguateAnonymousParameterAsync(bool strict)
	{
		var command = database.Accessor.Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT @p1 * 100 + :p1");
		var first = command.Parameters.Add("Amount", DataType.Int32);
		first.Alias = "?";
		command.Parameters.Add("Other", DataType.Int32).Alias = ":p1";

		try
		{
			await Assert.ThrowsAsync<InvalidOperationException>(ExecuteAsync);
			first.Alias = "@p1";
			Assert.Equal(1742L, await ExecuteAsync());
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }

		Task<object> ExecuteAsync() => database.Accessor.ExecuteScalarAsync(command.QualifiedName,
			[new("Amount", 17), new("Other", 42)], new DataExecuteOptions { Strict = strict }, TestContext.Current.CancellationToken).AsTask();
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RejectPhysicalAliasesDifferingOnlyByCaseAsync(bool strict)
	{
		var command = database.Accessor.Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT @A * 100 + @a");
		command.Parameters.Add("First", DataType.Int32).Alias = "@A";
		command.Parameters.Add("Second", DataType.Int32).Alias = "@a";

		try
		{
			await Assert.ThrowsAsync<ArgumentException>(() => database.Accessor.ExecuteScalarAsync(command.QualifiedName,
				[new("First", 17), new("Second", 42)], new DataExecuteOptions { Strict = strict }, TestContext.Current.CancellationToken).AsTask());
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }
	}

	[Theory]
	[InlineData(DateTimeKind.Unspecified)]
	[InlineData(DateTimeKind.Local)]
	[InlineData(DateTimeKind.Utc)]
	public async Task PreserveDeclaredTypesAndDirectionsAsync(DateTimeKind kind)
	{
		var command = database.Accessor.Mapping.Commands.Add($"Bind{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT 1");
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
			database.Accessor.Mapping.Commands.Remove(command.QualifiedName);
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

	private sealed class TenantStatementBuilder : ExecutionStatementBuilder
	{
		protected override ExecutionStatement CreateStatement(DataExecuteContext context)
		{
			var statement = base.CreateStatement(context);
			statement.Parameters.Add(new ParameterExpression("@Tenant", DataType.Int32, 42));
			return statement;
		}
	}

	private sealed class CustomOptions : DataOptionsBase, IDataExecuteOptions
	{
		public bool Strict { get; set; }
	}
}
