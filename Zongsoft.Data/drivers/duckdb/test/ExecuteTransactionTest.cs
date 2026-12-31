using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

using DuckDB.NET.Data;
using DuckDB.NET.Native;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.DuckDB.Tests;

[Collection("Database")]
public class ExecuteTransactionTest(DatabaseFixture database)
{
	[Fact]
	public async Task AnonymousCommandPreservesNumericDefaultsAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		await CheckAsync("signbit", DataType.Double, 0D, double.NegativeZero, false, true);
		await CheckAsync("typeof", DataType.Decimal, 12.3M, 12.3000M, "DECIMAL(3,1)", "DECIMAL(6,4)");

		async Task CheckAsync(string function, DataType type, object first, object second, object expected, object other)
		{
			var sql = $"SELECT {function}($value) AS value_{Guid.NewGuid():N}";
			var command = Register(first);

			try
			{
				Assert.Throws<InvalidOperationException>(() => Register(second));
				Assert.Equal(expected, await database.Accessor.ExecuteScalarAsync(command.QualifiedName, TestContext.Current.CancellationToken));
				database.Accessor.Mapping.Commands.Remove(command.QualifiedName);
				command = Register(second);
				Assert.Equal(other, await database.Accessor.ExecuteScalarAsync(command.QualifiedName, TestContext.Current.CancellationToken));
			}
			finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }

