using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

using MySqlConnector;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Data.MySql.Tests;

[Collection("Database")]
public class DeadlockTest
{
	private const string UPDATE = "UPDATE Accounts SET Balance=Balance+1";

	[Theory]
	[InlineData(1213, false)]
	[InlineData(1213, true)]
	[InlineData(1206, false)]
	[InlineData(1206, true)]
	[InlineData(1205, false)]
	public Task CommandErrorsAreObservedBeforeErrorHandlersAsync(int code, bool handled) =>
		CheckAsync(code, 0, async (settings, cancellation) =>
		{
			await using IDataAccess accessor = DataAccessProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var command = Mapping.Commands.Script(MySqlDriver.NAME, DataCommandMutability.Update, UPDATE);
			MySqlException cause = null;

			try
			{
				Assert.Equal(1, await accessor.ExecuteAsync(command.QualifiedName, cancellation));
				accessor.Error += OnError;
				var execution = accessor.ExecuteAsync(command.QualifiedName, cancellation).AsTask();

				if(handled)
					Assert.Equal(0, await execution);
				else
					Assert.Same(await Assert.ThrowsAsync<MySqlException>(() => execution), cause);
				accessor.Error -= OnError;
				Assert.Equal(code, cause.Number);

				var session = Assert.IsType<DataSession>(root.Context.Parameters["Zongsoft.Data:DataSession"]);
				var retry = accessor.ExecuteAsync(command.QualifiedName, cancellation).AsTask();

				if(code is 1206 or 1213)
					Assert.Same(cause, await Assert.ThrowsAsync<MySqlException>(() => retry));
				else
					Assert.Equal(1, await retry);

				await AssertCompletionAsync(root, session, code == 1205 ? 0 : code, cause, cancellation);
			}
			finally { Mapping.Commands.Remove(command.QualifiedName); }

			ValueTask OnError(object sender, DataAccessErrorEventArgs args, CancellationToken token)
			{
				cause = Assert.IsType<MySqlException>(args.Exception);
				args.ExceptionHandled = handled;
				return ValueTask.CompletedTask;
			}
		});

	[Fact]
	public async Task CommitWaitsForBoundCommandPreparationAsync()
	{
		var preparing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var result = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
		{
			await using var root = new Transaction();
			await using var session = new DataSession(new DataSource(settings), root.Context);
			var metadata = new DataCommand(null, "Write", DataCommandMutability.Update).Script(MySqlDriver.NAME, UPDATE);
			await using var command = session.Build(null, new ExecutionStatement(metadata));
			Assert.Equal(1, await command.ExecuteNonQueryAsync(cancellation));
			command.CommandText = "UPDATE Accounts SET Balance=42";
			var prepare = command.PrepareAsync(cancellation);
			await preparing.Task.WaitAsync(cancellation);
			var commit = root.CommitAsync(cancellation);
			var waiting = session.IsCompletionRequested && !commit.IsCompleted;
			resume.SetResult();

			Assert.True(waiting);
			await prepare.WaitAsync(cancellation);
			Assert.Equal(TransactionStatus.Committed, (await commit.WaitAsync(cancellation)).Status);
		}, (server, _) =>
		{
			server.Preparing = token =>
			{
				preparing.TrySetResult();
				return resume.Task.WaitAsync(token);
			};

			return Task.FromResult(false);
		});

