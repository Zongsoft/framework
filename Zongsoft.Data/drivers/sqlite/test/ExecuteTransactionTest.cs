using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.Data.Sqlite;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.SQLite.Tests;

[Collection("Database")]
public class ExecuteTransactionTest(DatabaseFixture database)
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AnonymousCommandChecksPhysicalSpellingAndBindsLogicalNamesAsync(bool strict)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var sql = $"SELECT @Value AS Value{Guid.NewGuid():N}";
		var cancellation = TestContext.Current.CancellationToken;
		var options = new DataExecuteOptions { Strict = strict };
		var command = Register("@value");

		try
		{
			Assert.Throws<InvalidOperationException>(() => Register("@Value"));
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }

		command = Register("@Value");

		try
		{
			Assert.Equal(42L, await database.Accessor.ExecuteScalarAsync(command.QualifiedName, [new Parameter("@value", 42)], options, cancellation));
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }

		command = Register("amount", "@Value");

		try
		{
			Assert.Same(command, Register("AMOUNT", "@Value"));
			Assert.Throws<InvalidOperationException>(() => Register("amount", "@value"));
			Assert.Equal(17L, await database.Accessor.ExecuteScalarAsync(command.QualifiedName, [new Parameter("Amount", 17)], options, cancellation));
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }

		IDataCommand Register(string name, string alias = null) => database.Accessor.Mapping.Commands.Script(SQLiteDriver.NAME, sql, new DataCommandParameter(name, DataType.Int32) { Alias = alias });
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AnonymousPlaceholderBindsByDeclarationAsync(bool strict)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var cancellation = TestContext.Current.CancellationToken;
		var options = new DataExecuteOptions { Strict = strict };
		var command = database.Accessor.Mapping.Commands.Script(SQLiteDriver.NAME, $"SELECT @p1 AS Value{Guid.NewGuid():N}",
			new DataCommandParameter("?", DataType.Int32, value: 9));

		try
		{
			Assert.Equal(17L, await database.Accessor.ExecuteScalarAsync(command.QualifiedName, [new Parameter("?", 17)], options, cancellation));
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }
	}

	[Fact]
	public async Task AnonymousPlaceholderWritesBackByLogicalNameAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var cancellation = TestContext.Current.CancellationToken;
		var command = database.Accessor.Mapping.Commands.Script(SQLiteDriver.NAME, $"SELECT @fixed + @p1 + @p2 AS Value{Guid.NewGuid():N}",
			new DataCommandParameter("@fixed", DataType.Int32, value: 1),
			new DataCommandParameter("?", DataType.Int32, value: 17),
			new DataCommandParameter("Amount", DataType.Int32, value: 42) { Alias = "?" });

		// SQLite 仅支持输入参数，使用宽松绑定回填驱动收到的默认值。
		var first = Parameter.Output("?");
		var second = Parameter.Output("AMOUNT");
		var unknown = Parameter.Output("p2");
		var count = 0;

		try
		{
			Assert.Equal(60L, await database.Accessor.ExecuteScalarAsync(command.QualifiedName, Parameters(), new DataExecuteOptions(), cancellation));
			Assert.Equal(17, first.Value);
			Assert.Equal(42, second.Value);
			Assert.Null(unknown.Value);
			Assert.Equal(1, count);
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }

		IEnumerable<Parameter> Parameters()
		{
			count++;
			yield return second;
			yield return unknown;
			yield return first;
		}
	}

	[Fact]
	public async Task AnonymousCommandPreservesDateTimeKindAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var sql = $"SELECT unixepoch(@time) AS Value{Guid.NewGuid():N}";
		var utc = new DateTime(2026, 1, 20, 12, 34, 56, DateTimeKind.Utc);
		var local = DateTime.SpecifyKind(utc, DateTimeKind.Local);
		var command = Register(utc);

		try
		{
			Assert.Throws<InvalidOperationException>(() => Register(local));
			Assert.Equal(new DateTimeOffset(utc).ToUnixTimeSeconds(), await database.Accessor.ExecuteScalarAsync(command.QualifiedName, TestContext.Current.CancellationToken));
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }

		IDataCommand Register(DateTime time) => database.Accessor.Mapping.Commands.Script(SQLiteDriver.NAME, sql, new DataCommandParameter("@time", DataType.DateTime, value: time));
	}

	[Fact]
	public async Task AnonymousCommandRejectsConflictingParameterDefaultsAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var sql = $"SELECT @value AS Value{Guid.NewGuid():N}";
		var command = database.Accessor.Mapping.Commands.Script(SQLiteDriver.NAME, sql, new DataCommandParameter("@value", DataType.Int32, value: 17));

		try
		{
			Assert.Throws<InvalidOperationException>(() => database.Accessor.Mapping.Commands.Script(SQLiteDriver.NAME, sql, new DataCommandParameter("@value", DataType.Int32, value: 42)));
			Assert.Same(command, database.Accessor.Mapping.Commands.Script(SQLiteDriver.NAME, sql));
			Assert.Equal(17L, await database.Accessor.ExecuteScalarAsync(command.QualifiedName, TestContext.Current.CancellationToken));
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }
	}

	[Theory]
	[InlineData(false, null)]
	[InlineData(true, null)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	[InlineData(true, false)]
	public async Task ReturningCommandSharesExecutingTransactionAsync(bool duplicate, bool? ambientCommit)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var name = $"Returning{Guid.NewGuid():N}";
		var cancellation = TestContext.Current.CancellationToken;
		await using var connection = SQLiteDriver.Instance.CreateConnection(database.ConnectionSettings.Value);
		await connection.OpenAsync(cancellation);
		await using var check = connection.CreateCommand();
		check.CommandText = $"CREATE TABLE {name} (Id INTEGER PRIMARY KEY)";
		await check.ExecuteNonQueryAsync(cancellation);

		var insert = database.Accessor.Mapping.Commands.Add(name, DataCommandMutability.Insert)
			.Script(SQLiteDriver.NAME, $"INSERT INTO {name} VALUES ({(duplicate ? 1 : 2)}) RETURNING Id");
		database.Accessor.Provider.Executing += InsertFirstAsync;

		try
		{
			await using var root = ambientCommit.HasValue ? new Transaction() : null;
			var results = database.Accessor.ExecuteAsync<int>(insert.QualifiedName, executed: async (context, token) =>
			{
				var rows = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
				Assert.Equal(2, Assert.Single(await Global.ToArrayAsync(rows, token)));
			});
			var result = Global.ToArrayAsync(results, cancellation).AsTask();

			if(duplicate)
			{
				var error = await Assert.ThrowsAsync<DataConstraintException>(() => result);
				Assert.Equal(DataConstraintKind.PrimaryKey, error.Kind);
				Assert.Equal(SQLiteDriver.NAME, error.DriverName);
				Assert.Equal(1555, error.Code);
				Assert.Equal(1555, Assert.IsType<SqliteException>(error.InnerException).SqliteExtendedErrorCode);
			}
			else
				Assert.Equal(2, Assert.Single(await result));

			check.CommandText = $"SELECT COUNT(*) FROM {name}";
			if(root != null)
			{
				Assert.Equal(0L, await check.ExecuteScalarAsync(cancellation));
				if(ambientCommit == true)
					await root.CommitAsync(cancellation);
				else
					await root.RollbackAsync(cancellation);
			}

			Assert.Equal(duplicate || ambientCommit == false ? 0L : 2L, await check.ExecuteScalarAsync(cancellation));
		}
		finally
		{
			database.Accessor.Provider.Executing -= InsertFirstAsync;
			database.Accessor.Mapping.Commands.Remove(insert.QualifiedName);
			check.CommandText = $"DROP TABLE {name}";
			await check.ExecuteNonQueryAsync();
		}

		async ValueTask InsertFirstAsync(object sender, DataAccessEventArgs<IDataAccessContext> args, CancellationToken token)
		{
			await using var lease = await args.Context.Session.AcquireLeaseAsync(cancellation: token);
			await using var command = lease.Connection.CreateCommand();
			command.Transaction = lease.Transaction;
			command.CommandText = $"INSERT INTO {name} VALUES (1)";
			Assert.Equal(1, await command.ExecuteNonQueryAsync(token));
		}
	}

	[Fact]
	public async Task ReadOnlyCommandOpensAfterNestedTransactionExitsAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var command = database.Accessor.Mapping.Commands.Add($"Read{Guid.NewGuid():N}", DataCommandMutability.None)
			.Script(SQLiteDriver.NAME, "SELECT 1 UNION ALL SELECT 2");
		var cancellation = TestContext.Current.CancellationToken;
		await using var root = new Transaction();
		Transaction child = null;

		try
		{
			var rows = database.Accessor.ExecuteAsync<int>(command.QualifiedName, executing: (_, _) =>
			{
				child = new Transaction();
				return ValueTask.FromResult(false);
			}, executed: async (_, token) =>
			{
				Assert.Same(child, Transaction.Current);
				await child.CommitAsync(token);
				await child.DisposeAsync();
				Assert.Same(root, Transaction.Current);
			});

			Assert.Null(child);
			Assert.Equal(new[] { 1, 2 }, await Global.ToArrayAsync(rows, cancellation));
			Assert.Same(root, Transaction.Current);
			await root.CommitAsync(cancellation);
		}
		finally
		{
			database.Accessor.Mapping.Commands.Remove(command.QualifiedName);
			if(child != null)
				await child.DisposeAsync();
		}
	}

	[Fact]
	public async Task AnonymousWriteChecksTailAfterReadOnlyRegistrationAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var table = $"Batch{Guid.NewGuid():N}";
		var script = $"""
			CREATE TEMP TABLE {table} (Id INTEGER PRIMARY KEY);
			INSERT INTO {table} VALUES (1) RETURNING Id;
			INSERT INTO {table} VALUES (1);
			""";
		var read = database.Accessor.Mapping.Commands.Script(SQLiteDriver.NAME, script);
		var write = database.Accessor.Mapping.Commands.Script(SQLiteDriver.NAME, DataCommandMutability.Insert, script);

		try
		{
			var error = await Assert.ThrowsAsync<DataConstraintException>(() =>
				database.Accessor.ExecuteScalarAsync(write.QualifiedName, TestContext.Current.CancellationToken).AsTask());
			Assert.Equal(1555, error.Code);
			Assert.Equal(DataCommandMutability.None, read.Mutability);
		}
		finally
		{
			database.Accessor.Mapping.Commands.Remove(read.QualifiedName);
			database.Accessor.Mapping.Commands.Remove(write.QualifiedName);
		}
	}

	[Fact]
	public async Task ReadOnlyObjectReturnsUnnamedFirstColumnAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var command = database.Accessor.Mapping.Commands.Add($"Read{Guid.NewGuid():N}", DataCommandMutability.None)
			.Script(SQLiteDriver.NAME, "SELECT 1 AS \"\", 2 UNION ALL SELECT NULL, 3");

		try
		{
			var values = await Global.ToArrayAsync(database.Accessor.ExecuteAsync<object>(command.QualifiedName), TestContext.Current.CancellationToken);
			Assert.Equal(new object[] { 1L, DBNull.Value }, values);
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ObjectResultUsesFirstColumnAndChecksTrailingStatementsAsync(bool duplicate)
	{
		await this.CheckBatchAsync(table => $"""
			INSERT INTO {table} VALUES (1) RETURNING Id, 'ignored';
			INSERT INTO {table} VALUES ({(duplicate ? 1 : 2)});
			""", duplicate ? 0 : 2, async (name, _, cancellation) =>
		{
			var results = Global.ToArrayAsync(database.Accessor.ExecuteAsync<object>(name), cancellation).AsTask();

			if(duplicate)
				Assert.Equal(1555, (await Assert.ThrowsAsync<DataConstraintException>(() => results)).Code);
			else
				Assert.Equal(1L, Assert.IsType<long>(Assert.Single(await results)));
		});
	}

	[Theory]
	[InlineData("rows", false)]
	[InlineData("scalar", false)]
	[InlineData("nonquery", false)]
	[InlineData("rows", true)]
	[InlineData("scalar", true)]
	[InlineData("nonquery", true)]
	public async Task TrailingConstraintFailurePrecedesFirstResultAsync(string operation, bool ambient)
	{
		var intermediate = ambient ? "SELECT 'ignored' UNION ALL SELECT 'another';" : string.Empty;
		await this.CheckBatchAsync(table => $"""
			INSERT INTO {table} VALUES (1) RETURNING Id;
			{intermediate}
			INSERT INTO {table} VALUES (1);
			""", 0, async (name, count, cancellation) =>
		{
			await using var root = ambient ? new Transaction() : null;
			var error = await Assert.ThrowsAsync<DataConstraintException>(() => this.ExecuteUntilFirstResultAsync(operation, name, cancellation));
			Assert.Equal(DataConstraintKind.PrimaryKey, error.Kind);
			Assert.Equal(SQLiteDriver.NAME, error.DriverName);
			Assert.Equal(1555, error.Code);
			Assert.Equal(1555, Assert.IsType<SqliteException>(error.InnerException).SqliteExtendedErrorCode);

			if(root != null)
			{
				Assert.False(root.Context.IsCompletionRequested);
				Assert.Equal(1L, await database.Accessor.ExecuteScalarAsync(count, cancellation));
				await root.RollbackAsync(cancellation);
				Assert.Equal(Transactions.TransactionStatus.Aborted, root.Context.Status);
			}
		});
	}

	[Theory]
	[InlineData("rows")]
	[InlineData("scalar")]
	[InlineData("nonquery")]
	public async Task LaterResultReadFailureRollsBackAsync(string operation)
	{
		// 第二个结果集首行正常，读取下一行才发生整数溢出。
		await this.CheckBatchAsync(table => $"""
			INSERT INTO {table} VALUES (1) RETURNING Id;
			SELECT 2 UNION ALL SELECT abs(-9223372036854775808);
			""", 0, async (name, _, cancellation) =>
		{
			var error = await Assert.ThrowsAsync<SqliteException>(() => this.ExecuteUntilFirstResultAsync(operation, name, cancellation));
			Assert.Equal(1, error.SqliteErrorCode);
		});
	}

	[Theory]
	[InlineData("rows")]
	[InlineData("scalar")]
	[InlineData("nonquery")]
	public async Task WritableBatchReturnsOnlyFirstResultOrTotalAffectedRowsAsync(string operation)
	{
		await this.CheckBatchAsync(table => $"""
			INSERT INTO {table} VALUES (1);
			SELECT 11 UNION ALL SELECT 12;
			SELECT 'ignored';
			INSERT INTO {table} VALUES (2);
			""", 2, async (name, _, cancellation) =>
		{
			switch(operation)
			{
				case "rows":
					Assert.Equal(new[] { 11, 12 }, await Global.ToArrayAsync(database.Accessor.ExecuteAsync<int>(name), cancellation));
					break;
				case "scalar":
					Assert.Equal(11L, await database.Accessor.ExecuteScalarAsync(name, cancellation));
					break;
				case "nonquery":
					Assert.Equal(2, await database.Accessor.ExecuteAsync(name, cancellation));
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(operation));
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task WritableScalarDistinguishesEmptyResultFromDatabaseNullAsync(bool hasRow)
	{
		await this.CheckBatchAsync(table => $"""
			SELECT NULL WHERE {(hasRow ? 1 : 0)};
			SELECT 42;
			INSERT INTO {table} VALUES (1);
			""", 1, async (name, _, cancellation) =>
		{
			var value = await database.Accessor.ExecuteScalarAsync(name, cancellation);

			if(hasRow)
				Assert.Same(DBNull.Value, value);
			else
				Assert.Null(value);
		});
	}

	private async Task ExecuteUntilFirstResultAsync(string operation, string name, CancellationToken cancellation)
	{
		switch(operation)
		{
			case "rows":
				await using(var iterator = database.Accessor.ExecuteAsync<int>(name).GetAsyncEnumerator(cancellation))
					await iterator.MoveNextAsync();
				break;
			case "scalar":
				await database.Accessor.ExecuteScalarAsync(name, cancellation);
				break;
			case "nonquery":
				await database.Accessor.ExecuteAsync(name, cancellation);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(operation));
		}
	}

	private async Task CheckBatchAsync(Func<string, string> script, long expectedCount, Func<string, string, CancellationToken, Task> execute)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var table = $"Batch{Guid.NewGuid():N}";
		var cancellation = TestContext.Current.CancellationToken;
		await using var connection = SQLiteDriver.Instance.CreateConnection(database.ConnectionSettings.Value);
		await connection.OpenAsync(cancellation);
		await using var check = connection.CreateCommand();
		check.CommandText = $"CREATE TABLE {table} (Id INTEGER PRIMARY KEY)";
		await check.ExecuteNonQueryAsync(cancellation);

		check.CommandText = $"SELECT COUNT(*) FROM {table}";
		var batch = database.Accessor.Mapping.Commands.Add(table, DataCommandMutability.Insert).Script(SQLiteDriver.NAME, script(table));
		var count = database.Accessor.Mapping.Commands.Add($"Count{table}").Script(SQLiteDriver.NAME, check.CommandText);

		try
		{
			await execute(batch.QualifiedName, count.QualifiedName, cancellation);
			Assert.Equal(expectedCount, await check.ExecuteScalarAsync(cancellation));
		}
		finally
		{
			database.Accessor.Mapping.Commands.Remove(count.QualifiedName);
			database.Accessor.Mapping.Commands.Remove(batch.QualifiedName);
			check.CommandText = $"DROP TABLE {table}";
			await check.ExecuteNonQueryAsync();
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task InterruptedExecutingRollsBackIndependentSessionAsync(bool fail)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var command = database.Accessor.Mapping.Commands.Add($"Interrupt{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT 1");
		var cause = new InvalidOperationException();
		DataSession session = null;
		database.Accessor.Executing += InterruptAsync;

		try
		{
			var result = Global.ToArrayAsync(database.Accessor.ExecuteAsync<int>(command.QualifiedName), TestContext.Current.CancellationToken).AsTask();

			if(fail)
				Assert.Same(cause, await Assert.ThrowsAsync<InvalidOperationException>(() => result));
			else
				Assert.Empty(await result);

			Assert.NotNull(session);
			Assert.Equal(Transactions.TransactionStatus.Aborted, session.Completion.Status);
			Assert.Null(session.Connection);
		}
		finally
		{
			database.Accessor.Executing -= InterruptAsync;
			database.Accessor.Mapping.Commands.Remove(command.QualifiedName);
			if(session != null)
				await session.DisposeAsync();
		}

		async ValueTask InterruptAsync(object sender, DataExecutingEventArgs args, CancellationToken token)
		{
			session = ((IDataAccessContext)args.Context).Session;
			await using var lease = await session.AcquireLeaseAsync(cancellation: token);
			if(fail)
				throw cause;

			args.Cancel = true;
		}
	}
}