			IDataCommand Register(object value) => database.Accessor.Mapping.Commands.Script(DuckDBDriver.NAME, sql, new DataCommandParameter("value", type, value));
		}
	}

	[Fact]
	public void LoadedPackageAssembliesMatch() => Zongsoft.Data.Tests.DriverFeatureTestBase.AssertPackageAssemblies<DuckDBDriver>();

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DriverValidationCannotBeOverriddenAsync(bool isolated)
	{
		await this.CheckBatchAsync(table => $"INSERT INTO {table} VALUES (42)", 0, async (name, _, cancellation) =>
		{
			Common.IDataSource source = isolated ? new IsolatedSource(database.ConnectionSettings) : new Common.DataSource(database.ConnectionSettings);
			if(!isolated)
				source.Features.Set<Zongsoft.Common.IValidator<DbTransaction>>(new ConnectionValidator());

			await using var root = new Transaction();
			var condition = Assert.IsAssignableFrom<Zongsoft.Common.IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
			await using var session = new Common.DataSession(source, root.Context);
			await this.InvalidateAsync(session, name, cancellation);

			var failure = await Assert.ThrowsAsync<DuckDBException>(() => root.CommitAsync(cancellation));
			Assert.Equal(DuckDBErrorType.Transaction, failure.ErrorType);
			Assert.Same(failure, session.Completion.Exception);
			Assert.Equal(Transactions.TransactionStatus.Aborted, session.Completion.Status);
			Assert.Equal(Transactions.TransactionStatus.Aborted, root.Context.Status);
			Assert.False(await condition.PredicateAsync(null, cancellation));
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AbortedBatchCannotAcknowledgeCommitAsync(bool handled)
	{
		await this.CheckBatchAsync(table => $"""
			INSERT INTO {table} VALUES (42);
			INSERT INTO {table} VALUES (1) RETURNING Id;
			INSERT INTO {table} VALUES (1);
			""", 0, async (name, _, cancellation) =>
		{
			await using var root = new Transaction();
			var condition = Assert.IsAssignableFrom<Zongsoft.Common.IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
			Exception cause = null;
			database.Accessor.Error += OnError;

			try
			{
				var result = database.Accessor.ExecuteScalarAsync(name, cancellation).AsTask();
				if(handled)
					Assert.Null(await result);
				else
					Assert.Same(await Assert.ThrowsAsync<DuckDBException>(() => result), cause);
			}
			finally { database.Accessor.Error -= OnError; }

			Assert.Equal(DuckDBErrorType.Constraint, Assert.IsType<DuckDBException>(cause).ErrorType);
			Assert.False(root.Context.IsCompletionRequested);
			var error = await Assert.ThrowsAsync<DuckDBException>(() => root.CommitAsync(cancellation));
			Assert.Equal(DuckDBErrorType.Transaction, error.ErrorType);
			Assert.Equal(Transactions.TransactionStatus.Aborted, root.Context.Status);
			Assert.False(await condition.PredicateAsync(null, cancellation));
			Assert.Same(error, await Assert.ThrowsAsync<DuckDBException>(() => root.CommitAsync(cancellation)));

			ValueTask OnError(object sender, DataAccessErrorEventArgs args, CancellationToken token)
			{
				cause = args.Exception;
				args.ExceptionHandled = handled;
				return ValueTask.CompletedTask;
			}
		});
	}

	[Fact]
	public async Task MissingTableAbortsPriorWritesAsync()
	{
		await this.CheckBatchAsync(table => $"""
			INSERT INTO {table} VALUES (1) RETURNING Id;
			SELECT * FROM {table}_Missing;
			""", 0, async (name, _, cancellation) =>
		{
			await using var root = new Transaction();

			await Assert.ThrowsAsync<DuckDBException>(() => database.Accessor.ExecuteScalarAsync(name, cancellation).AsTask());
			var error = await Assert.ThrowsAsync<DuckDBException>(() => root.CommitAsync(cancellation));

			Assert.Equal(DuckDBErrorType.Transaction, error.ErrorType);
			Assert.Equal(Transactions.TransactionStatus.Aborted, root.Context.Status);
		});
	}

	[Fact]
	public async Task NativeLeaseFailurePreventsStandaloneCommitAsync()
	{
		await this.CheckBatchAsync(table => $"INSERT INTO {table} VALUES (42)", 0, async (name, _, cancellation) =>
		{
			await using var session = new Common.DataSession(new Common.DataSource(database.ConnectionSettings));
			await this.InvalidateAsync(session, name, cancellation);

			var error = await Assert.ThrowsAsync<DuckDBException>(() => session.CommitAsync(cancellation).AsTask());
			Assert.Equal(Transactions.TransactionStatus.Aborted, session.Completion.Status);
			Assert.Same(error, session.Completion.Exception);
		});
	}

	[Theory]
	[InlineData(false, null)]
	[InlineData(true, null)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	[InlineData(true, false)]
	public async Task WritableScalarExecutesTrailingStatementsBeforeReturningAsync(bool duplicate, bool? ambientCommit)
	{
		var intermediate = ambientCommit.HasValue ? "SELECT 11 UNION ALL SELECT 12;" : string.Empty;
		await this.CheckBatchAsync(table => $"""
			INSERT INTO {table} VALUES (1) RETURNING Id, 'ignored';
			{intermediate}
			INSERT INTO {table} VALUES ({(duplicate ? 1 : 2)});
			""", duplicate || ambientCommit == false ? 0 : 2, async (name, check, cancellation) =>
		{
			await using var root = ambientCommit.HasValue ? new Transaction() : null;
			var result = database.Accessor.ExecuteScalarAsync(name, cancellation).AsTask();

			if(duplicate)
				await Assert.ThrowsAsync<DuckDBException>(() => result);
			else
				Assert.Equal(1, await result);

			if(root != null)
			{
				Assert.False(root.Context.IsCompletionRequested);
				Assert.Equal(0L, await check.ExecuteScalarAsync(cancellation));

				if(ambientCommit == true)
					await root.CommitAsync(cancellation);
				else
					await root.RollbackAsync(cancellation);

				Assert.Equal(ambientCommit == true ? Transactions.TransactionStatus.Committed : Transactions.TransactionStatus.Aborted, root.Context.Status);
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task WritableScalarDistinguishesEmptyResultFromDatabaseNullAsync(bool hasRow)
	{
		await this.CheckBatchAsync(table => $"""
			SELECT NULL::INTEGER WHERE {(hasRow ? "TRUE" : "FALSE")};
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

	[Fact]
	public async Task WritableScalarReturnsFirstRowAndColumnAsync()
	{
		await this.CheckBatchAsync(table => $"""
			SELECT 11, 12 UNION ALL SELECT 13, 14 ORDER BY 1;
			INSERT INTO {table} VALUES (1);
			""", 1, async (name, _, cancellation) =>
		{
			Assert.Equal(11, await database.Accessor.ExecuteScalarAsync(name, cancellation));
		});
	}

	[Fact]
	public async Task PreCancelledWritableScalarSkipsTheEntireBatchAsync()
	{
		await this.CheckBatchAsync(table => $"""
			INSERT INTO {table} VALUES (1) RETURNING Id;
			INSERT INTO {table} VALUES (2);
			""", 0, async (name, check, _) =>
		{
			var statement = new Common.Expressions.ExecutionStatement(database.Accessor.Mapping.Commands[name]);
			await using var command = DuckDBDriver.Instance.CreateCommand(null, statement);
			command.Connection = check.Connection;
			var cancellation = new CancellationToken(true);
			var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => command.ExecuteScalarAsync(cancellation));
			Assert.Equal(cancellation, error.CancellationToken);
		});
	}

	[Fact]
	public async Task ReadOnlyAndRawScalarsStopAfterFirstRowAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var cancellation = TestContext.Current.CancellationToken;
		const string SCRIPT = "SELECT 42; SELECT error('Unexpected statement');";
		var command = database.Accessor.Mapping.Commands.Add($"Read{Guid.NewGuid():N}", DataCommandMutability.None)
			.Script(DuckDBDriver.NAME, SCRIPT);

		try
		{
			Assert.Equal(42, await database.Accessor.ExecuteScalarAsync(command.QualifiedName, cancellation));
			await using var connection = DuckDBDriver.Instance.CreateConnection(database.ConnectionSettings.Value);
			await connection.OpenAsync(cancellation);
			await using var raw = DuckDBDriver.Instance.CreateCommand(SCRIPT);
			raw.Connection = connection;
			Assert.Equal(42, await raw.ExecuteScalarAsync(cancellation));
		}
		finally { database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }
	}

	private async Task InvalidateAsync(Common.DataSession session, string name, CancellationToken cancellation)
	{
		await using var lease = await session.AcquireLeaseAsync(cancellation: cancellation);
		await using var command = lease.Connection.CreateCommand();
		Assert.IsType<DuckDBTransaction>(lease.Transaction);
		Assert.Same(lease.Transaction, command.Transaction);
		command.CommandText = database.Accessor.Mapping.Commands[name].Scriptor.GetScript(DuckDBDriver.NAME);
		await command.ExecuteNonQueryAsync(cancellation);
		var error = await Assert.ThrowsAsync<DuckDBException>(() => command.ExecuteNonQueryAsync(cancellation));
		Assert.Equal(DuckDBErrorType.Constraint, error.ErrorType);
	}

	private sealed class IsolatedSource(Zongsoft.Configuration.IConnectionSettings settings) : Common.DataSource(settings), Common.IDataSource
	{
		Common.FeatureCollection Common.IDataSource.Features { get; } = new();
	}

	private sealed class ConnectionValidator : Zongsoft.Common.IValidator<DbTransaction>
	{
		public bool Validate(DbTransaction transaction, object argument, Action<string> failure = null) => transaction.Connection.State == System.Data.ConnectionState.Open;
		public Task<bool> ValidateAsync(DbTransaction transaction, object argument, Action<string> failure = null, CancellationToken cancellation = default) =>
			Task.FromResult(this.Validate(transaction, argument, failure));
	}

	private async Task CheckBatchAsync(Func<string, string> script, long expectedCount, Func<string, DbCommand, CancellationToken, Task> execute)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var table = $"Batch{Guid.NewGuid():N}";
		var cancellation = TestContext.Current.CancellationToken;
		await using var connection = DuckDBDriver.Instance.CreateConnection(database.ConnectionSettings.Value);
		await connection.OpenAsync(cancellation);
		await using var check = connection.CreateCommand();
		check.CommandText = $"CREATE TABLE {table} (Id INTEGER PRIMARY KEY)";
		await check.ExecuteNonQueryAsync(cancellation);

		try
		{
			var batch = database.Accessor.Mapping.Commands.Add(table, DataCommandMutability.Insert).Script(DuckDBDriver.NAME, script(table));
			check.CommandText = $"SELECT COUNT(*) FROM {table}";
			await execute(batch.QualifiedName, check, cancellation);
			Assert.Equal(expectedCount, await check.ExecuteScalarAsync(cancellation));
		}
		finally
		{
			database.Accessor.Mapping.Commands.Remove(table);
			check.CommandText = $"DROP TABLE {table}";
			await check.ExecuteNonQueryAsync();
		}
	}
}
