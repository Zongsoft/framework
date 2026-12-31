using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Features;
using Zongsoft.Data.Transactions;
using Zongsoft.Diagnostics;

namespace Zongsoft.Data.Tests;

public partial class DataConnectorTest
{
	[Fact]
	public async Task ReaderUsesSessionFieldConverterAsync()
	{
		var driver = new DataDriverMocker();
		var source = new DataSourceMocker(driver);
		source.Features.Set<Func<DbColumn, Exploring.Field>>(column => column.ToField(DataType.UInt32));

		await using var session = new DataSession(source);
		await using var command = session.Build(null, null);
		var cancellation = TestContext.Current.CancellationToken;

		// 打开读取器后不应再向数据源请求特性。
		driver.Execute = _ =>
		{
			source.FeatureFailure = new InvalidOperationException();
			return Task.CompletedTask;
		};

		await using(var reader = await command.ExecuteReaderAsync(cancellation))
		{
			var fields = await reader.GetFieldsAsync(cancellation);

			Assert.Equal(DataType.UInt32, Assert.Single(fields).Type);
		}

		Assert.Equal(1, Assert.Single(driver.Commands).Reader.DisposeCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SharedReader_ProtectsSchemaUntilCompletionAsync(bool table)
	{
		var pending = NewGate();
		var driver = new DataDriverMocker { ReadSchema = _ => pending.Task };
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var command = session.Build(null, null);
		var cancellation = TestContext.Current.CancellationToken;
		await using var reader = await command.ExecuteReaderAsync(cancellation);

		Task read = table ? reader.GetSchemaTableAsync(cancellation) : reader.GetFieldsAsync(cancellation).AsTask();

		try
		{
			Assert.False(read.IsCompleted);
			await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ReadAsync(cancellation).WaitAsync(_timeout));
			await Assert.ThrowsAsync<InvalidOperationException>(() => reader.DisposeAsync().AsTask().WaitAsync(_timeout));

			Assert.Equal(0, Assert.Single(driver.Commands).Reader.DisposeCount);
		}
		finally
		{
			pending.TrySetResult();
			await read.WaitAsync(_timeout);
		}

		Assert.True(await reader.ReadAsync(cancellation));
		await reader.DisposeAsync();

		Assert.Equal(1, Assert.Single(driver.Commands).Reader.DisposeCount);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public async Task SharedReader_RejectsConcurrentDisposalUntilReadReturns(int operation)
	{
		await using var root = new Transaction();
		var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var driver = new DataDriverMocker();
		driver.Read = driver.NextResult = driver.ReadField = _ => pending.Task;
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		var read = operation switch
		{
			0 => reader.ReadAsync(),
			1 => reader.NextResultAsync(),
			2 => reader.GetFieldValueAsync<bool>(0),
			_ => reader.IsDBNullAsync(0),
		};
		var commit = root.CommitAsync();

		try
		{
			await Assert.ThrowsAsync<InvalidOperationException>(() => reader.CloseAsync().WaitAsync(_timeout));
			await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ReadAsync().WaitAsync(_timeout));
			await Assert.ThrowsAsync<InvalidOperationException>(() => reader.GetColumnSchemaAsync().WaitAsync(_timeout));
			await Assert.ThrowsAsync<InvalidOperationException>(() => reader.GetSchemaTableAsync().WaitAsync(_timeout));
			await Assert.ThrowsAsync<InvalidOperationException>(() => reader.GetFieldsAsync().AsTask().WaitAsync(_timeout));
			Assert.Throws<InvalidOperationException>(() => reader.GetColumnSchema());
			Assert.Throws<InvalidOperationException>(() => reader.GetSchemaTable());

			Assert.False(reader.IsClosed);
			await Assert.ThrowsAsync<InvalidOperationException>(() => commit);
			Assert.False(Assert.Single(driver.Connections).IsDisposed);
		}
		finally
		{
			pending.TrySetResult(true);
			Assert.True(await read.WaitAsync(_timeout));
		}

		await reader.DisposeAsync();
		await root.CommitAsync().WaitAsync(_timeout);
		Assert.Equal(TransactionStatus.Committed, root.Context.Status);
		Assert.Equal(1, Assert.Single(driver.Commands).Reader.DisposeCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SharedReader_EndsProtectionAfterReadFailure(bool cancel)
	{
		await using var root = new Transaction();
		var failure = new ApplicationException();
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		using var cancellation = new CancellationTokenSource();
		driver.Read = async token =>
		{
			await Task.Yield();
			if(cancel)
				cancellation.Cancel();

			token.ThrowIfCancellationRequested();
			throw failure;
		};

		if(cancel)
		{
			var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadAsync(cancellation.Token));
			Assert.Equal(cancellation.Token, error.CancellationToken);
		}
		else
			Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => reader.ReadAsync(cancellation.Token)));

		driver.Read = _ => Task.FromResult(true);
		Assert.True(await reader.ReadAsync());
		await reader.DisposeAsync();
		await root.RollbackAsync().WaitAsync(_timeout);
		Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
		Assert.Equal(1, Assert.Single(driver.Commands).Reader.DisposeCount);
	}

	[Fact]
	public async Task SharedReader_ProviderCannotStartAnotherReadOnCapturedContext()
	{
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		driver.Read = async _ =>
		{
			await Task.Yield();
			await Assert.ThrowsAsync<InvalidOperationException>(() => reader.NextResultAsync());
			return true;
		};

		Assert.True(await reader.ReadAsync().WaitAsync(_timeout));
		Assert.Equal(0, Assert.Single(driver.Commands).Reader.NextResultCount);
	}

	[Fact]
	public async Task ReaderActivity_ExpiredInnerScopeKeepsActiveOuterScope()
	{
		await using var outer = new DataSession(new DataSourceMocker());
		await using var command = outer.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		var driver = new DataDriverMocker();
		await using var inner = new DataSession(new DataSourceMocker(driver));
		await using var other = inner.Build(null, null);
		await using var nested = await other.ExecuteReaderAsync();
		var resume = NewGate();
		Task delayed = null;
		driver.Read = _ =>
		{
			delayed = ContinueAsync();
			return Task.FromResult(true);
		};

		using(DataSession.GuardReader(reader))
		{
			Assert.True(await nested.ReadAsync());
			resume.TrySetResult();
			await delayed.WaitAsync(_timeout);
			Assert.False(outer.IsCompletionRequested);
		}

		await reader.DisposeAsync();
		await outer.CommitAsync().AsTask().WaitAsync(_timeout);

		async Task ContinueAsync()
		{
			await resume.Task;
			await nested.DisposeAsync();
			await inner.CommitAsync();
			await Assert.ThrowsAsync<InvalidOperationException>(() => outer.CommitAsync().AsTask().WaitAsync(_timeout));
		}
	}

