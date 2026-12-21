using System;
using System.Threading.Tasks;

using Npgsql;

using Zongsoft.Data.Common;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Data.PostgreSql.Tests;

[Collection("Database")]
public class CommitValidationTest(DatabaseFixture database)
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CommitDependsOnRecoveryAfterUniqueViolationAsync(bool recover)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var cancellation = TestContext.Current.CancellationToken;
		var table = $"validation_{Guid.NewGuid():N}";
		await using var connection = PostgreSqlDriver.Instance.CreateConnection(database.ConnectionSettings.Value);
		await connection.OpenAsync(cancellation);
		await using var check = connection.CreateCommand();
		check.CommandText = $"CREATE TABLE {table} (id integer PRIMARY KEY)";
		await check.ExecuteNonQueryAsync(cancellation);

		try
		{
			await using var root = new Transaction();
			var condition = Assert.IsAssignableFrom<Zongsoft.Common.IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
			await using var session = new DataSession(new DataSource(database.ConnectionSettings), root.Context);

			await using(var lease = await session.AcquireLeaseAsync(cancellation: cancellation))
			{
				await using var command = lease.Connection.CreateCommand();
				command.Transaction = lease.Transaction;
				command.CommandText = $"INSERT INTO {table} VALUES (1)";
				await command.ExecuteNonQueryAsync(cancellation);

				if(recover)
					await lease.Transaction.SaveAsync("before_duplicate", cancellation);

				var duplicate = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(cancellation));
				Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);

				if(recover)
					await lease.Transaction.RollbackAsync("before_duplicate", cancellation);
			}

			if(recover)
			{
				var result = await root.CommitAsync(cancellation);
				Assert.Equal(TransactionStatus.Committed, result.Status);
				Assert.Empty(result.Failures);
			}
			else
			{
				var error = await Assert.ThrowsAsync<PostgresException>(() => root.CommitAsync(cancellation));
				Assert.Equal(PostgresErrorCodes.InFailedSqlTransaction, error.SqlState);
				Assert.Same(error, await Assert.ThrowsAsync<PostgresException>(() => root.CommitAsync(cancellation)));
				Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
				var failure = Assert.Single(root.Context.Completion.Failures);
				Assert.Equal(TransactionFailureKind.Commit, failure.Kind);
				Assert.Same(error, failure.Exception);
			}

			Assert.Equal(root.Context.Status, session.Completion.Status);
			Assert.Equal(recover, await condition.PredicateAsync(null, cancellation));
			check.CommandText = $"SELECT COUNT(*) FROM {table}";
			Assert.Equal(recover ? 1L : 0L, await check.ExecuteScalarAsync(cancellation));
		}
		finally
		{
			check.CommandText = $"DROP TABLE {table}";
			await check.ExecuteNonQueryAsync();
		}
	}
}