		Assert.Equal((1, 1, 0, 0), (result.Commands, result.Commits, result.Rollbacks, result.Savepoints));
	}

	[Theory]
	[InlineData(1062, false)]
	[InlineData(1062, true)]
	[InlineData(1452, false)]
	[InlineData(1452, true)]
	[InlineData(1406, false)]
	[InlineData(1406, true)]
	public async Task DeferredCommandMapsUnreadResultErrorAsync(int code, bool stop)
	{
		var result = await MySqlReplay.RunAsync(code, async (settings, cancellation) =>
		{
			await using IDataAccess accessor = DataAccessProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var write = Mapping.Commands.Script(MySqlDriver.NAME, DataCommandMutability.Update, UPDATE);
			var read = Mapping.Commands.Script(MySqlDriver.NAME, "SELECT 1; SELECT test_error()");

			try
			{
				Assert.Equal(1, await accessor.ExecuteAsync(write.QualifiedName, cancellation));
				var rows = 0;
				var error = await Record.ExceptionAsync(async () =>
				{
					await foreach(var value in accessor.ExecuteAsync<int>(read.QualifiedName, cancellation))
					{
						Assert.Equal(1, value);
						rows++;
						if(stop)
							break;
					}
				});

				Assert.Equal(1, rows);
				Assert.IsType(code switch
				{
					1062 => typeof(DataConstraintException),
					1452 => typeof(DataConflictException),
					_ => typeof(DataArgumentException),
				}, error);
				Assert.Equal(code, Assert.IsType<MySqlException>(error.InnerException).Number);
				await root.RollbackAsync();
			}
			finally
			{
				Mapping.Commands.Remove(read.QualifiedName);
				Mapping.Commands.Remove(write.QualifiedName);
			}
		});

		Assert.Equal((2, 0, 1), (result.Commands, result.Commits, result.Rollbacks));
	}

	[Fact]
	public Task EarlyReaderDisposalReportsDeadlockInUnreadStatementAsync() =>
		CheckAsync(1213, 0, async (settings, cancellation) =>
		{
			await using var root = new Transaction();
			await using var session = new DataSession(new DataSource(settings), root.Context);
			var metadata = new DataCommand(null, "Write", DataCommandMutability.Update).Script(MySqlDriver.NAME, UPDATE);
			await using var command = session.Build(null, new ExecutionStatement(metadata));
			Assert.Equal(1, await command.ExecuteNonQueryAsync(cancellation));

			command.CommandText = "SELECT 1; " + UPDATE;
			var reader = await command.ExecuteReaderAsync(cancellation);
			var failure = await Assert.ThrowsAsync<MySqlException>(() => reader.DisposeAsync().AsTask());
			Assert.Equal(1213, failure.Number);
			Assert.Same(failure, await Assert.ThrowsAsync<MySqlException>(() => command.ExecuteNonQueryAsync(cancellation)));
			await AssertCompletionAsync(root, session, 1213, failure, cancellation);
		});

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task FirstRowDeadlockInvalidatesTransactionAsync(bool hasRows) =>
		CheckAsync(1213, 0, async (settings, cancellation) =>
		{
			await using var root = new Transaction();
			await using var session = new DataSession(new DataSource(settings), root.Context);
			var metadata = new DataCommand(null, "Write", DataCommandMutability.Update).Script(MySqlDriver.NAME, UPDATE);
			await using var command = session.Build(null, new ExecutionStatement(metadata));
			Assert.Equal(1, await command.ExecuteNonQueryAsync(cancellation));

			command.CommandText = "SELECT Balance FROM Accounts FOR UPDATE";
			MySqlException failure;

			await using(var reader = await command.ExecuteReaderAsync(cancellation))
			{
				failure = hasRows ?
					Assert.Throws<MySqlException>(() => reader.HasRows) :
					await Assert.ThrowsAsync<MySqlException>(() => reader.ReadAsync(cancellation));
			}

			command.CommandText = UPDATE;
			Assert.Same(failure, await Assert.ThrowsAsync<MySqlException>(() => command.ExecuteNonQueryAsync(cancellation)));
			await AssertCompletionAsync(root, session, 1213, failure, cancellation);
		});

	[Fact]
	public Task BufferedFirstRowDeadlockInvalidatesTransactionAsync() =>
		CheckAsync(1213, 0, async (settings, cancellation) =>
		{
			await using IDataAccess accessor = DataAccessProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var command = Mapping.Commands.Script(MySqlDriver.NAME, DataCommandMutability.Update, "SELECT Balance FROM Accounts FOR UPDATE");

			try
			{
				Assert.Equal(1, await accessor.ExecuteScalarAsync(command.QualifiedName, cancellation));
				var rows = accessor.ExecuteAsync<int>(command.QualifiedName, cancellation);
				var failure = await Assert.ThrowsAsync<MySqlException>(() => Global.ToArrayAsync(rows, cancellation).AsTask());
				Assert.Same(failure, await Assert.ThrowsAsync<MySqlException>(() => accessor.ExecuteScalarAsync(command.QualifiedName, cancellation).AsTask()));
				var session = Assert.IsType<DataSession>(root.Context.Parameters["Zongsoft.Data:DataSession"]);
				await AssertCompletionAsync(root, session, 1213, failure, cancellation);
			}
			finally { Mapping.Commands.Remove(command.QualifiedName); }
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ConversionAndUnreadDeadlockAreBothReportedAsync(bool scalar) =>
		CheckAsync(1213, 0, async (settings, cancellation) =>
		{
			await using IDataAccess accessor = DataAccessProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var write = Mapping.Commands.Script(MySqlDriver.NAME, DataCommandMutability.Update, UPDATE);
			var select = scalar ? "SELECT CAST(REPEAT('9',40) AS DECIMAL(40,0))" : "SELECT 1";
			var batch = Mapping.Commands.Script(MySqlDriver.NAME, DataCommandMutability.Update, select + "; " + UPDATE);

			try
			{
				Assert.Equal(1, await accessor.ExecuteAsync(write.QualifiedName, cancellation));
				var failure = await Assert.ThrowsAsync<AggregateException>(() => scalar ?
					accessor.ExecuteScalarAsync(batch.QualifiedName, cancellation).AsTask() :
					Global.ToArrayAsync(accessor.ExecuteAsync<Guid>(batch.QualifiedName, cancellation), cancellation).AsTask());
				Assert.Equal(2, failure.InnerExceptions.Count);
				Assert.IsType(scalar ? typeof(FormatException) : typeof(InvalidCastException), failure.InnerExceptions[0]);
				var deadlock = Assert.IsType<MySqlException>(failure.InnerExceptions[1]);
				Assert.Same(deadlock, await Assert.ThrowsAsync<MySqlException>(() => accessor.ExecuteAsync(write.QualifiedName, cancellation).AsTask()));
				var session = Assert.IsType<DataSession>(root.Context.Parameters["Zongsoft.Data:DataSession"]);
				await AssertCompletionAsync(root, session, 1213, deadlock, cancellation);
			}
			finally
			{
				Mapping.Commands.Remove(batch.QualifiedName);
				Mapping.Commands.Remove(write.QualifiedName);
			}
		});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task RejectOverlappingWriteWhileProviderReturnsDeadlockAsync(bool borrow) =>
		CheckAsync(1213, 0, async (settings, cancellation) =>
		{
			await using IDataAccess accessor = DataAccessProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var command = Mapping.Commands.Script(MySqlDriver.NAME, DataCommandMutability.Update, UPDATE);

			try
			{
				Assert.Equal(1, await accessor.ExecuteAsync(command.QualifiedName, cancellation));
				var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				using var resume = new ManualResetEventSlim();
				using var listener = new ActivityListener
				{
					ShouldListenTo = source => source.Name == "MySqlConnector",
					Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
					ActivityStopped = activity =>
					{
						// 连接已可复用，异常还未传回会话。将首个失败命令停在此处。
						if(activity.Status == ActivityStatusCode.Error && stopped.TrySetResult())
							resume.Wait(cancellation);
					},
				};
				ActivitySource.AddActivityListener(listener);

				var failed = Task.Run(async () => await accessor.ExecuteAsync(command.QualifiedName, cancellation), cancellation);
				Exception rejected;

				try
				{
					await stopped.Task.WaitAsync(cancellation);
					var active = Assert.IsType<DataSession>(root.Context.Parameters["Zongsoft.Data:DataSession"]);
					rejected = await Record.ExceptionAsync(async () =>
					{
						if(borrow)
						{
							await using var lease = await active.AcquireLeaseAsync(cancellation: cancellation);
						}
						else
							await accessor.ExecuteAsync(command.QualifiedName, cancellation);
					});
				}
				finally { resume.Set(); }

				var deadlock = await Assert.ThrowsAsync<MySqlException>(() => failed);
				Assert.IsType<InvalidOperationException>(rejected);
				var session = Assert.IsType<DataSession>(root.Context.Parameters["Zongsoft.Data:DataSession"]);
				await AssertCompletionAsync(root, session, 1213, deadlock, cancellation);
			}
			finally { Mapping.Commands.Remove(command.QualifiedName); }
		});

	[Fact]
	public async Task CommitWaitingForAnInFlightCommandSeesTheDeadlockAsync()
	{
		var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var respond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		await CheckAsync(1213, 0, async (settings, cancellation) =>
		{
			await using IDataAccess accessor = DataAccessProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var command = Mapping.Commands.Script(MySqlDriver.NAME, DataCommandMutability.Update, UPDATE);

			try
			{
				Assert.Equal(1, await accessor.ExecuteAsync(command.QualifiedName, cancellation));
				var execution = accessor.ExecuteAsync(command.QualifiedName, cancellation).AsTask();
				await sent.Task.WaitAsync(cancellation);
				var commit = root.CommitAsync(cancellation);
				var waiting = !commit.IsCompleted;
				respond.SetResult();

				var error = await Record.ExceptionAsync(() => execution);
				var failure = await Record.ExceptionAsync(() => commit);
				Assert.True(waiting);
				Assert.Equal(1213, Assert.IsType<MySqlException>(error).Number);
				Assert.Same(error, failure);
				Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
			}
			finally { Mapping.Commands.Remove(command.QualifiedName); }
		}, cancellation =>
		{
			sent.SetResult();
			return respond.Task.WaitAsync(cancellation);
		});
	}

	[Theory]
	[InlineData(1213, false)]
	[InlineData(1213, true)]
	[InlineData(1205, true)]
	public Task NativeLeaseMustRetainItsTransactionAsync(int code, bool reuse) =>
		CheckAsync(code, code == 1205 ? 3 : 2, async (settings, cancellation) =>
		{
			await using var root = new Transaction();
			await using var session = new DataSession(new DataSource(settings), root.Context);

			await using(var lease = await session.AcquireLeaseAsync(cancellation: cancellation))
			{
				await using var command = lease.Connection.CreateCommand();
				command.Transaction = lease.Transaction;
				command.CommandText = UPDATE;
				Assert.Equal(1, await command.ExecuteNonQueryAsync(cancellation));
				var error = await Assert.ThrowsAsync<MySqlException>(() => command.ExecuteNonQueryAsync(cancellation));
				Assert.Equal(code, error.Number);
			}

			MySqlException failure = null;
			if(reuse)
			{
				if(code == 1213)
					failure = await Assert.ThrowsAsync<MySqlException>(RetryAsync);
				else
					Assert.Equal(1, await RetryAsync());
			}

			await AssertCompletionAsync(root, session, code == 1213 ? 1305 : 0, failure, cancellation);

			async Task<int> RetryAsync()
			{
				await using var lease = await session.AcquireLeaseAsync(cancellation: cancellation);
				await using var command = lease.Connection.CreateCommand();
				command.Transaction = lease.Transaction;
				command.CommandText = UPDATE;
				return await command.ExecuteNonQueryAsync(cancellation);
			}
		});

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public async Task CancellationDuringSavepointPreventsLeaseDeliveryAsync(int cancelOnRequest)
	{
		using var request = new CancellationTokenSource();

		await CheckAsync(0, cancelOnRequest + 1, async (settings, cancellation) =>
		{
			await using var root = new Transaction();
			await using var session = new DataSession(new DataSource(settings), root.Context);

			if(cancelOnRequest == 2)
			{
				await using var first = await session.AcquireLeaseAsync(cancellation: cancellation);
			}

			await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
			{
				await using var lease = await session.AcquireLeaseAsync(cancellation: request.Token);
			});

			await AssertCompletionAsync(root, session, 0, null, cancellation);
		}, onSavepoint: count =>
		{
			if(count == cancelOnRequest)
				request.Cancel();
		});
	}

	private static async Task AssertCompletionAsync(Transaction root, DataSession session, int code, MySqlException failure, CancellationToken cancellation)
	{
		var condition = Assert.IsAssignableFrom<Zongsoft.Common.IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
		if(code == 0)
		{
			var result = await root.CommitAsync(cancellation);
			Assert.Equal(TransactionStatus.Committed, result.Status);
			Assert.Empty(result.Failures);
			Assert.True(await condition.PredicateAsync(null, cancellation));
		}
		else
		{
			var error = await Assert.ThrowsAsync<MySqlException>(() => root.CommitAsync(cancellation));
			Assert.Equal(code, error.Number);
			if(failure != null)
				Assert.Same(failure, error);
			Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
			Assert.False(await condition.PredicateAsync(null, cancellation));
			var fault = Assert.Single(root.Context.Completion.Failures);
			Assert.Equal(TransactionFailureKind.Commit, fault.Kind);
			Assert.Same(error, fault.Exception);
		}

		Assert.Equal(root.Context.Status, session.Completion.Status);
	}

	private static async Task CheckAsync(int code, int savepointRequests, Func<Configuration.MySqlConnectionSettings, CancellationToken, Task> check, Func<CancellationToken, Task> beforeError = null, Action<int> onSavepoint = null)
	{
		var result = await MySqlReplay.RunAsync(code, check, beforeError: beforeError, onSavepoint: onSavepoint);
		Assert.Equal(code switch { 0 => (0, 1, 0), 1205 => (3, 1, 0), _ => (2, 0, 1) }, (result.Commands, result.Commits, result.Rollbacks));
		Assert.Equal(savepointRequests, result.Savepoints);
	}
}
