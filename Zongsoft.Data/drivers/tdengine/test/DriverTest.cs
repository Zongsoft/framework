using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

using TDengine.Driver;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.TDengine.Tests;

[CollectionDefinition(nameof(DriverTest), DisableParallelization = true)]
[Collection(nameof(DriverTest))]
[Trait("Category", "Unit")]
public sealed class DriverTest() : Zongsoft.Data.Tests.ExpressionVisitorTestBase(new TDengineExpressionVisitor(), singleResult: true)
{
	[Fact]
	public void SelectParameters()
	{
		var query = new SelectStatement(new DataEntity(null, "Sales")) { GroupBy = new GroupByClause() };
		var store = query.Table.CreateField("StoreId");
		query.GroupBy.Keys.Add(store);
		query.Select.Members.Add(store);
		var minimum = Expression.Parameter(2);
		var start = Expression.Parameter(42);
		query.Parameters.Add(minimum);
		query.Parameters.Add(start);
		query.GroupBy.Having = Expression.GreaterThan(new AggregateExpression(DataAggregateFunction.Count, false, Expression.Literal("*")), minimum);
		query.Where = Expression.GreaterThan(query.Table.CreateField("Id"), start);

		using var command = TDengineDriver.Instance.CreateCommand(null, query);
		Assert.Equal(2, command.Parameters.Count);
		Assert.Equal(42, command.Parameters[0].Value);
		Assert.Equal(2, command.Parameters[1].Value);
	}

	[Fact]
	public void InsertParameters_KeepDataAndTagClassification()
	{
		var entity = new DataEntity(null, "Sales");
		var amount = entity.Properties.Simplex("Amount", DataType.Int32, false);
		var store = entity.Properties.Simplex("StoreId", DataType.Int32, false);
		store.Hint = "Tag";
		var insert = new InsertStatement(entity, null);
		insert.Fields.Add(insert.Table.CreateField(amount));
		insert.Fields.Add(insert.Table.CreateField(store));
		var data = Expression.Parameter(insert.Fields[0], 42);
		var tag = Expression.Parameter(insert.Fields[1], 88);
		insert.Values.Add(data);
		insert.Values.Add(tag);
		insert.Parameters.Add(data);
		insert.Parameters.Add(tag);

		using var command = TDengineDriver.Instance.CreateCommand(null, insert);
		Assert.Equal(2, command.Parameters.Count);
		Assert.Equal("@p1", command.Parameters[0].ParameterName);
		Assert.Equal("$p2", command.Parameters[1].ParameterName);
	}

	[Fact]
	public void RepeatedParameters()
	{
		var entity = new DataEntity(null, "Sales");

		foreach(var query in new SelectStatementBase[] { new SelectStatement(entity), new AggregateStatement(entity), new ExistStatement(entity) })
		{
			var value = Expression.Parameter(42);
			query.Parameters.Add(value);
			query.Where = ConditionExpression.And(
				Expression.GreaterThan(query.Table.CreateField("Id"), value),
				Expression.LessThan(query.Table.CreateField("StoreId"), value));

			using var command = TDengineDriver.Instance.CreateCommand(null, query);
			Assert.Single(query.Parameters);
			Assert.Equal(2, command.Parameters.Count);
			Assert.Equal(42, command.Parameters[0].Value);
			Assert.Equal(42, command.Parameters[1].Value);
		}
	}