	[Fact]
	public async Task ReaderDisposal_RefusesNewReadsAsSoonAsClosingStarts()
	{
		var closing = NewGate();
		var resume = NewGate();
		var driver = new DataDriverMocker { ReaderDispose = () => { closing.TrySetResult(); return resume.Task; } };
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		var release = reader.DisposeAsync().AsTask();

		try
		{
			await closing.Task.WaitAsync(_timeout);
			await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.ReadAsync());
			await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.NextResultAsync());
			await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.IsDBNullAsync(0));
			await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.GetFieldValueAsync<bool>(0));
			await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.GetColumnSchemaAsync());
			await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.GetSchemaTableAsync());
			await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.GetFieldsAsync().AsTask());
			Assert.Throws<ObjectDisposedException>(() => reader.GetColumnSchema());
			Assert.Throws<ObjectDisposedException>(() => reader.GetSchemaTable());

			Assert.Same(release, reader.DisposeAsync().AsTask());
		}
		finally { resume.TrySetResult(); }

		await release.WaitAsync(_timeout);

		await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.ReadAsync());
		await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.GetColumnSchemaAsync());
		await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.GetSchemaTableAsync());
		await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.GetFieldsAsync().AsTask());
		Assert.Throws<ObjectDisposedException>(() => reader.GetColumnSchema());
		Assert.Throws<ObjectDisposedException>(() => reader.GetSchemaTable());
		Assert.Equal(0, Assert.Single(driver.Commands).Reader.ReadCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReaderActivity_RejectsFirstDisposalBeforeReturningLease(bool nextResult)
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		var entered = NewGate();
		var proceed = NewGate();
		Exception failure = null;
		driver.Read = driver.NextResult = async _ =>
		{
			entered.TrySetResult();
			await proceed.Task;
			failure = await Record.ExceptionAsync(() => reader.CloseAsync().WaitAsync(_timeout));
			return false;
		};

		var read = nextResult ? reader.NextResultAsync() : reader.ReadAsync();
		await entered.Task.WaitAsync(_timeout);
		var commit = root.CommitAsync();
		proceed.TrySetResult();
		Assert.False(await read.WaitAsync(_timeout));
		Assert.IsType<InvalidOperationException>(failure);
		await Assert.ThrowsAsync<InvalidOperationException>(() => commit);
		Assert.False(reader.IsClosed);
		Assert.False(Assert.Single(driver.Connections).IsDisposed);
		await reader.DisposeAsync();
		await root.CommitAsync().WaitAsync(_timeout);
		Assert.Equal(TransactionStatus.Committed, root.Context.Status);
		Assert.Equal(1, Assert.Single(driver.Commands).Reader.DisposeCount);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task FieldReading_ProtectsSharedLeaseWithoutWrappingIndependentTask(bool checkNull)
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		await using var standalone = new DataSession(new DataSourceMocker(driver));
		await using var primary = standalone.Build(null, null);
		await using var sharedReader = await primary.ExecuteReaderAsync();
		await using var other = standalone.Build(null, null);
		await using var independent = await other.ExecuteReaderAsync();
		using var cancellation = new CancellationTokenSource();
		var field = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		driver.ReadField = token =>
		{
			Assert.Equal(cancellation.Token, token);
			return field.Task;
		};

		var pending = checkNull ? independent.IsDBNullAsync(0, cancellation.Token) : independent.GetFieldValueAsync<bool>(0, cancellation.Token);
		Assert.Same(field.Task, pending);

		using(DataSession.GuardReader(reader))
		{
			var shared = checkNull ? reader.IsDBNullAsync(0, cancellation.Token) : reader.GetFieldValueAsync<bool>(0, cancellation.Token);
			Assert.NotSame(field.Task, shared);
			await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ReadAsync());
			field.SetResult(true);
			Assert.True(await shared);
			await Assert.ThrowsAsync<InvalidOperationException>(() => reader.CloseAsync().WaitAsync(_timeout));
		}

		Assert.True(await pending);
		var resume = NewGate();
		Task delayed = null;
		driver.ReadField = async _ =>
		{
			await Task.Yield();
			await Assert.ThrowsAsync<InvalidOperationException>(() => reader.CloseAsync().WaitAsync(_timeout));
			await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync().WaitAsync(_timeout));
			delayed = CloseAsync();
			return true;
		};

		Assert.True(await (checkNull ? reader.IsDBNullAsync(0, cancellation.Token) : reader.GetFieldValueAsync<bool>(0, cancellation.Token)));
		Assert.False(root.Context.IsCompletionRequested);
		resume.TrySetResult();
		await delayed.WaitAsync(_timeout);
		Assert.True(reader.IsClosed);
		await root.CommitAsync();

		async Task CloseAsync()
		{
			await resume.Task;
			await reader.CloseAsync();
		}
	}

	[Fact]
	public async Task CommandDisposal_RejectsOnlyItsOwnReentry()
	{
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var command = session.Build(null, null);
		var entered = NewGate();
		var proceed = NewGate();
		Exception reentry = null;
		driver.CommandDispose = async () =>
		{
			entered.TrySetResult();
			await proceed.Task;
			reentry = await Record.ExceptionAsync(() => command.DisposeAsync().AsTask().WaitAsync(_timeout));
		};

		var first = command.DisposeAsync().AsTask();
		await entered.Task.WaitAsync(_timeout);
		var second = command.DisposeAsync().AsTask();
		proceed.TrySetResult();
		Assert.Same(first, second);
		await first.WaitAsync(_timeout + _timeout);
		Assert.IsType<InvalidOperationException>(reentry);
		await command.DisposeAsync();
		Assert.Equal(1, Assert.Single(driver.Commands).DisposeCount);
	}

	[Theory]
	[InlineData(TerminationFailure.Commit, false)]
	[InlineData(TerminationFailure.Commit, true)]
	[InlineData(TerminationFailure.TransactionDispose, false)]
	[InlineData(TerminationFailure.TransactionDispose, true)]
	[InlineData(TerminationFailure.ConnectionDispose, false)]
	[InlineData(TerminationFailure.ConnectionDispose, true)]
	public async Task SessionCompletion_PendingCommitOrCleanup_SharedByAllCallers(TerminationFailure stage, bool fail)
	{
		var entered = NewGate();
		var release = NewGate();
		var failure = new InvalidOperationException();
		var driver = new DataDriverMocker();

		if(stage == TerminationFailure.Commit)
			driver.Commit = cancellation =>
			{
				Assert.False(cancellation.CanBeCanceled);
				return WaitAsync();
			};
		else if(stage == TerminationFailure.TransactionDispose)
			driver.TransactionDispose = WaitAsync;
		else
			driver.ConnectionDispose = WaitAsync;

		var session = new DataSession(new DataSourceMocker(driver));
		await using var lease = await session.AcquireLeaseAsync();
		var connection = Assert.IsType<DbConnectionMocker>(lease.Connection);
		var transaction = Assert.IsType<DbTransactionMocker>(lease.Transaction);

		await lease.DisposeAsync();

		try
		{
			var first = session.CommitAsync().AsTask();
			await entered.Task.WaitAsync(_timeout);

			using var cancellation = new CancellationTokenSource();
			cancellation.Cancel();

			var disposal = session.DisposeAsync().AsTask();
			var others = new[] { session.CommitAsync(cancellation.Token).AsTask(), session.RollbackAsync(cancellation.Token).AsTask(), disposal };

			Assert.Same(disposal, session.DisposeAsync().AsTask());
			Assert.False(first.IsCompleted);
			Assert.All(others, task => Assert.False(task.IsCompleted));

			if(fail)
				release.SetException(failure);
			else
				release.SetResult();

			foreach(var pending in new[] { first, others[0] })
			{
				if(fail && stage == TerminationFailure.Commit)
					Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => pending.WaitAsync(_timeout)));
				else
					await pending.WaitAsync(_timeout);
			}

			if(fail && stage == TerminationFailure.Commit)
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => others[1]));
			else
				await Assert.ThrowsAsync<DataException>(() => others[1]);

			await disposal.WaitAsync(_timeout);
			Assert.True(session.IsCompleted);
			Assert.Equal(fail && stage == TerminationFailure.Commit ? TransactionStatus.Undetermined : TransactionStatus.Committed, session.Completion.Status);
			Assert.Equal(fail && stage == TerminationFailure.Commit, session.Completion.Exception != null);
			Assert.Equal(1, transaction.CommitCount);
			Assert.Equal(0, transaction.RollbackCount);
			Assert.Equal(1, transaction.DisposeCount);
			Assert.Equal(1, connection.DisposeCount);
		}
		finally
		{
			release.TrySetResult();
			await Record.ExceptionAsync(() => session.DisposeAsync().AsTask().WaitAsync(_timeout));
		}

		async Task WaitAsync()
		{
			entered.TrySetResult();
			await release.Task;
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ConnectionLease_DisposeAsync_PendingOwnedOrLastSharedRelease_SharesOutcome(bool owned, bool fail)
	{
		var entered = NewGate();
		var release = NewGate();
		var failure = new InvalidOperationException();
		var driver = new DataDriverMocker
		{
			ConnectionDispose = async () =>
			{
				entered.TrySetResult();
				await release.Task;
			},
		};

		var source = new DataSourceMocker(driver);

		if(owned)
			source.Features.Set<ITransactionFeature>(new TransactionFeature(suppressed: true));

		var session = new DataSession(source);
		var lease = await session.AcquireLeaseAsync();
		var connection = Assert.IsType<DbConnectionMocker>(lease.Connection);
		var completion = session.DisposeAsync().AsTask();

		try
		{
			if(owned)
			{
				await completion.WaitAsync(_timeout);
				Assert.Equal(0, connection.DisposeCount);
			}
			else
				Assert.False(completion.IsCompleted);

			var first = lease.DisposeAsync().AsTask();

			await entered.Task.WaitAsync(_timeout);
			Assert.Same(first, lease.DisposeAsync().AsTask());
			Assert.False(first.IsCompleted);

			if(fail)
				release.SetException(failure);
			else
				release.SetResult();

			if(fail && owned)
			{
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => first.WaitAsync(_timeout)));
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => lease.DisposeAsync().AsTask()));
			}
			else
			{
				await Task.WhenAll(first, completion).WaitAsync(_timeout);
				Assert.Null(session.Completion.Exception);
			}

			Assert.Equal(1, connection.DisposeCount);
		}
		finally
		{
			release.TrySetResult();
			await Record.ExceptionAsync(() => lease.DisposeAsync().AsTask().WaitAsync(_timeout));
			await Record.ExceptionAsync(() => session.DisposeAsync().AsTask().WaitAsync(_timeout));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AcquireLeaseAsync_PendingBeginTransaction_UsesAsyncProviderAndRestoresActivity(bool cancel)
	{
		var entered = NewGate();
		var release = NewGate();
		var failure = new InvalidOperationException();
		using var cancellation = new CancellationTokenSource();

		var driver = new DataDriverMocker
		{
			Begin = async token =>
			{
				Assert.Equal(cancellation.Token, token);
				entered.TrySetResult();
				await release.Task.WaitAsync(token);
			},
		};

		await using var session = new DataSession(new DataSourceMocker(driver));
		var acquisition = session.AcquireLeaseAsync(cancellation: cancellation.Token).AsTask();

		try
		{
			await entered.Task.WaitAsync(_timeout);

			var connection = Assert.Single(driver.Connections);
			Assert.Equal(ConnectionState.Open, connection.State);
			Assert.Equal(1, connection.OpenCount);
			Assert.Equal(1, connection.BeginCount);
			Assert.Null(session.Transaction);

			var pending = session.DisposeAsync().AsTask();
			Assert.False(pending.IsCompleted);

			if(cancel)
			{
				cancellation.Cancel();
				var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => acquisition.WaitAsync(_timeout));
				Assert.Equal(cancellation.Token, exception.CancellationToken);
			}
			else
			{
				release.SetException(failure);
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => acquisition.WaitAsync(_timeout)));
			}

			await pending.WaitAsync(_timeout);
			Assert.Null(session.Connection);
			Assert.Null(session.Transaction);
			Assert.Equal(1, connection.DisposeCount);
			Assert.Equal(ConnectionState.Closed, connection.State);
		}
		finally
		{
			release.TrySetResult();
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SessionReader_DisposeAsync_AwaitsReaderThenLease(bool close)
	{
		var entered = NewGate();
		var release = NewGate();
		var trace = new List<string>();
		var driver = new DataDriverMocker
		{
			ReaderDispose = async () =>
			{
				trace.Add("reader-start");
				entered.TrySetResult();
				await release.Task;
				trace.Add("reader-end");
			},
			ConnectionDispose = () =>
			{
				trace.Add("connection");
				return Task.CompletedTask;
			},
		};

		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync(CommandBehavior.CloseConnection);

		var provider = Assert.Single(driver.Commands);
		Assert.Equal(CommandBehavior.Default, provider.ReaderBehavior);

		var completion = session.CommitAsync().AsTask();

		try
		{
			var first = close ? reader.CloseAsync() : reader.DisposeAsync().AsTask();

			await entered.Task.WaitAsync(_timeout);
			Assert.Same(first, reader.CloseAsync());
			Assert.Same(first, reader.DisposeAsync().AsTask());
			Assert.False(first.IsCompleted);
			Assert.False(completion.IsCompleted);
			Assert.Equal(new[] { "reader-start" }, trace);
			Assert.Throws<NotSupportedException>(reader.Close);
			Assert.Throws<NotSupportedException>(reader.Dispose);
		}
		finally
		{
			release.TrySetResult();
		}

		await reader.DisposeAsync().AsTask().WaitAsync(_timeout);
		await completion.WaitAsync(_timeout);
		reader.Close();
		reader.Dispose();
		Assert.Equal(new[] { "reader-start", "reader-end", "connection" }, trace);
		Assert.Equal(1, provider.Reader.DisposeCount);
		Assert.Equal(1, Assert.Single(driver.Connections).DisposeCount);
		Assert.True(reader.IsClosed);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SessionCommand_DisposeAsync_ForwardsOwnedCommand(bool fail)
	{
		var entered = NewGate();
		var release = NewGate();
		var failure = new InvalidOperationException();
		var driver = new DataDriverMocker
		{
			CommandDispose = async () =>
			{
				entered.TrySetResult();
				await release.Task;
			},
		};

		await using var session = new DataSession(new DataSourceMocker(driver));
		var command = session.Build(null, null);

		try
		{
			Assert.Throws<NotSupportedException>(command.Dispose);

			var first = command.DisposeAsync().AsTask();

			await entered.Task.WaitAsync(_timeout);
			Assert.Same(first, command.DisposeAsync().AsTask());
			Assert.False(first.IsCompleted);
			Assert.Throws<NotSupportedException>(command.Dispose);

			if(fail)
			{
				release.SetException(failure);
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => first.WaitAsync(_timeout)));
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => command.DisposeAsync().AsTask()));
				Assert.Throws<NotSupportedException>(command.Dispose);
			}
			else
			{
				release.SetResult();
				await first.WaitAsync(_timeout);
				command.Dispose();
			}

			Assert.Equal(1, Assert.Single(driver.Commands).DisposeCount);
		}
		finally
		{
			release.TrySetResult();
			await Record.ExceptionAsync(() => command.DisposeAsync().AsTask().WaitAsync(_timeout));
		}
	}

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	public async Task SessionCommand_PrepareAsyncProtectsBoundConnection(bool assigned, bool commit)
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		driver.Features.Set<Func<DbTransaction, DbException, bool>>(static (_, _) => false);
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var first = session.Build(null, null);
		await using var second = session.Build(null, null);
		Assert.Equal(1, await first.ExecuteNonQueryAsync());
		var transaction = Assert.IsType<DbTransactionMocker>(first.Transaction);
		var command = assigned ? second : first;

		second.Connection = first.Connection;
		second.Transaction = first.Transaction;

		var entered = NewGate();
		var resume = NewGate();
		Exception reentry = null;
		driver.Prepare = async _ =>
		{
			reentry = await Record.ExceptionAsync(() => root.CommitAsync().WaitAsync(_timeout));
			entered.TrySetResult();
			await resume.Task;
		};

		var prepare = command.PrepareAsync();
		Task completion;

		try
		{
			await entered.Task.WaitAsync(_timeout);
			Assert.IsType<InvalidOperationException>(reentry);
			Assert.False(root.Context.IsCompletionRequested);
			await Assert.ThrowsAsync<InvalidOperationException>(() => (assigned ? first : second).ExecuteNonQueryAsync());
			await Assert.ThrowsAsync<InvalidOperationException>(() => session.AcquireLeaseAsync().AsTask());

			completion = commit ? root.CommitAsync() : root.RollbackAsync();
			await Assert.ThrowsAsync<InvalidOperationException>(() => completion);
			Assert.Equal(0, transaction.CommitCount + transaction.RollbackCount);
		}
		finally { resume.TrySetResult(); }

		await prepare.WaitAsync(_timeout);
		await (commit ? root.CommitAsync() : root.RollbackAsync()).WaitAsync(_timeout);
		Assert.Equal(commit ? TransactionStatus.Committed : TransactionStatus.Aborted, root.Context.Status);
		Assert.Equal(1, transaction.CommitCount + transaction.RollbackCount);
		await Assert.ThrowsAsync<DataException>(() => first.PrepareAsync());
		await Assert.ThrowsAsync<DataException>(() => second.PrepareAsync());
		Assert.Equal(1, driver.Commands[assigned ? 1 : 0].PrepareCount);
		Assert.Equal(0, driver.Commands[assigned ? 0 : 1].PrepareCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SessionCommand_PrepareAsyncDistinguishesCancellationAndTransactionFailure(bool fail)
	{
		await using var root = new Transaction();
		var error = new PrepareException();
		var driver = new DataDriverMocker();
		driver.Features.Set<Func<DbTransaction, DbException, bool>>((_, exception) => ReferenceEquals(exception, error));
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var command = session.Build(null, null);
		Assert.Equal(1, await command.ExecuteNonQueryAsync());
		using var cancellation = new CancellationTokenSource();
		driver.Prepare = token =>
		{
			Assert.Equal(cancellation.Token, token);
			if(fail)
				throw error;

			cancellation.Cancel();
			return Task.FromCanceled(token);
		};

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => command.PrepareAsync(new CancellationToken(true)));
		Assert.Equal(0, Assert.Single(driver.Commands).PrepareCount);

		if(fail)
		{
			Assert.Same(error, await Assert.ThrowsAsync<PrepareException>(() => command.PrepareAsync(cancellation.Token)));
			Assert.Same(error, await Assert.ThrowsAsync<PrepareException>(() => command.ExecuteNonQueryAsync()));
			Assert.Same(error, await Assert.ThrowsAsync<PrepareException>(() => root.CommitAsync().WaitAsync(_timeout)));
			Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
		}
		else
		{
			var canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => command.PrepareAsync(cancellation.Token));
			Assert.Equal(cancellation.Token, canceled.CancellationToken);
			Assert.Equal(1, await command.ExecuteNonQueryAsync());
			await root.CommitAsync().WaitAsync(_timeout);
			Assert.Equal(TransactionStatus.Committed, root.Context.Status);
		}

		Assert.Equal(1, Assert.Single(driver.Commands).PrepareCount);
	}

	private sealed class PrepareException : DbException { }

	[Fact]
	public async Task SessionCommand_PrepareAsyncPreservesIndependentAndExternalConnections()
	{
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var first = session.Build(null, null);
		await using var second = session.Build(null, null);
		await using var reader = await first.ExecuteReaderAsync();
		await using var independent = await second.ExecuteReaderAsync();
		var connection = second.Connection;
		Assert.NotSame(first.Connection, connection);
		await reader.DisposeAsync();

		await using var external = new DbConnectionMocker(driver);
		first.Connection = external;
		first.Transaction = null;
		await first.PrepareAsync();
		await second.PrepareAsync();
		Assert.Same(external, first.Connection);
		Assert.Same(connection, second.Connection);
		Assert.Null(second.Transaction);
		Assert.Equal(0, external.OpenCount);
		Assert.All(driver.Commands, command => Assert.Equal(1, command.PrepareCount));
		await session.CommitAsync().AsTask().WaitAsync(_timeout);
	}

	[Fact]
	public async Task SessionReader_AsyncReadsForwardTokensAndRejectSynchronousOperations()
	{
		var entered = NewGate();
		var release = NewGate();
		using var cancellation = new CancellationTokenSource();

		var driver = new DataDriverMocker
		{
			Read = async token =>
			{
				Assert.Equal(cancellation.Token, token);
				entered.TrySetResult();
				await release.Task;
				return true;
			},
			NextResult = token =>
			{
				Assert.Equal(cancellation.Token, token);
				return Task.FromResult(false);
			},
		};

		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var command = session.Build(null, null);

		Assert.Throws<NotSupportedException>(() => command.ExecuteNonQuery());
		Assert.Throws<NotSupportedException>(() => command.ExecuteScalar());
		Assert.Throws<NotSupportedException>(() => command.ExecuteReader());
		Assert.Throws<NotSupportedException>(command.Prepare);
		Assert.Empty(driver.Connections);
		await command.PrepareAsync(cancellation.Token);
		Assert.Empty(driver.Connections);

		await using var reader = await command.ExecuteReaderAsync();

		try
		{
			Assert.Throws<NotSupportedException>(() => reader.Read());
			Assert.Throws<NotSupportedException>(() => reader.NextResult());
			Assert.Throws<NotSupportedException>(() => reader.GetEnumerator());
			Assert.Throws<NotSupportedException>(reader.Close);

			var pending = reader.ReadAsync(cancellation.Token);

			await entered.Task.WaitAsync(_timeout);
			Assert.False(pending.IsCompleted);
			release.SetResult();
			Assert.True(await pending.WaitAsync(_timeout));
			Assert.Equal(1, reader.GetInt32(0));
			Assert.False(await reader.NextResultAsync(cancellation.Token));

			var provider = Assert.Single(driver.Commands);

			Assert.Equal(1, provider.PrepareCount);
			Assert.Equal(1, provider.Reader.ReadCount);
			Assert.Equal(1, provider.Reader.NextResultCount);
		}
		finally
		{
			release.TrySetResult();
		}
	}

	[Fact]
	public async Task SessionReader_CloseFailureAndSessionCleanup_AreObservedSeparately()
	{
		var readFailure = new InvalidOperationException();
		var driver = new DataDriverMocker(terminationFailures: TerminationFailure.TransactionDispose | TerminationFailure.ConnectionDispose)
		{
			ReaderDispose = () => Task.FromException(readFailure),
		};

		var session = new DataSession(new DataSourceMocker(driver));
		await using var command = session.Build(null, null);
		var reader = await command.ExecuteReaderAsync();
		var pending = session.CommitAsync().AsTask();
		Assert.Same(readFailure, await Assert.ThrowsAsync<InvalidOperationException>(() => reader.CloseAsync().WaitAsync(_timeout)));
		Assert.Same(readFailure, await Assert.ThrowsAsync<InvalidOperationException>(() => reader.DisposeAsync().AsTask()));
		Assert.Throws<NotSupportedException>(reader.Close);
		await pending.WaitAsync(_timeout);
		await session.DisposeAsync();
		Assert.Null(session.Completion.Exception);
		Assert.Equal(1, Assert.Single(driver.Commands).Reader.DisposeCount);

		var connection = Assert.Single(driver.Connections);

		Assert.Equal(1, connection.Transaction.CommitCount);
		Assert.Equal(0, connection.Transaction.RollbackCount);
		Assert.Equal(1, connection.Transaction.DisposeCount);
		Assert.Equal(1, connection.DisposeCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SessionCommand_CleanupDoesNotMaskExecutionFailure(bool reader)
	{
		var entered = NewGate();
		var release = NewGate();
		var executeFailure = new InvalidOperationException();
		var driver = new DataDriverMocker(terminationFailures: TerminationFailure.ConnectionDispose)
		{
			Execute = async _ =>
			{
				entered.TrySetResult();
				await release.Task;
			},
		};

		var session = new DataSession(new DataSourceMocker(driver));
		await using var command = session.Build(null, null);
		var operation = reader ? (Task)command.ExecuteReaderAsync() : command.ExecuteNonQueryAsync();

		try
		{
			await entered.Task.WaitAsync(_timeout);

			var completion = session.RollbackAsync().AsTask();

			Assert.False(completion.IsCompleted);
			release.SetException(executeFailure);

			Assert.Same(executeFailure, await Assert.ThrowsAsync<InvalidOperationException>(() => operation.WaitAsync(_timeout)));
			await completion.WaitAsync(_timeout);
			Assert.Null(session.Completion.Exception);
			Assert.Equal(1, Assert.Single(driver.Connections).DisposeCount);
		}
		finally
		{
			release.TrySetException(executeFailure);
			await Record.ExceptionAsync(() => operation.WaitAsync(_timeout));
			await Record.ExceptionAsync(() => session.DisposeAsync().AsTask().WaitAsync(_timeout));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AmbientCommitAsync_NotificationOrCommitFailure_PreservesDatabaseOutcome(bool commitFailure)
	{
		var notificationFailure = new InvalidOperationException();
		var driver = new DataDriverMocker(terminationFailures: commitFailure ? TerminationFailure.Commit : TerminationFailure.None);
		var ambient = new Transaction();
		var session = new DataSession(new DataSourceMocker(driver), ambient.Context);
		await using var lease = await session.AcquireLeaseAsync();
		var transaction = Assert.IsType<DbTransactionMocker>(lease.Transaction);

		await lease.DisposeAsync();

		if(!commitFailure)
			ambient.OnCompleted(_ => ValueTask.FromException(notificationFailure));

		try
		{
			var expected = commitFailure ? driver.Errors[TerminationFailure.Commit] : notificationFailure;

			if(commitFailure)
				Assert.Same(expected, await Assert.ThrowsAsync<InvalidOperationException>(() => ambient.CommitAsync()));
			else
				await ambient.CommitAsync();

			await ambient.DisposeAsync();
			Assert.Same(commitFailure ? expected : null, session.Completion.Exception);
			Assert.Equal(commitFailure ? TransactionStatus.Undetermined : TransactionStatus.Committed, ambient.Context.Status);
			Assert.Equal(1, transaction.CommitCount);
			Assert.Equal(0, transaction.RollbackCount);
			Assert.Equal(1, transaction.DisposeCount);
			Assert.Equal(1, Assert.Single(driver.Connections).DisposeCount);
		}
		finally
		{
			await Record.ExceptionAsync(() => ambient.DisposeAsync().AsTask().WaitAsync(_timeout));
			await Record.ExceptionAsync(() => session.DisposeAsync().AsTask().WaitAsync(_timeout));
		}
	}

	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	public async Task AmbientCompletion_ActiveReaderRejectsDecisionUntilReleased(bool disposeFirst, bool commit)
	{
		var ambient = new Transaction();
		await using var session = new DataSession(new DataSourceMocker(), ambient.Context);
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		var transaction = Assert.IsType<DbTransactionMocker>(session.Transaction);

		try
		{
			var disposal = disposeFirst ? session.DisposeAsync().AsTask() : null;
			await Assert.ThrowsAsync<InvalidOperationException>(() => commit ? ambient.CommitAsync() : ambient.RollbackAsync());
			Assert.False(ambient.Context.IsCompletionRequested);
			Assert.Equal(0, transaction.CommitCount + transaction.RollbackCount);
			await reader.DisposeAsync().AsTask().WaitAsync(_timeout);

			if(disposal != null)
				await disposal.WaitAsync(_timeout);

			var completion = commit ? ambient.CommitAsync() : ambient.RollbackAsync();

			if(disposeFirst && commit)
			{
				var error = await Assert.ThrowsAsync<TransactionException>(() => completion.WaitAsync(_timeout));
				Assert.Equal(TransactionStatus.Aborted, error.Status);
			}
			else
				await completion.WaitAsync(_timeout);

			Assert.Equal(commit && !disposeFirst ? TransactionStatus.Committed : TransactionStatus.Aborted, ambient.Context.Status);

			Assert.Equal(commit && !disposeFirst ? 1 : 0, transaction.CommitCount);
			Assert.Equal(commit && !disposeFirst ? 0 : 1, transaction.RollbackCount);
			Assert.Equal(1, transaction.DisposeCount);
		}
		finally
		{
			await reader.DisposeAsync();
			var disposal = ambient.DisposeAsync().AsTask();
			await Record.ExceptionAsync(() => disposal.WaitAsync(_timeout));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task BufferFailureStopsTheNewCommandAndForcesRollback(bool suppressed)
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		var source = new DataSourceMocker(driver);
		source.Features.Set<ITransactionFeature>(new TransactionFeature(suppressed));
		await using var session = new DataSession(source, root.Context);
		await using var query = session.Build(null, null);
		await using var reader = await query.ExecuteReaderAsync();
		Assert.True(await reader.ReadAsync());
		var error = new ApplicationException();
		driver.Read = _ => throw error;
		await using var write = session.Build(null, null);
		Assert.Same(error, await Assert.ThrowsAsync<ApplicationException>(() => write.ExecuteNonQueryAsync()));
		Assert.Null(write.Connection);
		Assert.Same(error, await Assert.ThrowsAsync<ApplicationException>(() => reader.ReadAsync()));
		await reader.DisposeAsync();
		Assert.Same(error, await Assert.ThrowsAsync<ApplicationException>(() => root.CommitAsync()));
		Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
		var connection = Assert.Single(driver.Connections);

		if(suppressed)
			Assert.Null(connection.Transaction);
		else
			Assert.Equal(1, connection.Transaction.RollbackCount);
	}

	[Fact]
	public async Task ReaderCallbackCannotDisposeItsOwnRoot()
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		driver.Read = async _ =>
		{
			await Task.Yield();
			await Assert.ThrowsAsync<InvalidOperationException>(() => root.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)));
			Assert.Same(root, Transaction.Current);
			return true;
		};

		Assert.True(await reader.ReadAsync().WaitAsync(_timeout));
		Assert.False(root.Context.IsCompletionRequested);
		await reader.DisposeAsync();
		await root.CommitAsync();
		Assert.Equal(1, Assert.Single(driver.Connections).Transaction.CommitCount);
	}

	[Fact]
	public async Task AmbientCommandRejectsAnExternalConnectionBoundByDriver()
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var external = new DbConnectionMocker(driver);
		await using var command = session.Build(null, null);
		Assert.Single(driver.Commands).Connection = external;

		await Assert.ThrowsAsync<DataException>(() => command.PrepareAsync());
		await Assert.ThrowsAsync<DataException>(() => command.ExecuteNonQueryAsync());
		await Assert.ThrowsAsync<DataException>(() => command.ExecuteReaderAsync());
		Assert.Equal(0, external.OpenCount);
		await root.RollbackAsync();
	}

	[Fact]
	public async Task AmbientCommandCannotBorrowAnExternalConnection()
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var command = session.Build(null, null);
		await using var external = new DbConnectionMocker(driver);
		Assert.Throws<DataException>(() => command.Connection = external);
		Assert.Null(command.Connection);
		Assert.Equal(0, external.OpenCount);
		await root.RollbackAsync();
	}

	[Fact]
	public async Task SecondSessionIsRejectedEvenBeforeTheFirstConnectionOpens()
	{
		await using var root = new Transaction();
		var source = new DataSourceMocker();
		await using var first = new DataSession(source, root.Context);
		Assert.Throws<DataException>(() => new DataSession(source, root.Context));
		await using var child = new Transaction();
		Assert.Throws<DataException>(() => new DataSession(new DataSourceMocker(), child.Context));
		await child.CommitAsync();
		await root.CommitAsync();
		Assert.Equal(TransactionStatus.Committed, first.Completion.Status);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ForcedRollbackReclaimsIdleReaderAndInvalidatesNestedScope(bool disposing)
	{
		var root = new Transaction();
		await using var session = new DataSession(new DataSourceMocker(), root.Context);
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		var transaction = Assert.IsType<DbTransactionMocker>(session.Transaction);
		await using var child = new Transaction();
		var disposal = disposing ? session.DisposeAsync().AsTask() : Task.CompletedTask;
		await root.DisposeAsync().AsTask().WaitAsync(_timeout);
		await disposal.WaitAsync(_timeout);
		Assert.Null(Transaction.Current);
		Assert.Equal(TransactionStatus.Aborted, child.Context.Status);
		Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
		Assert.Equal(1, transaction.RollbackCount);
		Assert.True(reader.IsClosed);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.ReadAsync());
	}

	[Fact]
	public async Task Admission_IndependentReadStartsOnlyAfterSessionCleanup()
	{
		var driver = new DataDriverMocker(terminationFailures: TerminationFailure.TransactionDispose);
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var command = session.Build(null, null);
		await using var lease = await session.AcquireLeaseAsync();
		var entered = NewGate();
		var release = NewGate();
		var logger = new RecordingLogger
		{
			OnLog = () =>
			{
				entered.TrySetResult();
				return new ValueTask(release.Task);
			},
		};

		Logging.Loggers.Add(logger);

		try
		{
			var commit = session.CommitAsync().AsTask();
			var returning = lease.DisposeAsync().AsTask();
			await entered.Task.WaitAsync(_timeout);

			Assert.False(session.IsCompleted);
			await Assert.ThrowsAsync<DataException>(() => command.ExecuteNonQueryAsync().WaitAsync(_timeout));
			await Assert.ThrowsAsync<DataException>(() => command.ExecuteReaderAsync().WaitAsync(_timeout));
			Assert.False(commit.IsCompleted);
			Assert.False(returning.IsCompleted);

			release.SetResult();
			await Task.WhenAll(commit, returning).WaitAsync(_timeout);
			await using var reader = await command.ExecuteReaderAsync().WaitAsync(_timeout);
			Assert.NotSame(lease.Connection, command.Connection);
			Assert.Null(command.Transaction);
			Assert.Single(logger.Entries);
		}
		finally
		{
			release.TrySetResult();
			Logging.Loggers.Remove(logger);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Admission_FollowsLeaseDrainAndProviderCompletion(bool ambient)
	{
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var driver = new DataDriverMocker
		{
			Commit = _ =>
			{
				entered.SetResult();
				return release.Task;
			},
		};

		await using var root = ambient ? new Transaction() : null;
		await using var session = new DataSession(new DataSourceMocker(driver), root?.Context);
		await using var query = session.Build(null, null);
		await using var write = session.Build(null, new ExecutionStatement(new DataCommand(null, "Write", DataCommandMutability.Insert)));
		await using var lease = await session.AcquireLeaseAsync();

		Task commit = ambient ? root.CommitAsync() : session.CommitAsync().AsTask();

		try
		{
			Assert.Equal(!ambient, session.IsCompletionRequested);
			Assert.False(entered.Task.IsCompleted);

			if(ambient)
				await Assert.ThrowsAsync<InvalidOperationException>(() => commit);
			else
				await CheckClosingAsync();

			var returning = lease.DisposeAsync().AsTask();

			if(ambient)
				commit = root.CommitAsync();

			await entered.Task.WaitAsync(_timeout);
			Assert.Equal(ambient, returning.IsCompleted);
			await CheckClosingAsync();

			release.SetResult();
			await Task.WhenAll(commit, returning).WaitAsync(_timeout);
		}
		finally { release.TrySetResult(); }

		Assert.Equal(TransactionStatus.Committed, session.Completion.Status);

		await RejectAsync(session.AcquireLeaseAsync().AsTask());
		await RejectAsync(write.ExecuteReaderAsync());

		if(ambient)
			await RejectAsync(query.ExecuteReaderAsync());
		else
		{
			await using var reader = await query.ExecuteReaderAsync();
			Assert.NotSame(lease.Connection, query.Connection);
			Assert.Null(query.Transaction);
		}

		async Task CheckClosingAsync()
		{
			Assert.False(commit.IsCompleted);
			Assert.False(session.IsCompleted);

			await RejectAsync(session.AcquireLeaseAsync().AsTask());
			await RejectAsync(query.ExecuteReaderAsync());
			await RejectAsync(write.ExecuteReaderAsync());

			Assert.Single(driver.Connections);
		}

		// 意外放行时也要归还资源，避免失败用例在退出会话时一直等待。
		Task RejectAsync<T>(Task<T> operation) where T : IAsyncDisposable =>
			Assert.ThrowsAsync<DataException>(async () =>
			{
				await using var unexpected = await operation.WaitAsync(_timeout);
				release.TrySetResult();
			});
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task WritingReader_NeverBorrowsAnIndependentConnection(bool named, bool sharing)
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		var source = new DataSourceMocker(driver);

		if(sharing)
			source.Features.Set<IConnectionSharingFeature>(new SharedConnectionFeature());

		await using var session = new DataSession(source, root.Context);
		await using var query = session.Build(null, null);
		await using var reader = await query.ExecuteReaderAsync();
		IStatementBase statement = named ?
			new ExecutionStatement(new DataCommand(null, "Write", DataCommandMutability.Insert)) :
			new InsertStatement(new DataEntity(null, "Write"), null) { Returning = new() };
		await using var write = session.Build(null, statement);

		await using(var rows = await write.ExecuteReaderAsync())
		{
			Assert.NotNull(write.Transaction);
			Assert.Same(query.Connection, write.Connection);
			Assert.Same(query.Transaction, write.Transaction);
		}

		await Assert.ThrowsAsync<InvalidOperationException>(() => root.RollbackAsync());
		await reader.DisposeAsync();
		await root.RollbackAsync();
		Assert.Equal(1, Assert.Single(driver.Connections).Transaction.RollbackCount);
	}

	[Fact]
	public async Task IndependentReaderFailure_PreservesExecutionAndReleaseExceptions()
	{
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var query = session.Build(null, null);
		await using var reader = await query.ExecuteReaderAsync();
		var execution = new InvalidOperationException();
		var cleanup = new ApplicationException();
		driver.Execute = _ => throw execution;
		driver.ConnectionDispose = () => throw cleanup;
		await using var second = session.Build(null, null);

		try
		{
			var error = await Assert.ThrowsAsync<AggregateException>(() => second.ExecuteReaderAsync());
			Assert.Collection(error.InnerExceptions, item => Assert.Same(execution, item), item => Assert.Same(cleanup, item));
			Assert.Equal(1, driver.Connections[1].DisposeCount);
		}
		finally { driver.ConnectionDispose = null; }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Completion_DoesNotReadSourceNameDuringCleanup(bool fail)
	{
		var driver = new DataDriverMocker(terminationFailures: fail ?
			TerminationFailure.Commit | TerminationFailure.TransactionDispose : TerminationFailure.None);
		var source = new DataSourceMocker(driver);
		await using var root = new Transaction();
		await using var session = new DataSession(source, root.Context);
		await using var lease = await session.AcquireLeaseAsync();
		await lease.DisposeAsync();
		source.GetName = () => throw new ObjectDisposedException(nameof(IDataSource));

		if(fail)
		{
			Assert.Same(driver.Errors[TerminationFailure.Commit], await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync()));
			Assert.Same(driver.Errors[TerminationFailure.Commit], session.Completion.Exception);
		}
		else
			await root.CommitAsync();

		await session.DisposeAsync();
		Assert.Equal(fail ? TransactionStatus.Undetermined : TransactionStatus.Committed, root.Context.Status);
		var connection = Assert.Single(driver.Connections);
		Assert.Equal(1, connection.Transaction.DisposeCount);
		Assert.Equal(1, connection.DisposeCount);
	}

	[Fact]
	public async Task IndependentCommitFailure_ReplaysOriginalStack()
	{
		var driver = new DataDriverMocker(terminationFailures: TerminationFailure.Commit);
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var lease = await session.AcquireLeaseAsync();
		await lease.DisposeAsync();
		string stack = null;

		for(int i = 0; i < 4; i++)
		{
			var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => session.CommitAsync().AsTask());
			Assert.Same(driver.Errors[TerminationFailure.Commit], failure);
			stack ??= failure.StackTrace;
			Assert.Equal(stack, failure.StackTrace);
		}

		Assert.Equal(1, Assert.Single(driver.Connections).Transaction.CommitCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task LastLease_ResumesOriginalTransactionAndRejectsProviderReentry(bool commit)
	{
		await using var root = new Transaction();
		var feature = Assert.IsAssignableFrom<Zongsoft.Common.IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
		var marker = new AsyncLocal<string> { Value = "decision" };
		Transaction observed = null;
		string flow = null;
		Exception reentry = null, condition = null;
		var driver = new DataDriverMocker { Commit = ObserveAsync, Rollback = ObserveAsync };
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var lease = await session.AcquireLeaseAsync();
		await Assert.ThrowsAsync<InvalidOperationException>(() => commit ? root.CommitAsync() : root.RollbackAsync());
		Assert.False(root.Context.IsCompletionRequested);
		await lease.DisposeAsync();
		await (commit ? root.CommitAsync() : root.RollbackAsync()).WaitAsync(_timeout);
		Assert.Null(Transaction.Current);
		await using var other = new Transaction();

		Assert.Same(root, observed);
		Assert.Equal("decision", flow);
		Assert.Same(other, Transaction.Current);
		Assert.IsType<InvalidOperationException>(reentry);
		Assert.IsType<InvalidOperationException>(condition);
		Assert.Equal(commit ? TransactionStatus.Committed : TransactionStatus.Aborted, root.Context.Status);
		Assert.Null(session.Completion.Exception);
		await other.CommitAsync();

		async Task ObserveAsync(CancellationToken token)
		{
			await Task.Yield();
			observed = Transaction.Current;
			flow = marker.Value;
			reentry = await Record.ExceptionAsync(() => root.CommitAsync().WaitAsync(_timeout));
			condition = await Record.ExceptionAsync(() => feature.PredicateAsync(null).AsTask().WaitAsync(_timeout));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task LastLease_ProviderCannotReenterPendingRelease(bool reading)
	{
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var command = reading ? session.Build(null, null) : null;
		await using IAsyncDisposable resource = reading ? await command.ExecuteReaderAsync() : await session.AcquireLeaseAsync();
		Exception reentry = null;
		driver.Commit = async _ => reentry = await Record.ExceptionAsync(() => resource.DisposeAsync().AsTask().WaitAsync(_timeout));

		var pending = session.CommitAsync().AsTask();
		var release = resource.DisposeAsync().AsTask();
		Assert.Same(release, resource.DisposeAsync().AsTask());
		await Task.WhenAll(pending, release).WaitAsync(_timeout);

		Assert.IsType<InvalidOperationException>(reentry);
		Assert.Equal(TransactionStatus.Committed, session.Completion.Status);
		Assert.Null(session.Completion.Exception);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CommandFactory_ReleasesUnboundCommandWhenParameterCreationFails(bool failCleanup)
	{
		var cleanup = new ApplicationException();
		var driver = new ParameterDriver(() =>
		{
			if(failCleanup)
				throw cleanup;
		});
		var entity = new DataEntity(null, "Factory");
		var statement = new InsertStatement(entity, null);
		statement.Fields.Add(statement.Table.CreateField(entity.Properties.Simplex("Id", DataType.Int32, false)));
		statement.Values.Add(statement.Parameters.Add("id", DataType.Int32));

		var failure = Record.Exception(() => driver.CreateCommand(null, statement));
		if(failCleanup)
			Assert.Collection(Assert.IsType<AggregateException>(failure).InnerExceptions,
				error => Assert.IsType<InvalidOperationException>(error), error => Assert.Same(cleanup, error));
		else
			Assert.IsType<InvalidOperationException>(failure);

		Assert.Equal(1, driver.Command.DisposeCount);
	}

	private sealed class ParameterDriver(Action release) : DataDriverBase
	{
		public override string Name => "Parameters";
		public override IStatementBuilder Builder => null;
		public DbCommandMocker Command { get; private set; }
		public override DbCommand CreateCommand(string text, CommandType commandType = CommandType.Text) => this.Command = new DbCommandMocker(new DataDriverMocker(), release);
		public override DbConnection CreateConnection(string connectionString = null) => throw new NotSupportedException();
		public override DbConnectionStringBuilder CreateConnectionBuilder(string connectionString = null) => throw new NotSupportedException();
		protected override IDataImporter CreateImporter() => null;
		protected override ExpressionVisitorBase CreateVisitor() => new ParameterVisitor();

		private sealed class ParameterVisitor : ExpressionVisitorBase
		{
			public override IExpressionDialect Dialect => null;
			protected override void VisitStatement(ExpressionVisitorContext context, IStatementBase statement) => context.Output.Append("mock");
		}
	}

	[Fact]
	public async Task Registration_RejectsEveryAncestorOfCompletedCurrentScope()
	{
		await using var root = new Transaction();
		var source = new DataSourceMocker();

		await using(var middle = new Transaction())
		{
			await using(var inner = new Transaction())
			{
				await inner.CommitAsync();

				foreach(var context in new[] { inner.Context })
				{
					await Assert.ThrowsAsync<DataException>(async () =>
					{
						await using var session = new DataSession(source, context);
					});
				}
			}

			await middle.CommitAsync();
		}

		await root.CommitAsync();
		Assert.Equal(TransactionStatus.Committed, root.Context.Status);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task IndependentReader_CommandReuseRespectsConnectionOwnership(bool failed, bool external)
	{
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var first = session.Build(null, null);
		await using var reader = await first.ExecuteReaderAsync();
		await using var second = session.Build(null, null);

		if(failed)
		{
			driver.Execute = _ => throw new InvalidOperationException();
			await Assert.ThrowsAsync<InvalidOperationException>(() => second.ExecuteReaderAsync());
			driver.Execute = null;
		}
		else
			await (await second.ExecuteReaderAsync()).DisposeAsync();

		var independent = Assert.IsType<DbConnectionMocker>(second.Connection);
		Assert.NotSame(first.Connection, independent);
		await reader.DisposeAsync();

		await using var borrowed = external ? new DbConnectionMocker(driver) : null;

		if(external)
			second.Connection = borrowed;

		Assert.Equal(1, await second.ExecuteScalarAsync());
		Assert.Equal(1, await second.ExecuteNonQueryAsync());
		Assert.Same(external ? borrowed : first.Connection, second.Connection);
		Assert.Same(external ? null : first.Transaction, second.Transaction);
		await session.RollbackAsync().AsTask().WaitAsync(_timeout);
		Assert.Equal(1, independent.OpenCount);
		Assert.Equal(1, independent.DisposeCount);
		Assert.Equal(ConnectionState.Closed, independent.State);

		if(external)
		{
			Assert.Equal(0, borrowed.DisposeCount);
			Assert.Equal(ConnectionState.Open, borrowed.State);
		}
	}

	[Fact]
	public async Task EarlyDisposal_UsesRestoredParentAndRejectsSecondSession()
	{
		await using var root = new Transaction();
		await using var child = new Transaction();
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await (await session.AcquireLeaseAsync()).DisposeAsync();
		await child.CommitAsync();
		Transaction observed = null;
		Exception late = null;
		driver.Rollback = async _ =>
		{
			await Task.Yield();
			observed = Transaction.Current;
			late = await Record.ExceptionAsync(async () =>
			{
				await using var next = new DataSession(new DataSourceMocker(), root.Context);
			});
		};

		await session.DisposeAsync();
		Assert.Same(root, observed);
		Assert.Same(root, Transaction.Current);
		Assert.IsType<DataException>(late);
		await child.DisposeAsync();
		await root.RollbackAsync();
		Assert.Null(session.Completion.Exception);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task EarlyDisposal_LeavesSuppressedOrUnrelatedContextIsolated(bool unrelated)
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await (await session.AcquireLeaseAsync()).DisposeAsync();
		Transaction observed = root;
		Exception reentry = null;
		driver.Rollback = async _ =>
		{
			await Task.Yield();
			observed = Transaction.Current;
			reentry = await Record.ExceptionAsync(() => root.CommitAsync().WaitAsync(_timeout));
		};

		await TransactionContext.SuppressAsync(async () =>
		{
			await using var other = unrelated ? new Transaction() : null;
			await session.DisposeAsync();
			Assert.Same(other, Transaction.Current);
		});

		Assert.Null(observed);
		Assert.IsType<InvalidOperationException>(reentry);
		Assert.False(root.Context.IsCompletionRequested);
		Assert.Same(root, Transaction.Current);
		await root.RollbackAsync();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReaderActivity_RejectsReentryOnlyUntilProviderReturns(bool read)
	{
		await using var root = new Transaction();
		Exception rollback = null, disposal = null;
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		driver.Read = driver.NextResult = ObserveAsync;
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		Assert.False(await (read ? reader.ReadAsync() : reader.NextResultAsync()));
		Assert.IsType<InvalidOperationException>(rollback);
		Assert.IsType<InvalidOperationException>(disposal);
		Assert.False(root.Context.IsCompletionRequested);
		Assert.False(session.IsCompletionRequested);

		var completion = root.CommitAsync();
		await Assert.ThrowsAsync<InvalidOperationException>(() => completion);
		await reader.DisposeAsync();
		await root.CommitAsync().WaitAsync(_timeout);
		Assert.Equal(TransactionStatus.Committed, root.Context.Status);

		async Task<bool> ObserveAsync(CancellationToken cancellation)
		{
			await Task.Yield();
			rollback = await Record.ExceptionAsync(() => root.RollbackAsync().WaitAsync(_timeout));
			disposal = await Record.ExceptionAsync(() => session.DisposeAsync().AsTask().WaitAsync(_timeout));
			return false;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReaderFailure_RejectsReentryDuringTransactionCheck(bool dispose)
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		var error = new DriverException();
		DbException observed = null;
		DbDataReader reader = null;
		Task rollback = null, close = null;
		driver.Features.Set<Func<DbTransaction, DbException, bool>>((_, exception) =>
		{
			//判定回调中只发起请求，等租约归还后再验证，避免测试本身循环等待。
			observed = exception;
			rollback = root.RollbackAsync();
			close = reader?.DisposeAsync().AsTask();
			return false;
		});

		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var command = session.Build(null, null);

		if(dispose)
		{
			reader = await command.ExecuteReaderAsync();
			driver.ReaderDispose = () => throw error;
			var closing = reader.DisposeAsync().AsTask();
			Assert.Same(error, await Assert.ThrowsAsync<DriverException>(() => closing.WaitAsync(_timeout)));
			Assert.NotSame(closing, close);
			await Assert.ThrowsAsync<InvalidOperationException>(() => close);
		}
		else
		{
			driver.Execute = _ => throw error;
			Assert.Same(error, await Assert.ThrowsAsync<DriverException>(() => command.ExecuteReaderAsync().WaitAsync(_timeout)));
		}

		Assert.Same(error, observed);
		await Assert.ThrowsAsync<InvalidOperationException>(() => rollback);
		Assert.False(root.Context.IsCompletionRequested);
		Assert.False(session.IsCompletionRequested);
		await root.RollbackAsync().WaitAsync(_timeout);
		Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
	}

	private sealed class DriverException : DbException;

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReaderDisposal_RejectsReentryBeforeLeaseRelease(bool pending)
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var command = session.Build(null, null);
		await using var reader = await command.ExecuteReaderAsync();
		Exception self = null, disposal = null, rollback = null;
		driver.ReaderDispose = async () =>
		{
			await Task.Yield();
			self = await Record.ExceptionAsync(() => reader.CloseAsync().WaitAsync(_timeout));
			disposal = await Record.ExceptionAsync(() => session.DisposeAsync().AsTask().WaitAsync(_timeout));
			rollback = await Record.ExceptionAsync(() => root.RollbackAsync().WaitAsync(_timeout));
		};

		if(pending)
			await Assert.ThrowsAsync<InvalidOperationException>(() => root.RollbackAsync());

		await reader.DisposeAsync().AsTask().WaitAsync(_timeout);
		Assert.IsType<InvalidOperationException>(self);
		Assert.IsType<InvalidOperationException>(disposal);
		Assert.IsType<InvalidOperationException>(rollback);
		Assert.False(root.Context.IsCompletionRequested);
		Assert.False(session.IsCompletionRequested);
		await root.RollbackAsync().WaitAsync(_timeout);
		Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CommandExecution_RejectsReentryUntilActivityReturns(bool reading)
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var command = session.Build(null, null);
		Exception disposal = null, commit = null;
		driver.Execute = async _ =>
		{
			disposal = await Record.ExceptionAsync(() => session.DisposeAsync().AsTask().WaitAsync(_timeout));
			commit = await Record.ExceptionAsync(() => root.CommitAsync().WaitAsync(_timeout));
		};

		if(reading)
		{
			await using var reader = await command.ExecuteReaderAsync();
		}
		else
			await command.ExecuteNonQueryAsync();

		Assert.IsType<InvalidOperationException>(disposal);
		Assert.IsType<InvalidOperationException>(commit);
		Assert.False(session.IsCompletionRequested);
		await root.CommitAsync();
		Assert.Equal(TransactionStatus.Committed, root.Context.Status);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task EarlyDisposal_RejectsRootReentryBeforeOrDuringEnlistment(bool concurrent)
	{
		await using var root = new Transaction();
		var entered = NewGate();
		var release = NewGate();
		Exception reentry = null;
		var driver = new DataDriverMocker
		{
			Rollback = async _ =>
			{
				entered.TrySetResult();
				await release.Task;
				reentry = await Record.ExceptionAsync(() => root.RollbackAsync().WaitAsync(_timeout));
			},
		};
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var lease = await session.AcquireLeaseAsync();
		await lease.DisposeAsync();
		var disposal = session.DisposeAsync().AsTask();
		await entered.Task.WaitAsync(_timeout);
		var pending = concurrent ? root.RollbackAsync() : null;
		release.TrySetResult();
		await disposal.WaitAsync(_timeout);

		Assert.IsType<InvalidOperationException>(reentry);
		Assert.Equal(concurrent, root.Context.IsCompletionRequested);
		await (pending ?? root.RollbackAsync()).WaitAsync(_timeout);
		Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
		Assert.Null(session.Completion.Exception);
	}

	[Fact]
	public async Task IndependentSession_NestedReportsPreserveCallChainAndIsolateAmbient()
	{
		await using var root = new Transaction();
		await using var first = new DataSession(new DataSourceMocker(new DataDriverMocker(terminationFailures: TerminationFailure.ConnectionDispose)));
		await using var second = new DataSession(new DataSourceMocker(new DataDriverMocker(terminationFailures: TerminationFailure.ConnectionDispose)));
		await (await first.AcquireLeaseAsync()).DisposeAsync();
		await (await second.AcquireLeaseAsync()).DisposeAsync();

		Exception reentry = null;
		Transaction current = root;
		int count = 0;
		var logger = new RecordingLogger
		{
			OnLog = async () =>
			{
				await Task.Yield();

				if(Interlocked.Increment(ref count) == 1)
				{
					current = Transaction.Current;
					await using var diagnostic = new Transaction();
					await second.CommitAsync();
				}
				else
					reentry = await Record.ExceptionAsync(() => first.DisposeAsync().AsTask().WaitAsync(_timeout));
			},
		};
		Logging.Loggers.Add(logger);

		try
		{
			await first.CommitAsync().AsTask().WaitAsync(_timeout);
			Assert.Null(current);
			Assert.Equal(2, count);
			Assert.IsType<InvalidOperationException>(reentry);
			Assert.Same(root, Transaction.Current);
			Assert.False(root.Context.IsRollbackOnly);
			await root.CommitAsync();
			Assert.Equal(TransactionStatus.Committed, root.Context.Status);
		}
		finally { Logging.Loggers.Remove(logger); }
	}

	private sealed class FallbackListener : System.Diagnostics.TraceListener
	{
		public readonly TaskCompletionSource<Transaction> Observed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public override void Write(string message) { }
		public override void WriteLine(string message) { }
		public override void TraceEvent(System.Diagnostics.TraceEventCache cache, string source, System.Diagnostics.TraceEventType type, int id, string format, params object[] args) =>
			this.Observed.TrySetResult(Transaction.Current);
	}

	[Fact]
	public async Task IndependentSession_FallbackCannotJoinBusinessTransaction()
	{
		await using var root = new Transaction();
		var driver = new DataDriverMocker(terminationFailures: TerminationFailure.ConnectionDispose);
		await using var session = new DataSession(new DataSourceMocker(driver));
		await (await session.AcquireLeaseAsync()).DisposeAsync();
		using var listener = new FallbackListener();
		var logger = new RecordingLogger { OnLog = () => throw new ApplicationException() };
		System.Diagnostics.Trace.Listeners.Add(listener);
		Logging.Loggers.Add(logger);

		try
		{
			await session.CommitAsync();
			Assert.Null(await listener.Observed.Task.WaitAsync(_timeout));
			Assert.Single(logger.Entries);
			Assert.Same(root, Transaction.Current);
			await root.CommitAsync();
			Assert.Equal(TransactionStatus.Committed, root.Context.Status);
		}
		finally
		{
			Logging.Loggers.Remove(logger);
			System.Diagnostics.Trace.Listeners.Remove(listener);
		}
	}

	[Fact]
	public async Task PreparingLease_WarnsOnceOutsideAmbientAndContinuesWaiting()
	{
		await using var root = new Transaction();
		var release = NewGate();
		using var listener = new FallbackListener();
		var driver = new DataDriverMocker { Begin = _ => release.Task };
		await using var session = new DataSession(new DataSourceMocker(driver));
		var acquisition = session.AcquireLeaseAsync().AsTask();
		Transaction observed = root;
		int count = 0;
		var logger = new CallbackLogger(async (entry, _) =>
		{
			if(entry.Source != "Zongsoft.Data.Transactions" || entry.Level != LogLevel.Warn)
				return;

			Interlocked.Increment(ref count);
			observed = Transaction.Current;
			await new Transaction().DisposeAsync();
			throw new ApplicationException();
		});
		System.Diagnostics.Trace.Listeners.Add(listener);
		Logging.Loggers.Add(logger);

		try
		{
			var first = session.CommitAsync().AsTask();
			var second = session.CommitAsync().AsTask();

			try
			{
				Assert.Null(await listener.Observed.Task.WaitAsync(TimeSpan.FromSeconds(45)));
				Assert.False(acquisition.IsCompleted);
				Assert.False(first.IsCompleted);
				Assert.False(second.IsCompleted);
				Assert.Null(observed);
				Assert.False(root.Context.IsRollbackOnly);
			}
			finally
			{
				release.TrySetResult();
				await using var lease = await acquisition.WaitAsync(_timeout);
			}

			await Task.WhenAll(first, second).WaitAsync(_timeout);
			Assert.Equal(1, count);
			Assert.Equal(TransactionStatus.Committed, session.Completion.Status);
			await root.CommitAsync();
		}
		finally
		{
			Logging.Loggers.Remove(logger);
			System.Diagnostics.Trace.Listeners.Remove(listener);
		}
	}

	[Fact]
	public async Task SessionCompletion_CapturedFlowCanObservePublishedResult()
	{
		var driver = new DataDriverMocker();
		await using var session = new DataSession(new DataSourceMocker(driver));
		await (await session.AcquireLeaseAsync()).DisposeAsync();
		var release = NewGate();
		Task observer = null;
		driver.Commit = _ =>
		{
			observer = Task.Run(async () =>
			{
				await release.Task;
				await session.CommitAsync();
				await session.DisposeAsync();
			});

			return Task.CompletedTask;
		};

		try
		{
			await session.CommitAsync();
		}
		finally { release.TrySetResult(); }

		await observer.WaitAsync(_timeout);
		Assert.Equal(TransactionStatus.Committed, session.Completion.Status);
		Assert.Null(session.Completion.Exception);
	}

	[Fact]
	public async Task IndependentSession_LoggerCannotWaitForItsOwnCompletion()
	{
		var driver = new DataDriverMocker(terminationFailures: TerminationFailure.ConnectionDispose);
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var lease = await session.AcquireLeaseAsync();
		await lease.DisposeAsync();
		Exception error = null;
		var logger = new RecordingLogger
		{
			OnLog = async () => error = await Record.ExceptionAsync(() => session.DisposeAsync().AsTask()),
		};
		Logging.Loggers.Add(logger);

		try
		{
			await session.CommitAsync().AsTask().WaitAsync(_timeout);
			Assert.IsType<InvalidOperationException>(error);
			Assert.Single(logger.Entries);
			Assert.Equal(TransactionStatus.Committed, session.Completion.Status);
		}
		finally { Logging.Loggers.Remove(logger); }
	}

	[Fact]
	public async Task CommitValidation_WaitsForLeasesAndRunsOnceAfterDecision()
	{
		var driver = new DataDriverMocker();
		var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var validator = new TransactionValidator(ready.Task);
		driver.Features.Set<Zongsoft.Common.IValidator<DbTransaction>>(validator);
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var lease = await session.AcquireLeaseAsync();
		var transaction = Assert.IsType<DbTransactionMocker>(lease.Transaction);
		using var cancellation = new CancellationTokenSource();
		var first = session.CommitAsync(cancellation.Token).AsTask();
		var second = session.CommitAsync().AsTask();
		cancellation.Cancel();
		Task returning;

		try
		{
			Assert.False(validator.Entered.Task.IsCompleted);
			returning = lease.DisposeAsync().AsTask();
			Assert.Same(transaction, await validator.Entered.Task.WaitAsync(_timeout));
			Assert.False(returning.IsCompleted);
			Assert.False(first.IsCompleted);
			Assert.False(second.IsCompleted);
			Assert.Equal(0, transaction.CommitCount);
		}
		finally { ready.TrySetResult(true); }

		await Task.WhenAll(first, second, returning).WaitAsync(_timeout);
		Assert.Equal(1, validator.Count);
		Assert.Equal(1, transaction.CommitCount);
		Assert.Equal(0, transaction.RollbackCount);
		Assert.Equal(TransactionStatus.Committed, session.Completion.Status);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CommitValidation_PreservesValidationAndRollbackFailures(bool ambient)
	{
		var failure = new ApplicationException();
		var driver = new DataDriverMocker(terminationFailures: TerminationFailure.Rollback);
		var validator = new TransactionValidator(Task.FromException<bool>(failure));
		driver.Features.Set<Zongsoft.Common.IValidator<DbTransaction>>(validator);
		await using var root = ambient ? new Transaction() : null;
		await using var session = new DataSession(new DataSourceMocker(driver), root?.Context);
		await using var lease = await session.AcquireLeaseAsync();
		var transaction = Assert.IsType<DbTransactionMocker>(lease.Transaction);
		await lease.DisposeAsync();

		var error = await Assert.ThrowsAsync<AggregateException>(CommitAsync);
		Assert.Same(error, await Assert.ThrowsAsync<AggregateException>(CommitAsync));
		Assert.Collection(error.InnerExceptions,
			first => Assert.Same(failure, first),
			second => Assert.Same(driver.Errors[TerminationFailure.Rollback], second));
		Assert.Same(error, session.Completion.Exception);
		Assert.Equal(TransactionStatus.Undetermined, session.Completion.Status);

		if(ambient)
			Assert.Equal(TransactionStatus.Undetermined, root.Context.Status);

		Assert.Equal(1, validator.Count);
		Assert.Equal(0, transaction.CommitCount);
		Assert.Equal(1, transaction.RollbackCount);
		Assert.Equal(1, transaction.DisposeCount);

		Task CommitAsync() => ambient ? root.CommitAsync() : session.CommitAsync().AsTask();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CommitValidation_OnlyChecksRealCommits(bool commit)
	{
		var driver = new DataDriverMocker();
		var validator = new TransactionValidator(Task.FromResult(false));
		driver.Features.Set<Zongsoft.Common.IValidator<DbTransaction>>(validator);
		await using var session = new DataSession(new DataSourceMocker(driver));
		await using var lease = await session.AcquireLeaseAsync();
		var transaction = Assert.IsType<DbTransactionMocker>(lease.Transaction);
		await lease.DisposeAsync();

		if(commit)
			await Assert.ThrowsAsync<DataException>(() => session.CommitAsync().AsTask());
		else
			await session.RollbackAsync();

		Assert.Equal(commit ? 1 : 0, validator.Count);
		Assert.Equal(0, transaction.CommitCount);
		Assert.Equal(1, transaction.RollbackCount);
		Assert.Equal(TransactionStatus.Aborted, session.Completion.Status);
	}

	private sealed class TransactionValidator(Task<bool> validation) : Zongsoft.Common.IValidator<DbTransaction>
	{
		public TaskCompletionSource<DbTransaction> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public int Count { get; private set; }
		public bool Validate(DbTransaction transaction, object argument, Action<string> failure = null) => throw new NotSupportedException();
		public Task<bool> ValidateAsync(DbTransaction transaction, object argument, Action<string> failure = null, CancellationToken cancellation = default)
		{
			Assert.False(cancellation.CanBeCanceled);
			this.Count++;
			this.Entered.TrySetResult(transaction);
			return validation;
		}
	}

	[Fact]
	public async Task AcceptedDecisionRejectsNewCommandsAndConnections()
	{
		await using var root = new Transaction();
		var release = NewGate();
		var driver = new DataDriverMocker { Commit = _ => release.Task };
		await using var session = new DataSession(new DataSourceMocker(driver), root.Context);
		await using var command = session.Build(null, null);
		await command.ExecuteNonQueryAsync();
		var pending = root.CommitAsync();

		try
		{
			Assert.False(pending.IsCompleted);
			Assert.True(session.IsCompletionRequested);
			await Assert.ThrowsAsync<DataException>(() => command.ExecuteNonQueryAsync());
			await Assert.ThrowsAsync<DataException>(() => session.AcquireLeaseAsync().AsTask());
			Assert.Throws<DataException>(() => new DataSession(new DataSourceMocker(), root.Context));
		}
		finally { release.TrySetResult(); }

		await pending.WaitAsync(_timeout);
		Assert.Equal(TransactionStatus.Committed, session.Completion.Status);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task CommitFailure_ReportsOnlyDistinctMappingErrors(bool ambient, bool rethrow)
	{
		var error = new DriverException();
		var mapping = rethrow ? null : new ApplicationException();
		var driver = new MappingDriver(mapping) { Commit = _ => throw error };
		var logger = new RecordingLogger();
		Logging.Loggers.Add(logger);

		try
		{
			await using var root = ambient ? new Transaction() : null;
			await using var session = new DataSession(new DataSourceMocker(driver), root?.Context);
			await using var lease = await session.AcquireLeaseAsync();
			await lease.DisposeAsync();

			Assert.Same(error, await Assert.ThrowsAsync<DriverException>(CommitAsync));
			Assert.Same(error, await Assert.ThrowsAsync<DriverException>(CommitAsync));
			await session.DisposeAsync();

			if(ambient)
				await root.DisposeAsync();

			Assert.Equal(TransactionStatus.Undetermined, session.Completion.Status);
			Assert.Same(error, session.Completion.Exception);

			if(ambient)
				Assert.Equal(session.Completion.Status, root.Context.Status);

			if(rethrow)
				Assert.Empty(logger.Entries);
			else
			{
				Assert.Same(mapping, Assert.Single(logger.Entries).Exception);
			}

			Task CommitAsync() => ambient ? root.CommitAsync() : session.CommitAsync().AsTask();
		}
		finally { Logging.Loggers.Remove(logger); }
	}

	private sealed class MappingDriver(Exception mapping) : DataDriverMocker
	{
		public override ValueTask<Exception> OnErrorAsync(IDataAccessContext context, Exception exception, CancellationToken cancellation = default) =>
			ValueTask.FromException<Exception>(mapping ?? exception);
	}

	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	public async Task SessionFailures_HaveOneReportingOwner(bool ambient, bool implicitRollback)
	{
		var driver = new DataDriverMocker(terminationFailures: implicitRollback ? TerminationFailure.Rollback : TerminationFailure.ConnectionDispose);
		var logger = new RecordingLogger();
		Logging.Loggers.Add(logger);

		try
		{
			await using var root = ambient ? new Transaction() : null;
			await using var session = new DataSession(new DataSourceMocker(driver), root?.Context);
			await using var lease = await session.AcquireLeaseAsync();
			await lease.DisposeAsync();

			if(implicitRollback)
			{
				await session.DisposeAsync();
				if(ambient)
				{
					Assert.Empty(logger.Entries);
					await root.DisposeAsync();
				}
			}
			else if(ambient)
				await root.CommitAsync();
			else
				await session.CommitAsync();

			await session.DisposeAsync();
			if(ambient)
				await root.DisposeAsync();

			var report = Assert.Single(logger.Entries);
			Assert.Equal("Zongsoft.Data.Transactions", report.Source);
			Assert.Same(driver.Errors[implicitRollback ? TerminationFailure.Rollback : TerminationFailure.ConnectionDispose], report.Exception);
			Assert.Equal(implicitRollback ? TransactionStatus.Undetermined : TransactionStatus.Committed, session.Completion.Status);

			if(ambient)
				Assert.Equal(session.Completion.Status, root.Context.Status);
		}
		finally { Logging.Loggers.Remove(logger); }
	}

	[Fact]
	public async Task AmbientCommitAsync_ReportsCleanupAndNotificationFailuresWithoutChangingOutcome()
	{
		var driver = new DataDriverMocker(terminationFailures: TerminationFailure.TransactionDispose | TerminationFailure.ConnectionDispose);
		var logger = new RecordingLogger();
		Logging.Loggers.Add(logger);

		try
		{
			await using var ambient = new Transaction();
			await using var session = new DataSession(new DataSourceMocker(driver), ambient.Context);
			await using var lease = await session.AcquireLeaseAsync();
			await lease.DisposeAsync();
			var notification = new ApplicationException();
			ambient.OnCommitted(() => throw notification);
			await ambient.CommitAsync().WaitAsync(_timeout);
			Assert.Null(session.Completion.Exception);
			Assert.Equal(TransactionStatus.Committed, ambient.Context.Status);
			Assert.Equal(1, Assert.Single(driver.Connections).Transaction.CommitCount);
			Assert.Collection(logger.Entries,
				item => Assert.Same(driver.Errors[TerminationFailure.TransactionDispose], item.Exception),
				item => Assert.Same(driver.Errors[TerminationFailure.ConnectionDispose], item.Exception),
				item => Assert.Same(notification, item.Exception));
		}
		finally { Logging.Loggers.Remove(logger); }
	}

	[Fact]
	public async Task ConnectAsync_OpenAndDisposeFailure_PreservesBothFailures()
	{
		var openFailure = new InvalidOperationException();
		var disposeFailure = new ArgumentException();
		var entered = NewGate();
		var release = NewGate();
		var driver = new DataDriverMocker(_ => Task.FromException(openFailure))
		{
			ConnectionDispose = async () =>
			{
				entered.TrySetResult();
				await release.Task;
				throw disposeFailure;
			},
		};

		var connector = CreateConnector(new DataSourceMocker(driver), new ManualTimeProvider());
		var operation = connector.ConnectAsync();

		try
		{
			await entered.Task.WaitAsync(_timeout);
			Assert.False(operation.IsCompleted);
		}
		finally
		{
			release.TrySetResult();
		}

		var error = await Assert.ThrowsAsync<AggregateException>(() => operation.WaitAsync(_timeout));
		Assert.Collection(error.InnerExceptions, item => Assert.Same(openFailure, item), item => Assert.Same(disposeFailure, item));
		Assert.Equal(1, Assert.Single(driver.Connections).DisposeCount);
		Assert.Equal(DataConnector.CircuitBreakerState.Opened, connector.Breaker.State);
	}

	[Fact]
	public async Task ConnectAsync_PreCancelled_DoesNotCreateConnection()
	{
		var driver = new DataDriverMocker();
		var connector = CreateConnector(new DataSourceMocker(driver), new ManualTimeProvider());
		using var cancellation = new CancellationTokenSource();

		cancellation.Cancel();

		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connector.ConnectAsync(cancellation.Token));

		Assert.Equal(cancellation.Token, exception.CancellationToken);
		Assert.Empty(driver.Connections);
		Assert.Equal(DataConnector.CircuitBreakerState.Closed, connector.Breaker.State);
	}

	[Fact]
	public async Task OpenAsync_CancelledWhileWaiting_DoesNotOpenOrDisposeBorrowedConnection()
	{
		var entered = NewGate();
		var release = NewGate();
		var driver = new DataDriverMocker(async _ =>
		{
			entered.TrySetResult();
			await release.Task;
		});

		var connector = CreateConnector(new DataSourceMocker(driver), new ManualTimeProvider());
		await using var first = (DbConnectionMocker)driver.CreateConnection();
		await using var second = (DbConnectionMocker)driver.CreateConnection();
		using var cancellation = new CancellationTokenSource();
		var opening = connector.OpenAsync(first);

		try
		{
			await entered.Task.WaitAsync(_timeout);

			var waiting = connector.OpenAsync(second, cancellation.Token);

			Assert.False(waiting.IsCompleted);
			cancellation.Cancel();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_timeout));
			Assert.Equal(0, second.OpenCount);
			Assert.Equal(0, second.DisposeCount);
			Assert.Equal(DataConnector.CircuitBreakerState.Closed, connector.Breaker.State);
		}
		finally
		{
			release.TrySetResult();
		}

		await opening.WaitAsync(_timeout);
		Assert.Equal(1, first.OpenCount);
		Assert.Equal(ConnectionState.Open, first.State);
	}
}