	[Fact]
	public async Task SelectParameters_PreserveAnchorAndBindTagAsync()
	{
		var entity = new DataEntity(null, "Sales");
		var property = entity.Properties.Simplex("StoreId", DataType.Int32, false);
		property.Hint = "Tag";
		var query = new SelectStatement(entity);
		var store = query.Table.CreateField(property);
		var tag = Expression.Parameter(store, 88);
		var parent = query.Parameters.Add("ParentId", DataType.Int32);
		query.Parameters.Add(tag);
		query.Where = ConditionExpression.And(
			Expression.Equal(store, tag),
			Expression.Equal(query.Table.CreateField("Id"), parent));

		await using var command = TDengineDriver.Instance.CreateCommand(null, query);

		Assert.Equal("ParentId", parent.Name);
		Assert.Equal("p1", tag.Name);

		command.Parameters["ParentId"].Value = 42;
		await VerifyQueryAsync(command);
	}

	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	public async Task ReadOnlyTextBindsInPlaceholderOrderAsync(bool strict, bool alias)
	{
		DataEnvironment.Drivers.Add(TDengineDriver.Instance);

		try
		{
			var cancellation = TestContext.Current.CancellationToken;
			var settings = Configuration.TDengineConnectionSettingsDriver.Instance.GetSettings("Probe", "Database=Probe");
			var mapping = new Mapping();
			await using var access = new DataAccessor(settings.Name, new DataAccessOptions([settings], mapping: mapping));
			var prober = Assert.Single(access.Explorer.Probers);
			var script = "SELECT * FROM meters WHERE a=? AND b=? --?";

			var placeholder = alias ? "?" : null;
			var procedure = await prober.ProbeAsync(DataCommandMutability.None, script,
				[new("Store", DataType.Int32) { Alias = placeholder }, new("Amount", DataType.Int32) { Alias = placeholder }], cancellation);

			Assert.Empty((await prober.ProbeAsync(script, cancellation)).Parameters);
			Assert.Null(procedure.Result);
			Assert.Equal("Store", procedure.Parameters[0].Name);
			Assert.Equal("Amount", procedure.Parameters[1].Name);

			var command = mapping.Commands.Script(prober.Driver, script, procedure);
			using var context = new DataExecuteContext(access, command.QualifiedName, true, typeof(int),
				[new Parameter("Amount", 42), new Parameter("Store", 88)], new DataExecuteOptions { Strict = strict });
			await using var session = context.Session;
			await using var iterator = new TDengineExecutionStatementBuilder().BuildAsync(context, cancellation).GetAsyncEnumerator(cancellation);

			Assert.True(await iterator.MoveNextAsync());

			await using var native = TDengineDriver.Instance.CreateCommand(context, iterator.Current);

			Assert.Equal(alias ? "p1" : "Store", native.Parameters[0].ParameterName);
			Assert.Equal(alias ? "p2" : "Amount", native.Parameters[1].ParameterName);

			await VerifyQueryAsync(native);
		}
		finally
		{
			DataEnvironment.Drivers.Remove(TDengineDriver.Instance);
		}
	}

	private static async Task VerifyQueryAsync(DbCommand command)
	{
		var rows = SdkProxy.Create<IRowsAsync>(out var rowCalls);
		rowCalls.Callbacks[nameof(IRowsAsync.ReadAsync)] = _ => Task.FromResult(false);
		var statement = SdkProxy.Create<IStmtAsync>(out var statementCalls);
		statementCalls.Callbacks[nameof(IStmtAsync.PrepareAsync)] = _ => Task.CompletedTask;
		statementCalls.Callbacks[nameof(IStmtAsync.IsInsert)] = _ => false;
		statementCalls.Callbacks[nameof(IStmtAsync.BindRowAsync)] = args =>
		{
			Assert.Equal(new object[] { 88, 42 }, Assert.IsType<object[]>(args[0]));
			return Task.CompletedTask;
		};
		statementCalls.Callbacks[nameof(IStmtAsync.AddBatchAsync)] = _ => Task.CompletedTask;
		statementCalls.Callbacks[nameof(IStmtAsync.ExecAsync)] = _ => Task.CompletedTask;
		statementCalls.Callbacks[nameof(IStmtAsync.ResultAsync)] = _ => Task.FromResult(rows);
		var client = SdkProxy.Create<ITDengineClientAsync>(out var clientCalls);
		clientCalls.Callbacks[nameof(ITDengineClientAsync.StmtInitAsync)] = _ => Task.FromResult(statement);

		await using var connection = CreateOpenConnection(client);
		command.Connection = connection;
		await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

		Assert.Equal(1, statementCalls.Count(nameof(IStmtAsync.BindRowAsync)));
		Assert.Equal(0, statementCalls.Count(nameof(IStmtAsync.SetTagsAsync)));
	}

	public override void CommonTableJoin()
	{
		var query = new SelectStatement(new DataEntity(null, "Sales"));
		var lines = new SelectStatement(new DataEntity(null, "Lines"), "L");
		var common = new CommonTableExpression("FilteredLines", lines);
		query.With = new() { common };
		var join = new JoinClause("Details", common, JoinType.Left);
		join.Conditions.Add(Expression.Equal(query.Table.CreateField("Id"), join.CreateField("SaleId")));
		query.From.Add(join);
		var sql = new TDengineExpressionVisitor().Visit(query);
		Assert.DoesNotContain("FilteredLines", sql);
		Assert.Contains("LEFT JOIN (", sql);
		Assert.Contains(") AS L ON", sql);
		Assert.Contains("SaleId", sql);
	}

	[Fact]
	public void Statistics()
	{
		var visitor = new TDengineExpressionVisitor();

		Assert.StartsWith("PERCENTILE(", Render(DataAggregateFunction.Median));
		Assert.StartsWith("STDDEV_SAMP(", Render(DataAggregateFunction.Deviation));
		Assert.StartsWith("STDDEV_POP(", Render(DataAggregateFunction.DeviationPopulation));
		Assert.StartsWith("VAR_SAMP(", Render(DataAggregateFunction.Variance));
		Assert.StartsWith("VAR_POP(", Render(DataAggregateFunction.VariancePopulation));
		Assert.EndsWith(",50)", Render(DataAggregateFunction.Median));

		string Render(DataAggregateFunction function) => visitor.Visit(new AggregateExpression(function, false, new FieldIdentifier("Price")));
	}

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

	[Fact]
	public void Cast()
	{
		var visitor = new TDengineExpressionVisitor();
		var value = Expression.Constant(1);
		Assert.Equal("CAST(1 AS int)", visitor.Visit(new CastFunctionExpression(value, DataType.Int32)));
		Assert.Equal("CAST(1 AS tinyint unsigned)", visitor.Visit(new CastFunctionExpression(value, DataType.Byte)));
		Assert.Equal("CAST(1 AS smallint unsigned)", visitor.Visit(new CastFunctionExpression(value, DataType.UInt16)));
		Assert.Equal("CAST(1 AS int unsigned)", visitor.Visit(new CastFunctionExpression(value, DataType.UInt32)));
		Assert.Equal("CAST(1 AS bigint unsigned)", visitor.Visit(new CastFunctionExpression(value, DataType.UInt64)));

		var query = new SelectStatement();
		query.Select.Members.Add(Expression.Constant(1));
		var sql = visitor.Visit(new CastFunctionExpression(query, DataType.Int32));
		Assert.StartsWith("CAST((", sql);
		Assert.Contains("SELECT 1", sql);
		Assert.EndsWith(") AS int)", sql);
	}

	public override void MixedPredicates()
	{
		var visitor = new TDengineExpressionVisitor();
		var value = new FieldIdentifier("Enabled");
		var predicate = Expression.Equal(value, Expression.Constant(1));
		Assert.Throws<NotSupportedException>(() => visitor.Visit(Expression.AndAlso(predicate, value)));
		Assert.Throws<NotSupportedException>(() => visitor.Visit(Expression.AndAlso(value, predicate)));
		Assert.Throws<NotSupportedException>(() => visitor.Visit(Expression.OrElse(predicate, Expression.Not(value))));
		Assert.Throws<NotSupportedException>(() => visitor.Visit(Expression.Not(Expression.OrElse(predicate, Expression.AndAlso(predicate, value)))));
	}

	[Fact]
	public void UnaryOperators()
	{
		var visitor = new TDengineExpressionVisitor();
		var value = Expression.Constant(1);
		Assert.Equal("~1", visitor.Visit(Expression.BitwiseNot(value)));
		Assert.Throws<NotSupportedException>(() => visitor.Visit(Expression.Not(value)));
		Assert.Throws<NotSupportedException>(() => visitor.Visit(Expression.OrElse(value, value)));
		Assert.Equal("1 ^ 1", visitor.Visit(Expression.Xor(value, value)));
		Assert.Equal("1 & 1", visitor.Visit(Expression.And(value, value)));
		var predicate = Expression.Equal(value, Expression.Constant(0));
		Assert.Equal("(1=0) OR (1=0)", visitor.Visit(Expression.OrElse(predicate, predicate)));
		Assert.Equal("NOT (1=0)", visitor.Visit(Expression.Not(Expression.Equal(value, Expression.Constant(0)))).Trim());
	}

	[Theory]
	[InlineData(DbType.Int16, (short)0)]
	[InlineData(DbType.Int64, 0L)]
	public void BindNullableInteger(DbType type, object zero)
	{
		var driver = TDengineDriver.Instance;
		using var command = driver.CreateCommand();
		var parameter = command.CreateParameter();

		foreach(var value in new object[] { null, DBNull.Value })
		{
			driver.Setter.SetValue(parameter, zero, type);
			Assert.Equal(zero, parameter.Value);

			driver.Setter.SetValue(parameter, value);
			Assert.Same(DBNull.Value, parameter.Value);
			Assert.Equal(type, parameter.DbType);
		}
	}

	[Fact]
	public void BindCompleteTimestamp()
	{
		var driver = TDengineDriver.Instance;
		using var command = driver.CreateCommand();
		var parameter = command.CreateParameter();
		var stamp = new DateTime(2024, 2, 29, 12, 34, 56, DateTimeKind.Utc);
		driver.Setter.SetValue(parameter, stamp, Expression.Parameter(stamp).Type);
		Assert.Equal(stamp, parameter.Value);
		var offset = new DateTimeOffset(stamp);
		driver.Setter.SetValue(parameter, offset, DataType.DateTimeOffset);
		Assert.Equal(offset, parameter.Value);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void RejectIncompleteTimestamps(bool date)
	{
		var driver = TDengineDriver.Instance;
		using var command = driver.CreateCommand();
		var parameter = command.CreateParameter();
		var type = date ? DataType.Date : DataType.Time;
		object value = date ? new DateOnly(2024, 2, 29) : new TimeOnly(23, 59, 59, 123);

		Assert.Throws<NotSupportedException>(() => driver.Setter.SetValue(parameter, value, type));
		Assert.Throws<NotSupportedException>(() => driver.Setter.SetValue(parameter, value, DataType.DateTime));
		Assert.Throws<NotSupportedException>(() => driver.Setter.SetValue(parameter, value, DataType.Object));

		driver.Setter.SetValue(parameter, null, type);
		Assert.Same(DBNull.Value, parameter.Value);

		driver.Setter.SetValue(parameter, DBNull.Value);
		Assert.Same(DBNull.Value, parameter.Value);

		var statement = new DeleteStatement(new DataEntity(null, "Series"));
		var limit = Expression.Parameter(value);
		statement.Parameters.Add(limit);
		statement.Where = Expression.GreaterThanOrEqual(new FieldIdentifier("stamp"), limit);

		Assert.Throws<NotSupportedException>(() => driver.Visitor.Visit(statement));

		limit.Value = DBNull.Value;
		Assert.Contains("NULL", driver.Visitor.Visit(statement));
	}

	[Fact]
	public async Task OpenAsync_PreCancelledTokenDoesNotOpenConnection()
	{
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();
		await using var connection = TDengineDriver.Instance.CreateConnection("Protocol=WebSocket;Server=localhost;Database=unit");

		var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connection.OpenAsync(cancellation.Token));

		Assert.Equal(cancellation.Token, error.CancellationToken);
		Assert.Equal(ConnectionState.Closed, connection.State);
		Assert.Null(connection.GetType().GetField("_client", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(connection));
		Assert.Throws<NotSupportedException>(() => connection.Open());
	}

	[Fact]
	public void ConnectionOptions_DefaultToWebSocketAndRejectNative()
	{
		var settings = Configuration.TDengineConnectionSettingsDriver.Instance.GetSettings("Server=localhost;Database=unit");
		Assert.Equal(Configuration.TDengineConnectionProtocol.WebSocket, settings.Protocol);
		Assert.Equal(6041, settings.GetOptions().Port);
		Assert.Throws<NotSupportedException>(() => TDengineDriver.Instance.CreateConnection("Protocol=Native;Server=localhost;Database=unit"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecuteAsync_AwaitsQueryReadAndRowsDisposal(bool scalar)
	{
		using var cancellation = new CancellationTokenSource();
		var stages = new Stages(scalar ? ["query", "read", "rows-dispose"] : ["query", "rows-dispose"]);
		var rows = SdkProxy.Create<IRowsAsync>(out var rowCalls);
		rowCalls.Callbacks["get_AffectRows"] = _ => 3;
		rowCalls.Callbacks[nameof(IRowsAsync.GetValue)] = args => { Assert.Equal(0, args[0]); return 42; };
		rowCalls.Callbacks[nameof(IRowsAsync.ReadAsync)] = args => ReadAsync(args);
		rowCalls.Callbacks[nameof(IAsyncDisposable.DisposeAsync)] = _ => Box(stages.EnterAsync("rows-dispose", CancellationToken.None));
		var client = SdkProxy.Create<ITDengineClientAsync>(out var clientCalls);
		clientCalls.Callbacks[nameof(ITDengineClientAsync.QueryAsync)] = args => QueryAsync(args);
		await using var connection = CreateOpenConnection(client);
		await using var command = connection.CreateCommand();
		command.CommandText = "SELECT 42";
		var operation = ExecuteAsync();

		try
		{
			await stages.AdvanceAsync(operation);
			Assert.Equal(scalar ? 42 : 3, await operation.WaitAsync(_timeout));
			Assert.Equal(1, clientCalls.Count(nameof(ITDengineClientAsync.QueryAsync)));
			Assert.Equal(scalar ? 1 : 0, rowCalls.Count(nameof(IRowsAsync.ReadAsync)));
			Assert.Equal(1, rowCalls.Count(nameof(IAsyncDisposable.DisposeAsync)));
			Assert.Throws<NotSupportedException>(() => command.ExecuteNonQuery());
			Assert.Throws<NotSupportedException>(() => command.ExecuteScalar());
			Assert.Throws<NotSupportedException>(() => command.ExecuteReader());
		}
		finally
		{
			stages.ReleaseAll();
			await Record.ExceptionAsync(() => operation.WaitAsync(_timeout));
		}

		async Task<IRowsAsync> QueryAsync(object[] args)
		{
			Assert.Equal("SELECT 42", args[0]);
			Assert.Equal(cancellation.Token, args[1]);
			await stages.EnterAsync("query", (CancellationToken)args[1]);
			return rows;
		}

		async Task<bool> ReadAsync(object[] args)
		{
			Assert.Equal(cancellation.Token, Assert.Single(args));
			await stages.EnterAsync("read", (CancellationToken)args[0]);
			return true;
		}

		async Task<int> ExecuteAsync() => scalar ? Assert.IsType<int>(await command.ExecuteScalarAsync(cancellation.Token)) : await command.ExecuteNonQueryAsync(cancellation.Token);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecuteAsync_PendingQueryPreservesFailureOrCancellation(bool cancel)
	{
		using var cancellation = new CancellationTokenSource();
		var release = new TaskCompletionSource<IRowsAsync>(TaskCreationOptions.RunContinuationsAsynchronously);
		var client = SdkProxy.Create<ITDengineClientAsync>(out var calls);
		calls.Callbacks[nameof(ITDengineClientAsync.QueryAsync)] = args =>
		{
			Assert.Equal(cancellation.Token, args[1]);
			return release.Task.WaitAsync((CancellationToken)args[1]);
		};
		await using var connection = CreateOpenConnection(client);
		await using var command = connection.CreateCommand();
		command.CommandText = "SELECT 42";
		var pending = command.ExecuteReaderAsync(cancellation.Token);

		try
		{
			Assert.False(pending.IsCompleted);

			if(cancel)
			{
				cancellation.Cancel();
				var failure = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(_timeout));
				Assert.Equal(cancellation.Token, failure.CancellationToken);
			}
			else
			{
				var failure = new InvalidOperationException();
				release.SetException(failure);
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => pending.WaitAsync(_timeout)));
			}

			Assert.Equal(1, calls.Count(nameof(ITDengineClientAsync.QueryAsync)));
			Assert.Equal(0, calls.Count(nameof(ITDengineClientAsync.StmtInitAsync)));
		}
		finally
		{
			release.TrySetException(new InvalidOperationException());
			await Record.ExceptionAsync(() => pending.WaitAsync(_timeout));
		}
	}

	[Fact]
	public async Task ExecuteAsync_ParameterizedCommandAwaitsEverySdkStage()
	{
		using var cancellation = new CancellationTokenSource();
		var stages = new Stages(["init", "prepare", "table", "tags", "bind", "batch", "execute", "result", "rows-dispose", "statement-dispose"]);
		var rows = SdkProxy.Create<IRowsAsync>(out var rowCalls);
		rowCalls.Callbacks["get_AffectRows"] = _ => 3;
		rowCalls.Callbacks[nameof(IAsyncDisposable.DisposeAsync)] = _ => Box(stages.EnterAsync("rows-dispose", CancellationToken.None));
		var statement = SdkProxy.Create<IStmtAsync>(out var statementCalls);
		statementCalls.Callbacks[nameof(IStmtAsync.PrepareAsync)] = args => StepAsync("prepare", args, "INSERT INTO ? VALUES (?, ?)");
		statementCalls.Callbacks[nameof(IStmtAsync.IsInsert)] = _ => true;
		statementCalls.Callbacks[nameof(IStmtAsync.SetTableNameAsync)] = args => StepAsync("table", args, "meter_17");
		statementCalls.Callbacks[nameof(IStmtAsync.SetTagsAsync)] = args => StepAsync("tags", args, new object[] { "west" });
		statementCalls.Callbacks[nameof(IStmtAsync.BindRowAsync)] = args => StepAsync("bind", args, new object[] { 17, null });
		statementCalls.Callbacks[nameof(IStmtAsync.AddBatchAsync)] = args => StepAsync("batch", args);
		statementCalls.Callbacks[nameof(IStmtAsync.ExecAsync)] = args => StepAsync("execute", args);
		statementCalls.Callbacks[nameof(IStmtAsync.ResultAsync)] = args => ResultAsync(args);
		statementCalls.Callbacks[nameof(IAsyncDisposable.DisposeAsync)] = _ => Box(stages.EnterAsync("statement-dispose", CancellationToken.None));
		var client = SdkProxy.Create<ITDengineClientAsync>(out var clientCalls);
		clientCalls.Callbacks[nameof(ITDengineClientAsync.StmtInitAsync)] = args => InitAsync(args);
		await using var connection = CreateOpenConnection(client);
		var command = connection.CreateCommand();
		command.CommandText = "INSERT INTO ? VALUES (?, ?)";
		AddParameter(command, "#table", "meter_17");
		AddParameter(command, "$location", "west");
		AddParameter(command, "@value", 17);
		AddParameter(command, "@other", DBNull.Value);
		var operation = ExecuteAsync();

		try
		{
			await stages.AdvanceAsync(operation);
			Assert.Equal(3, await operation.WaitAsync(_timeout));
			Assert.Equal(1, statementCalls.Count(nameof(IStmtAsync.PrepareAsync)));
			Assert.Equal(1, statementCalls.Count(nameof(IAsyncDisposable.DisposeAsync)));
			Assert.Equal(1, rowCalls.Count(nameof(IAsyncDisposable.DisposeAsync)));
			Assert.Equal(0, clientCalls.Count(nameof(ITDengineClientAsync.QueryAsync)));
		}
		finally
		{
			stages.ReleaseAll();
			await Record.ExceptionAsync(() => operation.WaitAsync(_timeout));
			await command.DisposeAsync();
		}

		async Task<IStmtAsync> InitAsync(object[] args)
		{
			await StepAsync("init", args);
			return statement;
		}

		async Task<IRowsAsync> ResultAsync(object[] args)
		{
			await StepAsync("result", args);
			return rows;
		}

		Task StepAsync(string name, object[] args, object value = null)
		{
			Assert.Equal(cancellation.Token, args[^1]);

			if(value != null)
				Assert.Equal(value, args[0]);

			return stages.EnterAsync(name, (CancellationToken)args[^1]).AsTask();
		}

		async Task<int> ExecuteAsync()
		{
			var count = await command.ExecuteNonQueryAsync(cancellation.Token);
			var first = command.DisposeAsync().AsTask();
			var second = command.DisposeAsync().AsTask();
			Assert.Same(first, second);
			await first;
			await second;
			return count;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecuteAsync_CommandTextChangeAwaitsPreviousStatementDisposal(bool fail)
	{
		using var cancellation = new CancellationTokenSource();
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var firstRows = SdkProxy.Create<IRowsAsync>(out var firstRowCalls);
		firstRowCalls.Callbacks["get_AffectRows"] = _ => 1;
		var nextRows = SdkProxy.Create<IRowsAsync>(out var nextRowCalls);
		nextRowCalls.Callbacks["get_AffectRows"] = _ => 2;
		var statement = SdkProxy.Create<IStmtAsync>(out var statementCalls);
		statementCalls.Callbacks[nameof(IStmtAsync.PrepareAsync)] = _ => Task.CompletedTask;
		statementCalls.Callbacks[nameof(IStmtAsync.IsInsert)] = _ => false;
		statementCalls.Callbacks[nameof(IStmtAsync.BindRowAsync)] = _ => Task.CompletedTask;
		statementCalls.Callbacks[nameof(IStmtAsync.AddBatchAsync)] = _ => Task.CompletedTask;
		statementCalls.Callbacks[nameof(IStmtAsync.ExecAsync)] = _ => Task.CompletedTask;
		statementCalls.Callbacks[nameof(IStmtAsync.ResultAsync)] = _ => Task.FromResult(firstRows);
		statementCalls.Callbacks[nameof(IAsyncDisposable.DisposeAsync)] = _ => new ValueTask(release.Task);
		var client = SdkProxy.Create<ITDengineClientAsync>(out var clientCalls);
		clientCalls.Callbacks[nameof(ITDengineClientAsync.StmtInitAsync)] = _ => Task.FromResult(statement);
		clientCalls.Callbacks[nameof(ITDengineClientAsync.QueryAsync)] = args =>
		{
			Assert.Equal("DELETE FROM meter_17", args[0]);
			Assert.Equal(cancellation.Token, args[1]);
			return Task.FromResult(nextRows);
		};
		await using var connection = CreateOpenConnection(client);
		var command = connection.CreateCommand();
		command.CommandText = "DELETE FROM meter_17 WHERE value=?";
		AddParameter(command, "@value", 17);
		Assert.Equal(1, await command.ExecuteNonQueryAsync(cancellation.Token));
		Assert.Equal(1, firstRowCalls.Count(nameof(IAsyncDisposable.DisposeAsync)));
		command.CommandText = "DELETE FROM meter_17";
		command.Parameters.Clear();
		Assert.Equal(0, statementCalls.Count(nameof(IAsyncDisposable.DisposeAsync)));
		var pending = command.ExecuteNonQueryAsync(cancellation.Token);

		try
		{
			Assert.False(pending.IsCompleted);
			Assert.Equal(1, statementCalls.Count(nameof(IAsyncDisposable.DisposeAsync)));
			Assert.Equal(0, clientCalls.Count(nameof(ITDengineClientAsync.QueryAsync)));

			if(fail)
			{
				var failure = new InvalidOperationException();
				release.SetException(failure);
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => pending.WaitAsync(_timeout)));
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => command.ExecuteNonQueryAsync(cancellation.Token)));
				var disposing = command.DisposeAsync().AsTask();
				Assert.Same(disposing, command.DisposeAsync().AsTask());
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => disposing));
			}
			else
			{
				release.SetResult();
				Assert.Equal(2, await pending.WaitAsync(_timeout));
			}

			Assert.Equal(fail ? 0 : 1, clientCalls.Count(nameof(ITDengineClientAsync.QueryAsync)));
			Assert.Equal(fail ? 0 : 1, nextRowCalls.Count(nameof(IAsyncDisposable.DisposeAsync)));
			Assert.Equal(1, clientCalls.Count(nameof(ITDengineClientAsync.StmtInitAsync)));
			Assert.Equal(1, statementCalls.Count(nameof(IAsyncDisposable.DisposeAsync)));
		}
		finally
		{
			release.TrySetResult();
			await Record.ExceptionAsync(() => pending.WaitAsync(_timeout));
			await Record.ExceptionAsync(() => command.DisposeAsync().AsTask());
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReaderAsync_AwaitsReadAndClosesOwnedConnectionAfterRows(bool cancel)
	{
		using var cancellation = new CancellationTokenSource();
		var read = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var stages = new Stages(["rows-dispose", "client-dispose"]);
		var rows = SdkProxy.Create<IRowsAsync>(out var rowCalls);
		rowCalls.Callbacks[nameof(IRowsAsync.ReadAsync)] = args =>
		{
			Assert.Equal(cancellation.Token, Assert.Single(args));
			return read.Task.WaitAsync((CancellationToken)args[0]);
		};
		rowCalls.Callbacks[nameof(IRowsAsync.GetInt32)] = args => { Assert.Equal(0, Assert.Single(args)); return 42; };
		rowCalls.Callbacks[nameof(IAsyncDisposable.DisposeAsync)] = _ => Box(stages.EnterAsync("rows-dispose", CancellationToken.None));
		var client = SdkProxy.Create<ITDengineClientAsync>(out var clientCalls);
		clientCalls.Callbacks[nameof(ITDengineClientAsync.QueryAsync)] = _ => Task.FromResult(rows);
		clientCalls.Callbacks[nameof(IAsyncDisposable.DisposeAsync)] = _ => Box(stages.EnterAsync("client-dispose", CancellationToken.None));
		var connection = CreateOpenConnection(client);
		await using var command = connection.CreateCommand();
		command.CommandText = "SELECT 42";
		var reader = await command.ExecuteReaderAsync(CommandBehavior.CloseConnection, cancellation.Token);
		var moving = reader.ReadAsync(cancellation.Token);

		try
		{
			Assert.False(moving.IsCompleted);
			Assert.Throws<NotSupportedException>(() => reader.Read());
			Assert.Throws<NotSupportedException>(() => reader.NextResult());

			if(cancel)
			{
				cancellation.Cancel();
				var failure = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => moving.WaitAsync(_timeout));
				Assert.Equal(cancellation.Token, failure.CancellationToken);
			}
			else
			{
				read.SetResult(true);
				Assert.True(await moving.WaitAsync(_timeout));
				Assert.Equal(42, reader.GetInt32(0));
				Assert.False(await reader.NextResultAsync(cancellation.Token));
			}

			var closing = reader.CloseAsync();
			Assert.Same(closing, reader.DisposeAsync().AsTask());
			await stages.AdvanceAsync(closing);
			await closing.WaitAsync(_timeout);
			Assert.True(reader.IsClosed);
			Assert.Equal(ConnectionState.Closed, connection.State);
			Assert.Equal(1, rowCalls.Count(nameof(IAsyncDisposable.DisposeAsync)));
			Assert.Equal(1, clientCalls.Count(nameof(IAsyncDisposable.DisposeAsync)));
		}
		finally
		{
			read.TrySetResult(false);
			stages.ReleaseAll();
			await Record.ExceptionAsync(() => moving.WaitAsync(_timeout));
			await reader.DisposeAsync();
			await connection.DisposeAsync();
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DisposeAsync_RepeatedCallsSharePendingFailure(bool readerOwner)
	{
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var failure = new InvalidOperationException();
		var client = SdkProxy.Create<ITDengineClientAsync>(out var clientCalls);
		var rows = SdkProxy.Create<IRowsAsync>(out var rowCalls);
		clientCalls.Callbacks[nameof(ITDengineClientAsync.QueryAsync)] = _ => Task.FromResult(rows);
		var ownerCalls = readerOwner ? rowCalls : clientCalls;
		ownerCalls.Callbacks[nameof(IAsyncDisposable.DisposeAsync)] = _ => new ValueTask(release.Task);
		var connection = CreateOpenConnection(client);
		await using var command = connection.CreateCommand();
		command.CommandText = "SELECT 42";
		var reader = readerOwner ? await command.ExecuteReaderAsync(CommandBehavior.CloseConnection) : null;
		IAsyncDisposable owner = readerOwner ? reader : connection;
		var first = owner.DisposeAsync().AsTask();
		var second = owner.DisposeAsync().AsTask();

		try
		{
			Assert.False(first.IsCompleted);
			Assert.False(second.IsCompleted);
			release.SetException(failure);
			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => first.WaitAsync(_timeout)));
			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => second.WaitAsync(_timeout)));
			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => owner.DisposeAsync().AsTask()));
			Assert.Equal(1, ownerCalls.Count(nameof(IAsyncDisposable.DisposeAsync)));
			Assert.Equal(ConnectionState.Closed, connection.State);
		}
		finally
		{
			release.TrySetException(failure);
			await Record.ExceptionAsync(() => first.WaitAsync(_timeout));
			await Record.ExceptionAsync(() => second.WaitAsync(_timeout));
			await Record.ExceptionAsync(() => connection.DisposeAsync().AsTask());
		}
	}

	private static object Box(ValueTask value) => value;

	private static DbConnection CreateOpenConnection(ITDengineClientAsync client)
	{
		var connection = TDengineDriver.Instance.CreateConnection("Protocol=WebSocket;Server=localhost;Database=unit");
		var type = connection.GetType();
		type.GetField("_client", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(connection, client);
		type.GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(connection, ConnectionState.Open);
		return connection;
	}
	private static void AddParameter(DbCommand command, string name, object value)
	{
		var parameter = command.CreateParameter();
		parameter.ParameterName = name;
		parameter.Value = value;
		command.Parameters.Add(parameter);
	}

	public class SdkProxy : DispatchProxy
	{
		private readonly Dictionary<string, int> _counts = [];
		public Dictionary<string, Func<object[], object>> Callbacks { get; } = [];
		public int Count(string name) => _counts.GetValueOrDefault(name);
		public static T Create<T>(out SdkProxy proxy) where T : class
		{
			var value = DispatchProxy.Create<T, SdkProxy>();
			proxy = (SdkProxy)(object)value;
			return value;
		}
		protected override object Invoke(MethodInfo method, object[] args)
		{
			_counts[method.Name] = this.Count(method.Name) + 1;

			if(this.Callbacks.TryGetValue(method.Name, out var callback))
				return callback(args);

			return method.Name switch
			{
				nameof(ITDengineClientAsync.ConnectionAvailable) => true,
				nameof(IAsyncDisposable.DisposeAsync) => ValueTask.CompletedTask,
				_ => throw new InvalidOperationException($"Unexpected SDK call: {method.Name}"),
			};
		}
	}
	private sealed class Stages(string[] names)
	{
		private readonly TaskCompletionSource[] _entered = Array.ConvertAll(names, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
		private readonly TaskCompletionSource[] _released = Array.ConvertAll(names, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
		private readonly List<string> _calls = [];
		public async ValueTask EnterAsync(string name, CancellationToken cancellation)
		{
			var index = Array.IndexOf(names, name);
			_calls.Add(name);
			_entered[index].TrySetResult();
			await _released[index].Task.WaitAsync(cancellation);
		}
		public async Task AdvanceAsync(Task operation)
		{
			for(int i = 0; i < names.Length; i++)
			{
				await _entered[i].Task.WaitAsync(_timeout);
				Assert.False(operation.IsCompleted);
				Assert.Equal(names[..(i + 1)], _calls);
				_released[i].TrySetResult();
			}
		}
		public void ReleaseAll()
		{
			foreach(var completion in _released)
				completion.TrySetResult();
		}
	}
}
