using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

using Microsoft.Extensions.DependencyInjection;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Tests;

[Collection(nameof(DataConnectorCollection))]
public sealed partial class DataEngineTest
{
	private static TimeSpan Timeout => TimeSpan.FromSeconds(5);

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task BatchAsync_ConsumesWholeSourceInOneSessionAndCommitsOnce(bool upsert)
	{
		await using var scope = new Scope();
		using var cancellation = new CancellationTokenSource();
		var source = new Input<Row>(Enumerable.Range(1, 513).Select(value => new Row { Value = value }).ToArray(), 512);
		var commit = new Gate();
		var executed = new Gate();
		var calls = new List<string>();
		IDataAccessContext captured = null;
		scope.Driver.Commit = async token =>
		{
			calls.Add("commit");
			await commit.WaitAsync(token);
		};
		scope.Provider.Executing += (_, args, token) =>
		{
			Assert.Equal(cancellation.Token, token);
			Assert.Same(source, ((IDataMutateContextBase)args.Context).Data);
			captured = args.Context;
			calls.Add("executing");
			return ValueTask.CompletedTask;
		};
		scope.Provider.Executed += async (_, args, token) =>
		{
			Assert.Same(captured, args.Context);
			Assert.Same(source, ((IDataMutateContextBase)args.Context).Data);
			calls.Add("executed");
			await executed.WaitAsync(token);
		};
		scope.Driver.Batch = (context, batch, token) =>
		{
			Assert.Same(captured, context);
			Assert.Equal(cancellation.Token, token);
			Assert.Equal(typeof(Row), context is DataInsertContext insertion ? insertion.ModelType : ((DataUpsertContext)context).ModelType);
			calls.Add($"batch:{batch.Count}");
		};
		var operation = upsert ?
			scope.Access.UpsertManyAsync(scope.Name, source, (ISchema)null, null, cancellation.Token).AsTask() :
			scope.Access.InsertManyAsync(scope.Name, source, (ISchema)null, null, cancellation.Token).AsTask();

		try
		{
			await source.Paused.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			Assert.Equal(["executing", "batch:256", "batch:256"], calls);
			Assert.Equal(cancellation.Token, source.Token);
			var connection = Assert.Single(scope.Driver.Connections);
			Assert.Equal(1, connection.BeginCount);
			Assert.Equal(0, connection.Transaction.CommitCount);
			Assert.Equal(0, connection.DisposeCount);
			source.Release.TrySetResult();
			await commit.Entered.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			Assert.Equal(["executing", "batch:256", "batch:256", "batch:1", "commit"], calls);
			commit.Release.TrySetResult();
			await executed.Entered.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			executed.Release.TrySetResult();
			Assert.Equal(513, await operation.WaitAsync(Timeout));
			Assert.Equal(Enumerable.Range(1, 513), scope.Driver.Rows.Select(row => ((Row)row).Value));
			Assert.Equal(1, source.Enumerations);
			Assert.Equal(1, source.Disposals);
			Assert.Equal(1, connection.Transaction.CommitCount);
			Assert.Equal(0, connection.Transaction.RollbackCount);
			Assert.Equal(1, connection.Transaction.DisposeCount);
			Assert.Equal(1, connection.DisposeCount);
			Assert.Equal(3, scope.Driver.Commands.Length);
			Assert.All(scope.Driver.Commands, command => Assert.Equal(1, command.DisposeCount));
			Assert.Equal(["executing", "batch:256", "batch:256", "batch:1", "commit", "executed"], calls);
		}
		finally
		{
			source.Release.TrySetResult();
			commit.Release.TrySetResult();
			executed.Release.TrySetResult();
		}
	}

	[Fact]
	public async Task BatchAsync_CancelledInputDisposesSourceAndRollsBackWithoutCompletionEvent()
	{
		await using var scope = new Scope();
		using var cancellation = new CancellationTokenSource();
		var source = new Input<Row>(Enumerable.Range(1, 300).Select(value => new Row { Value = value }).ToArray(), 256);
		var completed = 0;
		var errors = 0;
		scope.Provider.Executed += (_, _, _) => { completed++; return ValueTask.CompletedTask; };
		scope.Provider.Error += (_, args, token) =>
		{
			Assert.Equal(CancellationToken.None, token);
			Assert.IsAssignableFrom<OperationCanceledException>(args.Exception);
			errors++;
			return ValueTask.CompletedTask;
		};
		var operation = scope.Access.InsertManyAsync(scope.Name, source, (ISchema)null, null, cancellation.Token).AsTask();

		try
		{
			await source.Paused.Task.WaitAsync(Timeout);
			cancellation.Cancel();
			var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(Timeout));
			Assert.Equal(cancellation.Token, error.CancellationToken);
			Assert.Equal(256, scope.Driver.Rows.Count);
			Assert.Equal(1, source.Disposals);
			Assert.Equal(0, completed);
			Assert.Equal(1, errors);
			var connection = Assert.Single(scope.Driver.Connections);
			Assert.Equal(0, connection.Transaction.CommitCount);
			Assert.Equal(1, connection.Transaction.RollbackCount);
			Assert.Equal(1, connection.DisposeCount);
			Assert.Equal(CancellationToken.None, scope.Driver.ErrorToken);
		}
		finally { source.Release.TrySetResult(); }
	}

	[Theory]
	[InlineData(false, 0)]
	[InlineData(false, 1)]
	[InlineData(false, 257)]
	[InlineData(false, 513)]
	[InlineData(true, 513)]
	public async Task BatchAsync_EnumeratesSynchronousSourceOnce(bool upsert, int count)
	{
		await using var scope = new Scope();
		var enumerations = 0;
		var disposals = 0;
		var batches = new List<int>();
		var source = Read();
		scope.Driver.Batch = (_, batch, _) => batches.Add(batch.Count);
		var result = upsert ?
			await scope.Access.UpsertManyAsync(scope.Name, source, (ISchema)null, null) :
			await scope.Access.InsertManyAsync(scope.Name, source, (ISchema)null, null);

		Assert.Equal(count, result);
		Assert.Equal(1, enumerations);
		Assert.Equal(1, disposals);
		Assert.Equal(Enumerable.Range(1, count), scope.Driver.Rows.Select(row => ((Row)row).Value));
		Assert.Equal(Enumerable.Range(0, count).Chunk(256).Select(batch => batch.Length), batches);

		if(count > 0)
			Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.CommitCount);

		IEnumerable<Row> Read()
		{
			enumerations++;

			try
			{
				for(int index = 1; index <= count; index++)
					yield return new Row { Value = index };
			}
			finally { disposals++; }
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task BatchAsync_SynchronousSourceFailureRestoresInputAndRollsBack(bool cancelled)
	{
		await using var scope = new Scope();
		using var cancellation = new CancellationTokenSource();
		var disposed = false;
		var failure = new InvalidOperationException();
		var source = Read();
		IDataMutateContextBase captured = null;
		scope.Provider.Error += (_, args, _) =>
		{
			captured = Assert.IsAssignableFrom<IDataMutateContextBase>(args.Context);
			Assert.Same(source, captured.Data);
			return ValueTask.CompletedTask;
		};

		if(cancelled)
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scope.Access.InsertManyAsync(scope.Name, source, (ISchema)null, null, cancellation.Token).AsTask());
		else
			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => scope.Access.InsertManyAsync(scope.Name, source, (ISchema)null, null).AsTask()));

		Assert.NotNull(captured);
		Assert.Same(source, captured.Data);
		Assert.True(disposed);
		Assert.Equal(256, scope.Driver.Rows.Count);
		var connection = Assert.Single(scope.Driver.Connections);
		Assert.Equal(0, connection.Transaction.CommitCount);
		Assert.Equal(1, connection.Transaction.RollbackCount);

		IEnumerable<Row> Read()
		{
			try
			{
				for(int index = 0; index < 256; index++)
					yield return new Row { Value = index };

				if(cancelled)
				{
					cancellation.Cancel();
					yield return new Row { Value = 256 };
				}
				else
					throw failure;
			}
			finally { disposed = true; }
		}
	}

	[Fact]
	public async Task ImportAsync_StructSourcePreservesElementTypeAndAwaitsConsumption()
	{
		await using var scope = new Scope();
		using var cancellation = new CancellationTokenSource();
		var source = new Input<Row>([new() { Value = 17 }, new() { Value = 23 }], 1);
		var imported = 0;
		scope.Access.Imported += (_, args, token) =>
		{
			Assert.Same(source, args.Context.Data);
			Assert.Equal(typeof(Row), args.Context.ModelType);
			Assert.Equal(cancellation.Token, token);
			imported++;
			return ValueTask.CompletedTask;
		};
		var operation = scope.Access.ImportAsync(scope.Name, source, [nameof(Row.Value)], null, cancellation.Token).AsTask();

		try
		{
			await source.Paused.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			Assert.Equal([17], scope.Driver.Rows.Cast<int>());
			Assert.Equal(0, imported);
			source.Release.TrySetResult();
			Assert.Equal(2, await operation.WaitAsync(Timeout));
			Assert.Equal([17, 23], scope.Driver.Rows.Cast<int>());
			Assert.Equal(cancellation.Token, source.Token);
			Assert.Equal(1, source.Disposals);
			Assert.Equal(1, imported);
			Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.CommitCount);
		}
		finally { source.Release.TrySetResult(); }
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ImportAsync_ChecksEffectiveLeaseOwnership(bool ambient, bool suppressed)
	{
		await using var scope = new Scope();
		await using var root = ambient ? new Transaction() : null;
		var options = new DataImportOptions { TransactionSuppressed = suppressed };
		Func<bool, CancellationToken, ValueTask<DataSession.ConnectionLease>> acquire = null;
		using var context = new DataImportContext(scope.Access, scope.Name, Rows(), [nameof(Row.Value)], options);
		acquire = context.GetFeature<Func<bool, CancellationToken, ValueTask<DataSession.ConnectionLease>>>();
		await scope.Provider.ImportAsync(context, CancellationToken.None);

		Assert.Equal(1, context.Count);
		Assert.Null(context.GetFeature<DataImportOptions>());

		async IAsyncEnumerable<Row> Rows()
		{
			await Task.Yield();

			if(ambient)
			{
				var error = await Assert.ThrowsAsync<ArgumentException>(() => acquire(!suppressed, CancellationToken.None).AsTask());
				Assert.Equal("transactionSuppressed", error.ParamName);
			}
			else
			{
				await using var lease = await acquire(!suppressed, CancellationToken.None);
				Assert.NotNull(lease.Transaction);
			}

			yield return new Row { Value = 5 };
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ImportAsync_NestedImportsUseTheirOwnLeasePolicy(bool suppressed)
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		using var outer = new DataImportContext(scope.Access, scope.Name, Rows(), [nameof(Row.Value)], new DataImportOptions { TransactionSuppressed = suppressed });
		await scope.Provider.ImportAsync(outer, CancellationToken.None);
		Assert.Equal(1, outer.Count);
		Assert.Equal(new object[] { 7, 5 }, scope.Driver.Rows);
		await root.RollbackAsync();

		async IAsyncEnumerable<Row> Rows()
		{
			DataSession session = null;
			using var inner = new DataImportContext(scope.Access, scope.Name, Nested(), [nameof(Row.Value)], new DataImportOptions { TransactionSuppressed = !suppressed });
			session = inner.Session;
			await scope.Provider.ImportAsync(inner, CancellationToken.None);
			Assert.Equal(1, inner.Count);
			yield return new Row { Value = 5 };

			async IAsyncEnumerable<Row> Nested()
			{
				// 输入回调的独立借用不应继承外层导入的限制。
				await using var lease = await session.AcquireLeaseAsync(!suppressed);
				Assert.Equal(suppressed, lease.Transaction != null);
				yield return new Row { Value = 7 };
			}
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ImportAsync_RejectsReentryOnlyForSharedInput(bool suppressed, bool direct)
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		Exception reentry = null;
		DataSession session = null;
		var options = new DataImportOptions { TransactionSuppressed = suppressed };
		using var context = new DataImportContext(scope.Access, scope.Name, Rows(), [nameof(Row.Value)], options);
		session = context.Session;

		if(direct)
			await context.Source.Driver.Importer.ImportAsync(context, CancellationToken.None);
		else
			await scope.Provider.ImportAsync(context, CancellationToken.None);

		Assert.Equal(1, Assert.IsType<Importer>(context.Source.Driver.Importer).Calls);
		Assert.Null(context.GetFeature<DataImportOptions>());
		Assert.Equal(1, context.Count);

		if(suppressed)
		{
			Assert.Null(reentry);
			Assert.Equal(Transactions.TransactionStatus.Aborted, root.Context.Status);
		}
		else
		{
			Assert.IsType<InvalidOperationException>(reentry);
			Assert.False(root.Context.IsCompletionRequested);
			await root.CommitAsync();
		}

		async IAsyncEnumerable<Row> Rows()
		{
			await using var lease = await session.AcquireLeaseAsync(suppressed);
			await Task.Yield();

			if(!suppressed)
			{
				var condition = Assert.IsAssignableFrom<Zongsoft.Common.IPredication>(Assert.Single(Transaction.Features.GetFeatures()));
				await Assert.ThrowsAsync<InvalidOperationException>(() => condition.PredicateAsync(null, new CancellationToken(true)).AsTask());
				await Assert.ThrowsAsync<InvalidOperationException>(() => session.DisposeAsync().AsTask().WaitAsync(Timeout));
			}

			reentry = await Record.ExceptionAsync(() => root.RollbackAsync().WaitAsync(Timeout));
			yield return new Row { Value = 5 };
		}
	}

	[Theory]
	[InlineData(false, 0)]
	[InlineData(false, 1)]
	[InlineData(false, 2)]
	[InlineData(true, 0)]
	[InlineData(true, 1)]
	[InlineData(true, 2)]
	public async Task StreamingReader_LeavesProtectionBeforeYield(bool named, int guards)
	{
		await using var scope = new Scope();
		// 独立连接无需保护，共享会话及环境事务每行最多写入一次执行上下文。
		await using var root = guards == 2 ? new Transaction() : null;
		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var select = named ? null : new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, null, null);
			using var execute = named ? new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), null) : null;
			await using var session = named ? execute.Session : select.Session;

			if(named)
				await new DataExecuteExecutor().ExecuteAsync(execute, new ExecutionStatement(metadata), CancellationToken.None);
			else
				await new DataSelectExecutor().ExecuteAsync(select, new SelectStatement(scope.Entity), CancellationToken.None);

			if(guards == 0)
				await session.CommitAsync();

			var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(named ? execute.Result : select.Result);
			await using var iterator = result.GetAsyncEnumerator();
			var locals = Enumerable.Range(0, 64).Select(index =>
				(index & 1) == 0 ? new AsyncLocal<int>() : new AsyncLocal<int>(static _ => { })).ToArray();
			int row = 0;
			scope.Driver.Read = async _ =>
			{
				if((row & 1) == 0)
					await Task.Yield();

				Assert.Same(root, Transaction.Current);
				Assert.All(locals, item => Assert.Equal(row, item.Value));
				locals[0].Value = -1;

				if(root != null)
					await Assert.ThrowsAsync<InvalidOperationException>(() => root.RollbackAsync().WaitAsync(Timeout));
				else if(guards == 1)
					await Assert.ThrowsAsync<InvalidOperationException>(() => session.DisposeAsync().AsTask().WaitAsync(Timeout));

				return true;
			};

			for(row = 1; row <= 32; row++)
			{
				foreach(var local in locals)
					local.Value = row;

				Assert.True(await iterator.MoveNextAsync());
				Assert.All(locals, item => Assert.Equal(row, item.Value));
				Assert.Same(root, Transaction.Current);
			}

			scope.Driver.Read = static _ => Task.FromResult(true);
			await AssertStreamingAllocationsAsync(iterator, guards != 0);
			if(root != null)
				Assert.False(root.Context.IsCompletionRequested);

			if(root != null)
			{
				await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync());
				Assert.False(root.Context.IsCompletionRequested);
				await iterator.DisposeAsync();
				await root.CommitAsync().WaitAsync(Timeout);
			}
			else
			{
				var commit = session.CommitAsync().AsTask();
				Assert.Equal(guards == 0, commit.IsCompleted);
				await iterator.DisposeAsync();
				await commit.WaitAsync(Timeout);
			}

			Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	private static async Task AssertStreamingAllocationsAsync(IAsyncEnumerator<int> iterator, bool shared)
	{
		// 在同一个复杂上下文中测量两次写入的成本，给保护节点和调试版状态机保留余量。
		const int ROWS = 256;
		var local = new AsyncLocal<object>();
		var value = new object();

		for(int i = 0; i < 32; i++)
			Assert.True(await iterator.MoveNextAsync());

		var start = GC.GetAllocatedBytesForCurrentThread();

		for(int i = 0; i < ROWS; i++)
		{
			local.Value = value;
			local.Value = null;
		}

		var writes = GC.GetAllocatedBytesForCurrentThread() - start;
		var thread = Environment.CurrentManagedThreadId;
		var count = 0;
		start = GC.GetAllocatedBytesForCurrentThread();

		for(int i = 0; i < ROWS; i++)
		{
			if(await iterator.MoveNextAsync())
				count++;
		}

		var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
		Assert.Equal(thread, Environment.CurrentManagedThreadId);
		Assert.Equal(ROWS, count);
		Assert.InRange(allocated, 0, shared ? writes * 3 / 4 : writes / 4);
	}

	[Fact]
	public async Task Paginated_ForeignDatabaseErrorDoesNotInvalidateReaderTransaction()
	{
		await using var scope = new Scope();
		var sets = 0;
		scope.Driver.NextResult = _ => Task.FromResult(++sets == 1);
		scope.Driver.Features.Set<Func<System.Data.Common.DbTransaction, System.Data.Common.DbException, bool>>(static (_, _) => true);
		await using var root = new Transaction();
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, new Paging(1, 20), null);
		await using var session = context.Session;
		await new DataSelectExecutor().ExecuteAsync(context, new SelectStatement(scope.Entity), CancellationToken.None);
		var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
		var foreign = new ProviderException();
		Assert.IsAssignableFrom<IPageable>(result).Paginated += (_, _, _) => throw foreign;

		await using(var iterator = result.GetAsyncEnumerator())
			Assert.Same(foreign, await Assert.ThrowsAsync<ProviderException>(() => iterator.MoveNextAsync().AsTask()));

		await root.CommitAsync();
		Assert.Equal(Transactions.TransactionStatus.Committed, session.Completion.Status);
		Assert.Equal(Transactions.TransactionStatus.Committed, root.Context.Status);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Paginated_SeparateCountReleasesReaderBeforePage(bool ambient)
	{
		await using var scope = new Scope();
		await using var root = ambient ? new Transaction() : null;
		var paging = Paging.Page(1, 20);
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, paging, null);
		await using var session = context.Session;
		await new DataSelectExecutor().ExecuteAsync(context, new SelectStatement(scope.Entity) { Paging = paging.ToLimited() }, CancellationToken.None);

		if(!ambient)
			await session.CommitAsync();

		var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
		int events = 0;
		Assert.IsAssignableFrom<IPageable>(result).Paginated += (_, args, _) =>
		{
			events++;
			Assert.Equal(1, args.Paging.Total);
			Assert.Equal(2, scope.Driver.Commands.Length);
			Assert.Equal(1, scope.Driver.Commands[0].Reader.DisposeCount);
			Assert.Equal(1, scope.Driver.Commands[0].DisposeCount);
			Assert.Equal(0, scope.Driver.Commands[1].Reader.DisposeCount);
			return ValueTask.CompletedTask;
		};

		await using(var iterator = result.GetAsyncEnumerator())
			Assert.True(await iterator.MoveNextAsync());

		Assert.Equal(1, events);
		Assert.Equal(1, scope.Driver.Commands[1].Reader.DisposeCount);

		if(ambient)
			await root.CommitAsync();
	}

	[Fact]
	public async Task Paginated_SeparateCountPreservesFailuresAndSkipsPage()
	{
		await using var scope = new Scope();
		var paging = Paging.Page(1, 20);
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, paging, null);
		await using var session = context.Session;
		await new DataSelectExecutor().ExecuteAsync(context, new SelectStatement(scope.Entity) { Paging = paging.ToLimited() }, CancellationToken.None);
		await session.CommitAsync();

		var read = new InvalidOperationException();
		var reader = new InvalidOperationException();
		var command = new InvalidOperationException();
		scope.Driver.Read = _ => throw read;
		scope.Driver.ReaderDispose = () => throw reader;
		scope.Driver.CommandDispose = () => throw command;
		var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
		await using var iterator = result.GetAsyncEnumerator();
		var error = await Assert.ThrowsAsync<AggregateException>(() => iterator.MoveNextAsync().AsTask());
		Assert.Equal([read, reader, command], error.InnerExceptions);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
	}

	[Fact]
	public async Task Paginated_RejectsMissingPageResult()
	{
		await using var scope = new Scope();
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, Paging.Page(1, 20), null);
		await using var session = context.Session;
		await new DataSelectExecutor().ExecuteAsync(context, new SelectStatement(scope.Entity), CancellationToken.None);
		var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
		await using var iterator = result.GetAsyncEnumerator();
		await Assert.ThrowsAsync<DataException>(() => iterator.MoveNextAsync().AsTask());
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
	}

	[Fact]
	public async Task Paginated_CanUseSameSessionBeforeTheFirstRow()
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, new Paging(1, 20), null);
		await using var session = context.Session;
		var rows = 0;
		var sets = 0;
		scope.Driver.Read = _ => Task.FromResult(++rows <= 3);
		scope.Driver.NextResult = _ => Task.FromResult(++sets == 1);
		await new DataSelectExecutor().ExecuteAsync(context, new SelectStatement(scope.Entity), CancellationToken.None);
		var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
		Assert.IsAssignableFrom<IPageable>(result).Paginated += async (_, _, token) =>
		{
			await using var command = session.Build(null, null);
			Assert.Equal(1, await command.ExecuteNonQueryAsync(token));
			Assert.Same(session.Transaction, command.Transaction);
			await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync());
		};

		var values = await result.ToArrayAsync();
		Assert.Equal([1, 1], values);
		Assert.Single(scope.Driver.Connections);
		Assert.Equal(2, scope.Driver.Commands.Length);
		Assert.Equal(1, scope.Driver.Commands[0].Reader.DisposeCount);
		await root.CommitAsync();
	}

	[Fact]
	public async Task Paginated_RejectsRollbackWhileHoldingSharedReader()
	{
		await using var scope = new Scope();
		var sets = 0;
		scope.Driver.NextResult = _ => Task.FromResult(++sets == 1);
		await using var root = new Transaction();
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, new Paging(1, 20), null);
		await using var session = context.Session;
		await new DataSelectExecutor().ExecuteAsync(context, new SelectStatement(scope.Entity), CancellationToken.None);
		var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
		Exception rollback = null, disposal = null;
		Assert.IsAssignableFrom<IPageable>(result).Paginated += async (_, _, _) =>
		{
			await Task.Yield();
			rollback = await Record.ExceptionAsync(() => root.RollbackAsync().WaitAsync(Timeout));
			disposal = await Record.ExceptionAsync(() => session.DisposeAsync().AsTask().WaitAsync(Timeout));
		};

		await using(var iterator = result.GetAsyncEnumerator())
			Assert.False(await iterator.MoveNextAsync());

		Assert.IsType<InvalidOperationException>(rollback);
		Assert.IsType<InvalidOperationException>(disposal);
		Assert.False(root.Context.IsCompletionRequested);
		Assert.False(session.IsCompletionRequested);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		await root.CommitAsync();
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public async Task SelectAsync_DelaysCommandsAndAwaitsReaderThenCommandCleanup(int exit)
	{
		await using var scope = new Scope();
		using var cancellation = new CancellationTokenSource();
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, exit == 3 ? new Paging(1, 20) : null, null);
		await using var session = context.Session;
		var executor = new DataSelectExecutor();
		await executor.ExecuteAsync(context, new SelectStatement(scope.Entity), cancellation.Token);
		var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
		Assert.Empty(scope.Driver.Commands);
		var readCleanup = new Gate();
		var commandCleanup = new Gate();
		var failure = new InvalidOperationException();
		var paginated = new Gate();
		scope.Driver.ReaderDispose = () => readCleanup.WaitAsync(CancellationToken.None).AsTask();
		scope.Driver.CommandDispose = () => commandCleanup.WaitAsync(CancellationToken.None).AsTask();

		if(exit == 2)
			scope.Driver.Read = _ => throw failure;

		if(exit == 3)
		{
			var sets = 0;
			scope.Driver.NextResult = _ => Task.FromResult(++sets == 1);
			Assert.IsAssignableFrom<IPageable>(result).Paginated += async (_, args, token) =>
			{
				Assert.Equal(1, args.Paging.Total);
				Assert.Equal(cancellation.Token, token);
				await paginated.WaitAsync(token);
				throw failure;
			};
		}

		var values = new List<int>();
		var operation = ConsumeAsync();

		try
		{
			if(exit == 3)
			{
				await paginated.Entered.Task.WaitAsync(Timeout);
				Assert.False(operation.IsCompleted);
				Assert.Equal(0, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
				paginated.Release.TrySetResult();
			}

			await readCleanup.Entered.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			var command = Assert.Single(scope.Driver.Commands);
			Assert.Equal(0, command.DisposeCount);
			readCleanup.Release.TrySetResult();
			await commandCleanup.Entered.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			commandCleanup.Release.TrySetResult();

			if(exit >= 2)
				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => operation.WaitAsync(Timeout)));
			else
			{
				await operation.WaitAsync(Timeout);
				Assert.Equal([1], values);
				values.Clear();
				await ConsumeAsync().WaitAsync(Timeout);
				Assert.Equal([1], values);
				Assert.Equal(2, scope.Driver.Commands.Length);
			}

			Assert.All(scope.Driver.Commands, item =>
			{
				Assert.Equal(1, item.DisposeCount);
				Assert.Equal(1, item.Reader.DisposeCount);
			});
		}
		finally
		{
			paginated.Release.TrySetResult();
			readCleanup.Release.TrySetResult();
			commandCleanup.Release.TrySetResult();
		}

		async Task ConsumeAsync()
		{
			await foreach(var item in result.WithCancellation(cancellation.Token))
			{
				values.Add(item);
				if(exit == 1)
					break;
			}
		}
	}

	[Fact]
	public async Task SelectAsync_CancelledAfterFirstRowRejectsBufferedRowsAndReleasesResources()
	{
		await using var scope = new Scope();
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, null, null);
		await using var session = context.Session;
		await new DataSelectExecutor().ExecuteAsync(context, new SelectStatement(scope.Entity), CancellationToken.None);
		await AssertBufferedResultCancellationAsync(scope, Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result));
	}

	[Fact]
	public async Task ExecuteAsync_CancelledAfterFirstRowRejectsBufferedRowsAndReleasesResources()
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var context = new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), null);
			await using var session = context.Session;
			await new DataExecuteExecutor().ExecuteAsync(context, new ExecutionStatement(metadata), CancellationToken.None);
			await AssertBufferedResultCancellationAsync(scope, Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result));
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Returning_RejectsOverlappingReadsAndDrainsBeforeCleanup(bool abandon)
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		await using var session = context.Session;
		var statement = new InsertStatement(scope.Entity, null) { Returning = new ReturningClause() };
		var gate = new Gate();
		var failure = new ApplicationException();
		var executor = new ReturningExecutor(async reader =>
		{
			var pending = reader.ReadAsync();
			await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => reader.NextResultAsync()));
			gate.Entered.TrySetResult();

			if(abandon)
				throw failure;

			return await pending;
		});

		scope.Driver.Read = async _ =>
		{
			await gate.Release.Task;
			return true;
		};

		var operation = executor.ExecuteAsync(context, statement, CancellationToken.None).AsTask();

		try
		{
			await Task.WhenAny(operation, gate.Entered.Task).WaitAsync(Timeout);
			Assert.True(gate.Entered.Task.IsCompleted);
			Assert.False(operation.IsCompleted);
			Assert.Equal(0, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		}
		finally { gate.Release.TrySetResult(); }

		if(abandon)
			Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => operation.WaitAsync(Timeout)));
		else
			Assert.True(await operation.WaitAsync(Timeout));

		var command = Assert.Single(scope.Driver.Commands);
		Assert.Equal(0, command.Reader.NextResultCount);
		Assert.Equal(1, command.Reader.DisposeCount);
		Assert.Equal(1, command.DisposeCount);
		await root.RollbackAsync().WaitAsync(Timeout);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public async Task Returning_ObservesUnfinishedReadAndCleansUpInOwnerContext(int outcome)
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		await using var session = context.Session;
		using var cancellation = new CancellationTokenSource();
		var statement = new InsertStatement(scope.Entity, null) { Returning = new ReturningClause() };
		var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var tag = new AsyncLocal<int> { Value = 11 };
		var callback = new ApplicationException();
		var read = new ApplicationException();
		var close = new ApplicationException();
		var release = new ApplicationException();
		int cleanup = 0;
		Task<bool> pending = null;
		System.Data.Common.DbDataReader exposed = null;
		var executor = new ReturningExecutor(async reader =>
		{
			exposed = reader;
			tag.Value = 33;
			pending = reader.ReadAsync(cancellation.Token);
			await Task.CompletedTask;

			if(outcome == 3)
				throw callback;

			return true;
		});

		scope.Driver.Read = _ => gate.Task;
		scope.Driver.ReaderDispose = () =>
		{
			cleanup = tag.Value;
			return outcome == 3 ? Task.FromException(close) : Task.CompletedTask;
		};

		if(outcome == 3)
			scope.Driver.CommandDispose = () => throw release;

		var operation = executor.ExecuteAsync(context, statement, CancellationToken.None).AsTask();
		var waiting = !operation.IsCompleted && pending != null && !pending.IsCompleted;

		if(outcome == 0)
			gate.SetResult(true);
		else if(outcome == 1)
		{
			cancellation.Cancel();
			gate.SetCanceled(cancellation.Token);
		}
		else
			gate.SetException(read);

		Assert.True(waiting);
		var error = await Record.ExceptionAsync(() => operation.WaitAsync(Timeout));

		if(outcome == 0)
		{
			Assert.IsType<InvalidOperationException>(error);
			Assert.True(await pending.WaitAsync(Timeout));
		}
		else if(outcome == 1)
		{
			Assert.Equal(cancellation.Token, Assert.IsAssignableFrom<OperationCanceledException>(error).CancellationToken);
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(Timeout));
		}
		else
		{
			Assert.Same(read, await Assert.ThrowsAsync<ApplicationException>(() => pending.WaitAsync(Timeout)));
			if(outcome == 2)
				Assert.Same(read, error);
			else
				Assert.Equal(new Exception[] { callback, read, close, release }, Assert.IsType<AggregateException>(error).InnerExceptions);
		}

		if(outcome == 3)
			Assert.Same(close, await Assert.ThrowsAsync<ApplicationException>(() => exposed.DisposeAsync().AsTask()));
		else
			await exposed.DisposeAsync();

		Assert.Equal(11, cleanup);
		Assert.Equal(11, tag.Value);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
		Assert.False(root.Context.IsCompletionRequested);
		await root.RollbackAsync().WaitAsync(Timeout);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Returning_ReportsReclaimedReadRethrownByCloseOnce(bool failCallback)
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		await using var session = context.Session;
		var statement = new InsertStatement(scope.Entity, null) { Returning = new ReturningClause() };
		var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var callback = new ApplicationException();
		var read = new ApplicationException();
		Task<bool> pending = null;
		var executor = new ReturningExecutor(reader =>
		{
			pending = reader.ReadAsync(TestContext.Current.CancellationToken);
			return failCallback ? ValueTask.FromException<bool>(callback) : ValueTask.FromResult(true);
		});

		scope.Driver.Read = _ => gate.Task;
		scope.Driver.ReaderDispose = () => gate.Task;
		var operation = executor.ExecuteAsync(context, statement, CancellationToken.None).AsTask();
		var waiting = !operation.IsCompleted && pending is { IsCompleted: false };
		gate.SetException(read);

		Assert.True(waiting);
		var error = await Record.ExceptionAsync(() => operation.WaitAsync(Timeout));
		Assert.Same(read, await Assert.ThrowsAsync<ApplicationException>(() => pending.WaitAsync(Timeout)));

		if(failCallback)
			Assert.Equal(new Exception[] { callback, read }, Assert.IsType<AggregateException>(error).InnerExceptions);
		else
			Assert.Same(read, error);

		Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
		await root.RollbackAsync().WaitAsync(Timeout);
	}

	[Fact]
	public async Task Returning_ObservesAbandonedReadTask()
	{
		var failure = new ApplicationException();
		int unobserved = 0;
		TaskScheduler.UnobservedTaskException += OnUnobserved;

		try
		{
			var read = await AbandonAsync(failure);

			for(int i = 0; i < 5; i++)
			{
				await Task.Yield();
				GC.Collect();
				GC.WaitForPendingFinalizers();

				if(!read.IsAlive)
					break;
			}

			Assert.False(read.IsAlive);
			Assert.Equal(0, Volatile.Read(ref unobserved));
		}
		finally { TaskScheduler.UnobservedTaskException -= OnUnobserved; }

		void OnUnobserved(object sender, UnobservedTaskExceptionEventArgs args)
		{
			if(args.Exception.InnerExceptions.Any(error => ReferenceEquals(error, failure)))
			{
				Interlocked.Increment(ref unobserved);
				args.SetObserved();
			}
		}

		static async Task<WeakReference> AbandonAsync(Exception failure)
		{
			await using var scope = new Scope();
			using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
			await using var session = context.Session;
			var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			scope.Driver.Read = _ => gate.Task;
			WeakReference abandoned = null;
			var executor = new ReturningExecutor(reader =>
			{
				// 测试不能再次等待读取任务，否则会掩盖框架未观察它的缺陷。
				abandoned = new WeakReference(reader.ReadAsync());
				return ValueTask.FromResult(true);
			});

			var statement = new InsertStatement(scope.Entity, null) { Returning = new ReturningClause() };
			var operation = executor.ExecuteAsync(context, statement, CancellationToken.None).AsTask();
			gate.SetException(failure);
			Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => operation.WaitAsync(Timeout)));
			await session.RollbackAsync().AsTask().WaitAsync(Timeout);
			return abandoned;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Returning_ReclaimsReaderBeforeProviderReturnsTask(bool cancel)
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		using var cancellation = new CancellationTokenSource();
		using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		await using var session = context.Session;
		using var entered = new ManualResetEventSlim();
		using var resume = new ManualResetEventSlim();
		var failure = new ApplicationException();
		scope.Driver.Read = token =>
		{
			entered.Set();
			if(!resume.Wait(Timeout))
				throw new TimeoutException();

			return cancel ? Task.FromCanceled<bool>(token) : Task.FromException<bool>(failure);
		};

		System.Data.Common.DbDataReader exposed = null;
		Task<Task<bool>> started = null;
		var executor = new ReturningExecutor(reader =>
		{
			exposed = reader;
			started = Task.Factory.StartNew(() => reader.ReadAsync(cancellation.Token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			Assert.True(entered.Wait(Timeout));
			return ValueTask.FromResult(true);
		});

		var statement = new InsertStatement(scope.Entity, null) { Returning = new ReturningClause() };
		var operation = executor.ExecuteAsync(context, statement, CancellationToken.None).AsTask();

		Task disposal, rollback;

		try
		{
			if(cancel)
				cancellation.Cancel();

			disposal = exposed.DisposeAsync().AsTask();
			rollback = root.RollbackAsync();
			Assert.False(operation.IsCompleted);
			Assert.False(disposal.IsCompleted);
			Assert.Same(disposal, exposed.CloseAsync());
			await Assert.ThrowsAsync<InvalidOperationException>(() => rollback);
			Assert.Equal(0, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		}
		finally { resume.Set(); }

		if(cancel)
		{
			var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(Timeout));
			Assert.Equal(cancellation.Token, error.CancellationToken);
			Assert.True((await started.WaitAsync(Timeout)).IsCanceled);
		}
		else
		{
			Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => operation.WaitAsync(Timeout)));
			Assert.True((await started.WaitAsync(Timeout)).IsFaulted);
		}

		await disposal.WaitAsync(Timeout);
		await root.RollbackAsync().WaitAsync(Timeout);
		Assert.Equal(Transactions.TransactionStatus.Aborted, root.Context.Status);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Returning_DoesNotReplayHandledReadFailure(bool delay)
	{
		await using var scope = new Scope();
		using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		await using var session = context.Session;
		var failure = new ApplicationException();
		var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		scope.Driver.Read = _ => delay ? gate.Task : Task.FromException<bool>(failure);
		var executor = new ReturningExecutor(async reader =>
		{
			var read = reader.ReadAsync();
			Assert.Equal(delay, !read.IsCompleted);
			if(delay)
				gate.SetException(failure);

			Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => read.WaitAsync(Timeout)));
			return true;
		});

		var statement = new InsertStatement(scope.Entity, null) { Returning = new ReturningClause() };
		Assert.True(await executor.ExecuteAsync(context, statement, default));
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		await session.RollbackAsync().AsTask().WaitAsync(Timeout);
	}

	[Fact]
	public async Task Returning_PreservesCallbackAndCleanupFailures()
	{
		await using var scope = new Scope();
		using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		await using var session = context.Session;
		var statement = new InsertStatement(scope.Entity, null) { Returning = new ReturningClause() };
		var callback = new ApplicationException();
		var close = new ApplicationException();
		var release = new ApplicationException();
		var executor = new ReturningExecutor(_ => throw callback);
		scope.Driver.ReaderDispose = () => throw close;
		scope.Driver.CommandDispose = () => throw release;
		var error = await Assert.ThrowsAsync<AggregateException>(() => executor.ExecuteAsync(context, statement, CancellationToken.None).AsTask());
		Assert.Equal(new Exception[] { callback, close, release }, error.InnerExceptions);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
		await session.RollbackAsync().AsTask().WaitAsync(Timeout);
	}

	private sealed class ReturningExecutor(Func<System.Data.Common.DbDataReader, ValueTask<bool>> execute) : DataInsertExecutor
	{
		protected override ValueTask<bool> OnMutatedAsync(IDataMutateContext context, InsertStatement statement, System.Data.Common.DbDataReader reader, CancellationToken cancellation) => execute(reader);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task ReadFailure_WithFailedCleanup_PreservesBothAndReleasesLease(bool named, bool commandFailure)
	{
		await using var scope = new Scope();
		var read = new InvalidOperationException();
		var cleanup = new ApplicationException();
		scope.Driver.Read = _ => throw read;
		scope.Driver.ReaderDispose = () => throw cleanup;
		var command = new ApplicationException();

		if(commandFailure)
			scope.Driver.CommandDispose = async () => { await Task.Yield(); throw command; };

		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var select = named ? null : new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, null, null);
			using var execute = named ? new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), null) : null;
			await using var session = named ? execute.Session : select.Session;

			if(named)
				await new DataExecuteExecutor().ExecuteAsync(execute, new ExecutionStatement(metadata), CancellationToken.None);
			else
				await new DataSelectExecutor().ExecuteAsync(select, new SelectStatement(scope.Entity), CancellationToken.None);

			var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(named ? execute.Result : select.Result);
			await using var iterator = result.GetAsyncEnumerator();
			var failure = await Assert.ThrowsAsync<AggregateException>(() => iterator.MoveNextAsync().AsTask());
			Assert.Equal(commandFailure ? new Exception[] { read, cleanup, command } : [read, cleanup], failure.InnerExceptions);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
			await session.RollbackAsync().AsTask().WaitAsync(Timeout);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
			Assert.Equal(1, Assert.Single(scope.Driver.Connections).DisposeCount);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	[InlineData(false, true)]
	public async Task NamedStream_MapsOpenAndReadErrorsAfterReleasingResources(bool opening, bool failMapping)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var cancellation = new CancellationTokenSource();
			using var context = new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), null);
			await using var session = context.Session;
			await new DataExecuteExecutor().ExecuteAsync(context, new ExecutionStatement(metadata), default);
			await session.CommitAsync();

			var original = new ProviderException();
			var mapped = new DataAccessException(scope.Driver.Name, 17, original);
			var connection = new AggregateException(new ProviderException());
			var command = new ApplicationException();
			var mapping = new ApplicationException();
			var calls = 0;
			scope.Driver.ConnectionDispose = () => throw connection;
			scope.Driver.CommandDispose = () => throw command;
			scope.Driver.Error = async (source, error, token) =>
			{
				calls++;
				Assert.Same(context, source);
				Assert.Same(original, error);
				Assert.False(token.CanBeCanceled);
				Assert.Equal(1, Assert.Single(scope.Driver.Connections).DisposeCount);
				var released = Assert.Single(scope.Driver.Commands);
				Assert.Equal(1, released.DisposeCount);

				if(!opening)
					Assert.Equal(1, released.Reader.DisposeCount);

				await Task.Yield();
				return failMapping ? throw mapping : mapped;
			};

			await using var iterator = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result).GetAsyncEnumerator(cancellation.Token);
			if(opening)
				scope.Driver.Execute = _ => throw original;
			else
			{
				Assert.True(await iterator.MoveNextAsync());
				scope.Driver.Read = _ => throw original;
			}

			var failure = await Assert.ThrowsAsync<AggregateException>(() => iterator.MoveNextAsync().AsTask().WaitAsync(Timeout));
			Assert.Equal(1, calls);
			Assert.Equal(failMapping ? new Exception[] { original, connection, command, mapping } : [mapped, connection, command], failure.InnerExceptions);
			Assert.Same(original, mapped.InnerException);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Fact]
	public async Task NamedStream_DriverCannotSilentlyTruncateTheResult()
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var context = new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), null);
			await using var session = context.Session;
			await new DataExecuteExecutor().ExecuteAsync(context, new ExecutionStatement(metadata), default);
			var original = new ProviderException();
			scope.Driver.Error = (_, _, _) => ValueTask.FromResult<Exception>(null);
			await using var iterator = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result).GetAsyncEnumerator();
			Assert.True(await iterator.MoveNextAsync());
			scope.Driver.Read = _ => throw original;
			Assert.Same(original, await Assert.ThrowsAsync<ProviderException>(() => iterator.MoveNextAsync().AsTask()));
			await session.RollbackAsync().AsTask().WaitAsync(Timeout);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task NamedStream_ReportsRepeatedReadFailureOnce(bool failCommand)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var context = new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), null);
			await using var session = context.Session;
			await new DataExecuteExecutor().ExecuteAsync(context, new ExecutionStatement(metadata), default);
			await using var iterator = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result).GetAsyncEnumerator();
			Assert.True(await iterator.MoveNextAsync());

			var original = new ProviderException();
			var repeated = Task.FromException<bool>(original);
			var cleanup = new AggregateException(new ApplicationException());
			scope.Driver.Read = _ => repeated;
			scope.Driver.ReaderDispose = () => repeated;

			if(failCommand)
			{
				scope.Driver.CommandDispose = () => throw cleanup;
				var error = await Assert.ThrowsAsync<AggregateException>(() => iterator.MoveNextAsync().AsTask());
				Assert.Equal(new Exception[] { original, cleanup }, error.InnerExceptions);
			}
			else
				Assert.Same(original, await Assert.ThrowsAsync<ProviderException>(() => iterator.MoveNextAsync().AsTask()));

			Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task NamedStream_MapsUnreadResultAndKeepsCleanupInOrder(bool cancel, bool failMapping)
	{
		await using var scope = new Scope();
		scope.Driver.Features.Set<Func<System.Data.Common.DbTransaction, System.Data.Common.DbException, bool>>(static (_, _) => false);
		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var cancellation = new CancellationTokenSource();
			using var context = new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), null);
			await using var session = context.Session;
			await new DataExecuteExecutor().ExecuteAsync(context, new ExecutionStatement(metadata), default);
			await using var iterator = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result).GetAsyncEnumerator(cancellation.Token);
			Assert.True(await iterator.MoveNextAsync());

			var original = new ProviderException();
			var mapped = new DataAccessException(scope.Driver.Name, 17, original);
			var cleanup = new ProviderException();
			var command = new AggregateException(new ApplicationException());
			var mapping = new ApplicationException();
			var calls = 0;
			scope.Driver.NextResult = token =>
			{
				Assert.False(token.CanBeCanceled);
				throw original;
			};
			scope.Driver.ReaderDispose = () => throw cleanup;
			scope.Driver.CommandDispose = () => throw command;
			scope.Driver.Error = (_, error, token) =>
			{
				calls++;
				Assert.Same(original, error);
				Assert.False(token.CanBeCanceled);
				Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
				Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
				return failMapping ? throw mapping : ValueTask.FromResult<Exception>(mapped);
			};

			if(cancel)
				cancellation.Cancel();

			var failure = await Assert.ThrowsAsync<AggregateException>(() => cancel ?
				iterator.MoveNextAsync().AsTask() : iterator.DisposeAsync().AsTask());

			Assert.Equal(1, calls);
			var errors = failure.InnerExceptions;
			if(cancel)
				Assert.Equal(cancellation.Token, Assert.IsAssignableFrom<OperationCanceledException>(errors[0]).CancellationToken);

			Assert.Equal(failMapping ? new Exception[] { original, cleanup, command, mapping } : [mapped, cleanup, command], errors.Skip(cancel ? 1 : 0));
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Fact]
	public async Task NamedStream_DoesNotMapReaderDisposalAsExecution()
	{
		await using var scope = new Scope();
		scope.Driver.Features.Set<Func<System.Data.Common.DbTransaction, System.Data.Common.DbException, bool>>(static (_, _) => false);
		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var context = new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), null);
			await using var session = context.Session;
			await new DataExecuteExecutor().ExecuteAsync(context, new ExecutionStatement(metadata), default);
			await using var iterator = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result).GetAsyncEnumerator();
			Assert.True(await iterator.MoveNextAsync());
			var close = new ProviderException();
			scope.Driver.ReaderDispose = () => throw close;
			scope.Driver.Error = (_, _, _) => throw new InvalidOperationException();
			Assert.Same(close, await Assert.ThrowsAsync<ProviderException>(() => iterator.DisposeAsync().AsTask()));
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	private sealed class ProviderException : System.Data.Common.DbException;

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task NamedStream_ReportsReaderOutputAndCommandFailuresInOrder(bool cancel)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var cancellation = new CancellationTokenSource();
			var close = new ApplicationException();
			var output = new ApplicationException();
			var release = new ApplicationException();
			var parameters = Enumerable.Range(0, 1).Select<int, Parameter>(_ => throw output);
			using var context = new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), parameters);
			await using var session = context.Session;
			await new DataExecuteExecutor().ExecuteAsync(context, new ExecutionStatement(metadata), CancellationToken.None);
			var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
			await using var iterator = result.GetAsyncEnumerator(cancellation.Token);
			Assert.True(await iterator.MoveNextAsync());
			scope.Driver.ReaderDispose = () => throw close;
			scope.Driver.CommandDispose = () => throw release;

			if(cancel)
				cancellation.Cancel();

			var error = await Assert.ThrowsAsync<AggregateException>(() => cancel ? iterator.MoveNextAsync().AsTask() : iterator.DisposeAsync().AsTask());

			if(cancel)
				Assert.Equal(cancellation.Token, Assert.IsAssignableFrom<OperationCanceledException>(error.InnerExceptions[0]).CancellationToken);

			Assert.Equal(new Exception[] { close, output, release }, error.InnerExceptions.Skip(cancel ? 1 : 0));
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
			await session.RollbackAsync().AsTask().WaitAsync(Timeout);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Stream_IndependentCleanupPreservesProviderAggregateAndOrder(bool named)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var select = named ? null : new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, null, null);
			using var execute = named ? new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), null) : null;
			await using var session = named ? execute.Session : select.Session;

			if(named)
				await new DataExecuteExecutor().ExecuteAsync(execute, new ExecutionStatement(metadata), CancellationToken.None);
			else
				await new DataSelectExecutor().ExecuteAsync(select, new SelectStatement(scope.Entity), CancellationToken.None);

			await session.CommitAsync();
			var read = new ApplicationException();
			var close = new AggregateException();
			var connection = new AggregateException(new ApplicationException());
			var command = new ApplicationException();
			scope.Driver.Read = _ => throw read;
			scope.Driver.ReaderDispose = () => throw close;
			scope.Driver.ConnectionDispose = () => throw connection;
			scope.Driver.CommandDispose = () => throw command;
			var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(named ? execute.Result : select.Result);
			await using var iterator = result.GetAsyncEnumerator();
			var error = await Assert.ThrowsAsync<AggregateException>(() => iterator.MoveNextAsync().AsTask());

			Assert.Equal(new Exception[] { read, close, connection, command }, error.InnerExceptions);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
			Assert.Equal(1, Assert.Single(scope.Driver.Connections).DisposeCount);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task MutationSelect_KeepsReadAndCleanupFailures(bool update)
	{
		await using var scope = new Scope();
		var read = new ApplicationException();
		var close = new ApplicationException();
		var release = new ApplicationException();
		scope.Driver.Read = async _ =>
		{
			await Task.Yield();
			throw read;
		};
		scope.Driver.ReaderDispose = () => throw close;
		scope.Driver.CommandDispose = () => throw release;

		using var insert = update ? null : new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		using var change = update ? new DataUpdateContext(scope.Access, scope.Name, new Row(), null, null,
			DataUpdateOptions.Return(ReturningKind.Newer, nameof(Row.Value)).Build()) : null;
		IDataAccessContext context = update ? change : insert;
		await using var session = context.Session;
		var executor = new DataSelectExecutor();
		var error = await Assert.ThrowsAsync<AggregateException>(() => executor.ExecuteAsync(context, new SelectStatement(scope.Entity), CancellationToken.None).AsTask());

		Assert.Equal(new Exception[] { read, close, release }, error.InnerExceptions);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
		await session.RollbackAsync().AsTask().WaitAsync(Timeout);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task WritableCommand_BuffersOnceAndChecksCancellationWhileReading(bool cancel)
	{
		const int ROWS = 512;
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Insert);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var cancellation = new CancellationTokenSource();
			var locals = Enumerable.Range(1, 64).Select(index => new AsyncLocal<int>(static _ => { }) { Value = index }).ToArray();
			var reads = 0;
			long start = 0;
			long allocated = 0;
			scope.Driver.Read = _ =>
			{
				reads++;
				if(reads == 1 && cancel)
					cancellation.Cancel();
				if(reads == 16)
					start = GC.GetAllocatedBytesForCurrentThread();
				if(reads == ROWS)
					allocated = GC.GetAllocatedBytesForCurrentThread() - start;

				return Task.FromResult(reads <= ROWS);
			};

			var result = scope.Access.ExecuteAsync<int>(scope.Name, cancellation.Token);
			Assert.Empty(scope.Driver.Commands);
			await using var iterator = result.GetAsyncEnumerator();

			if(cancel)
			{
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => iterator.MoveNextAsync().AsTask().WaitAsync(Timeout));
				Assert.Equal(1, reads);
				Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.RollbackCount);
			}
			else
			{
				Assert.True(await iterator.MoveNextAsync());
				Assert.Equal(ROWS + 1, reads);
				Assert.InRange(allocated, 0, ROWS * 256L);
				Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.CommitCount);
				Assert.Equal(1, iterator.Current);
			}

			Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
			Assert.Equal(1, Assert.Single(scope.Driver.Connections).DisposeCount);
			Assert.Equal(64, locals[^1].Value);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task WritableCommand_StopsOnCancellationInTrailingResult(bool cancelBetweenResults)
	{
		await using var scope = new Scope();
		using var cancellation = new CancellationTokenSource();
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Update);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var reads = 0;
			var results = 0;
			scope.Driver.NextResult = async _ =>
			{
				await Task.Yield();
				return ++results == 1;
			};
			scope.Driver.Read = _ =>
			{
				if(++reads == 3)
					cancellation.Cancel();

				return Task.FromResult(reads == 1 || reads == 3 && !cancelBetweenResults);
			};

			await using var iterator = scope.Access.ExecuteAsync<int>(scope.Name, cancellation.Token).GetAsyncEnumerator();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => iterator.MoveNextAsync().AsTask().WaitAsync(Timeout));

			Assert.Equal(3, reads);
			Assert.Equal(1, results);
			var command = Assert.Single(scope.Driver.Commands);
			Assert.Equal(1, command.Reader.DisposeCount);
			Assert.Equal(1, command.DisposeCount);
			Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.RollbackCount);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Fact]
	public async Task WritableCommand_CannotStartReaderAfterEmptySessionCommit()
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Insert);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var context = new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), null);
			await using var session = context.Session;
			await session.CommitAsync();
			await using var command = session.Build(context, new ExecutionStatement(metadata));

			await Assert.ThrowsAsync<DataException>(() => command.ExecuteReaderAsync(TestContext.Current.CancellationToken));
			Assert.Empty(scope.Driver.Connections);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false, null, true)]
	[InlineData(false, null, false)]
	[InlineData(true, typeof(object), false)]
	[InlineData(false, typeof(int), false)]
	public async Task NamedCommand_DoesNotMapCommandCreationAsExecution(bool scalar, Type resultType, bool builder)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Insert);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var cause = new ProviderException();
			if(builder)
				scope.Driver.BuilderFailure = cause;
			else
				scope.Driver.CommandCreationFailure = cause;

			scope.Driver.Error = static (_, _, _) => throw new InvalidOperationException();

			using var context = new DataExecuteContext(scope.Access, metadata.Name, scalar, resultType, null);
			var failure = await Assert.ThrowsAsync<ProviderException>(() => scope.Provider.ExecuteAsync(context, CancellationToken.None).AsTask().WaitAsync(Timeout));
			Assert.Same(cause, failure);
			Assert.Empty(scope.Driver.Connections);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData("reader", false, typeof(int))]
	[InlineData("reader", true, typeof(int))]
	[InlineData("command", false, typeof(int))]
	[InlineData("command", false, null)]
	[InlineData("command", true, typeof(int))]
	[InlineData("statement", false, typeof(int))]
	[InlineData("output", false, typeof(int))]
	[InlineData("output", false, null)]
	[InlineData("output", true, typeof(int))]
	public async Task NamedCommand_DoesNotMapCleanupAsExecution(string stage, bool scalar, Type resultType)
	{
		await using var scope = new Scope();
		scope.Driver.Features.Set<Func<System.Data.Common.DbTransaction, System.Data.Common.DbException, bool>>(static (_, _) => false);
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Update);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var cleanup = new ProviderException();
			var calls = 0;
			Exception reported = null;

			switch(stage)
			{
				case "reader":
					scope.Driver.ReaderDispose = () => throw cleanup;
					break;
				case "command":
					scope.Driver.CommandDispose = () => throw cleanup;
					break;
				case "statement":
					scope.Driver.StatementDispose = () => throw cleanup;
					break;
			}

			scope.Driver.Error = (_, error, _) =>
			{
				calls++;
				return ValueTask.FromResult(error);
			};
			scope.Provider.Error += (_, args, _) =>
			{
				reported = args.Exception;
				return ValueTask.CompletedTask;
			};

			var parameters = stage == "output" ? Enumerable.Range(0, 1).Select<int, Parameter>(_ => throw cleanup) : null;
			using var context = new DataExecuteContext(scope.Access, metadata.Name, scalar, resultType, parameters);
			var failure = await Assert.ThrowsAsync<ProviderException>(() => scope.Provider.ExecuteAsync(context, CancellationToken.None).AsTask().WaitAsync(Timeout));
			Assert.Same(cleanup, failure);
			Assert.Same(cleanup, reported);
			Assert.Equal(0, calls);
			Assert.Equal(Transactions.TransactionStatus.Aborted, context.Session.Completion.Status);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task NamedCommand_MapsDrainErrorAfterCancellation(bool scalar, bool repeated)
	{
		await using var scope = new Scope();
		scope.Driver.Features.Set<Func<System.Data.Common.DbTransaction, System.Data.Common.DbException, bool>>(static (_, _) => false);
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Update);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var canceled = new OperationCanceledException(new CancellationToken(true));
			Exception original = repeated ? canceled : new ProviderException();
			var mapped = new DataAccessException(scope.Driver.Name, 17, original);
			var cleanup = new AggregateException(new ProviderException());
			var command = new ApplicationException();
			var statement = new InvalidOperationException();
			var calls = 0;
			scope.Driver.Read = _ => throw canceled;
			scope.Driver.NextResult = _ => throw original;
			scope.Driver.ReaderDispose = () => throw cleanup;
			scope.Driver.CommandDispose = () => throw command;
			scope.Driver.StatementDispose = () => throw statement;
			scope.Driver.Error = (source, error, token) =>
			{
				calls++;
				Assert.Same(original, error);
				Assert.False(token.CanBeCanceled);
				Assert.Equal(Transactions.TransactionStatus.Aborted, source.Session.Completion.Status);
				return ValueTask.FromResult<Exception>(mapped);
			};

			using var context = new DataExecuteContext(scope.Access, metadata.Name, scalar, typeof(int), null);
			var failure = await Assert.ThrowsAsync<AggregateException>(() => scope.Provider.ExecuteAsync(context, CancellationToken.None).AsTask().WaitAsync(Timeout));
			Assert.Equal(repeated ? 0 : 1, calls);
			Assert.Equal(repeated ? new Exception[] { canceled, cleanup, command, statement } : [canceled, mapped, cleanup, command, statement], failure.InnerExceptions);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task NamedCommand_DoesNotAttributePopulatorErrorToReader(bool deferred, bool drain)
	{
		await using var scope = new Scope();
		await using var transaction = deferred ? new Transaction() : null;
		var metadata = new DataCommand(null, scope.Name, deferred ? DataCommandMutability.None : DataCommandMutability.Update);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var original = new ProviderException();
			var mapped = new DataAccessException(scope.Driver.Name, 17, original);
			var observed = new List<Exception>();
			var calls = 0;
			scope.Driver.Features.Set<Func<System.Data.Common.DbTransaction, System.Data.Common.DbException, bool>>((_, error) =>
			{
				observed.Add(error);
				return false;
			});

			if(drain)
				scope.Driver.NextResult = _ => throw original;

			scope.Driver.Error = (_, error, _) =>
			{
				calls++;
				Assert.Same(original, error);
				return ValueTask.FromResult<Exception>(mapped);
			};

			await using var iterator = scope.Access.ExecuteAsync<FailingResult>(scope.Name).GetAsyncEnumerator();
			var failure = await Record.ExceptionAsync(() => iterator.MoveNextAsync().AsTask().WaitAsync(Timeout));

			if(drain)
			{
				Assert.Same(original, Assert.Single(observed));
				Assert.Collection(Assert.IsType<AggregateException>(failure).InnerExceptions,
					error => Assert.IsType<ProviderException>(error),
					error => Assert.Same(mapped, error));
			}
			else
			{
				Assert.Empty(observed);
				Assert.IsType<ProviderException>(failure);
			}

			Assert.Equal(drain ? 1 : 0, calls);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	private sealed class FailingResult
	{
		// 结果模型的属性赋值可能访问其它数据库，抛出的异常不属于当前读取器。
		public int Value { get => 0; set => throw new ProviderException(); }
	}

	[Theory]
	[InlineData(false, null, true)]
	[InlineData(true, typeof(object), true)]
	[InlineData(false, typeof(int), true)]
	[InlineData(false, null, false)]
	[InlineData(true, typeof(object), false)]
	[InlineData(false, typeof(int), false)]
	public async Task NamedCommand_MapsExecutionOnceAfterRollbackAndRetainsCleanup(bool scalar, Type resultType, bool databaseError)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Insert);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			Exception original = databaseError ? new ProviderException() : new ApplicationException();
			var mapped = new DataAccessException(scope.Driver.Name, 17, original);
			var cleanup = new AggregateException(new ProviderException());
			var statement = new ApplicationException();
			var calls = 0;
			Exception reported = null;
			scope.Driver.Execute = _ => throw original;
			scope.Driver.CommandDispose = () => throw cleanup;
			scope.Driver.StatementDispose = () => throw statement;
			scope.Driver.Error = (context, error, token) =>
			{
				calls++;
				Assert.Same(original, error);
				Assert.False(token.CanBeCanceled);
				Assert.Equal(Transactions.TransactionStatus.Aborted, context.Session.Completion.Status);
				Assert.Null(context.Session.Connection);
				Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
				return ValueTask.FromResult<Exception>(mapped);
			};
			scope.Provider.Error += (_, args, _) =>
			{
				reported = args.Exception;
				return ValueTask.CompletedTask;
			};

			using var context = new DataExecuteContext(scope.Access, metadata.Name, scalar, resultType, null);
			var failure = await Assert.ThrowsAsync<AggregateException>(() => scope.Provider.ExecuteAsync(context, CancellationToken.None).AsTask().WaitAsync(Timeout));

			Assert.Same(failure, reported);
			Assert.Equal(1, calls);
			Assert.Equal(new Exception[] { mapped, cleanup, statement }, failure.InnerExceptions);
			Assert.Same(original, mapped.InnerException);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task NamedCommand_MapsScalarReadBeforeReportingCleanup(bool failCommand, bool repeated)
	{
		await using var scope = new Scope();
		scope.Driver.Features.Set<Func<System.Data.Common.DbTransaction, System.Data.Common.DbException, bool>>(static (_, _) => false);
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Update);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var original = new ProviderException();
			var mapped = new DataAccessException(scope.Driver.Name, 17, original);
			var cleanup = new AggregateException(new ProviderException());
			var command = new ApplicationException();
			var calls = 0;
			scope.Driver.Read = _ => throw original;
			scope.Driver.ReaderDispose = () => throw cleanup;

			if(failCommand)
				scope.Driver.CommandDispose = () => throw command;

			if(repeated)
				scope.Driver.StatementDispose = () => throw (failCommand ? (Exception)cleanup : original);

			scope.Driver.Error = (source, error, token) =>
			{
				calls++;
				Assert.Same(original, error);
				Assert.False(token.CanBeCanceled);
				Assert.Equal(Transactions.TransactionStatus.Aborted, source.Session.Completion.Status);
				Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
				Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
				return ValueTask.FromResult<Exception>(mapped);
			};

			using var context = new DataExecuteContext(scope.Access, metadata.Name, true, typeof(int), null);
			var failure = await Assert.ThrowsAsync<AggregateException>(() => scope.Provider.ExecuteAsync(context, CancellationToken.None).AsTask().WaitAsync(Timeout));
			Assert.Equal(1, calls);
			Assert.Equal(failCommand ? new Exception[] { mapped, cleanup, command } : [mapped, cleanup], failure.InnerExceptions);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task NamedCommand_ErrorNotificationPreservesMappedFailure(bool accessor, bool cleanup)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Insert);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var original = new ProviderException();
			var mapped = new DataAccessException(scope.Driver.Name, 17, original);
			var release = new AggregateException(new ApplicationException());
			var notification = new AggregateException(new InvalidOperationException());
			Exception reported = null;
			scope.Driver.Execute = _ => throw original;
			scope.Driver.Error = (_, error, _) =>
			{
				Assert.Same(original, error);
				return ValueTask.FromResult<Exception>(mapped);
			};

			if(cleanup)
				scope.Driver.CommandDispose = () => throw release;

			if(accessor)
				scope.Access.Error += OnErrorAsync;
			else
				scope.Provider.Error += OnErrorAsync;

			var failure = await Assert.ThrowsAsync<AggregateException>(() => scope.Access.ExecuteAsync(scope.Name, CancellationToken.None).AsTask().WaitAsync(Timeout));
			Assert.Equal(new Exception[] { reported, notification }, failure.InnerExceptions);

			if(cleanup)
				Assert.Equal(new Exception[] { mapped, release }, Assert.IsType<AggregateException>(reported).InnerExceptions);
			else
				Assert.Same(mapped, reported);
			Assert.Same(original, mapped.InnerException);
			Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.RollbackCount);

			async ValueTask OnErrorAsync(object sender, DataAccessErrorEventArgs args, CancellationToken cancellation)
			{
				await Task.Yield();
				Assert.Same(accessor ? (object)scope.Access : scope.Provider, sender);
				Assert.False(cancellation.CanBeCanceled);
				reported = args.Exception;
				throw notification;
			}
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false, 0)]
	[InlineData(false, 1)]
	[InlineData(true, 0)]
	[InlineData(true, 1)]
	public async Task NamedCommand_ErrorNotificationRethrowingGroupMemberPreservesGroup(bool map, int index)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Insert);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var original = new ProviderException();
			var mapped = new DataAccessException(scope.Driver.Name, 17, original);
			var cleanup = new AggregateException(new ApplicationException());
			AggregateException reported = null;
			scope.Driver.Execute = _ => throw original;
			scope.Driver.CommandDispose = () => throw cleanup;

			if(map)
				scope.Driver.Error = (_, _, _) => ValueTask.FromResult<Exception>(mapped);

			scope.Provider.Error += (_, args, _) =>
			{
				reported = Assert.IsType<AggregateException>(args.Exception);
				throw reported.InnerExceptions[index];
			};

			var failure = await Assert.ThrowsAsync<AggregateException>(() => scope.Access.ExecuteAsync(scope.Name, CancellationToken.None).AsTask().WaitAsync(Timeout));
			Assert.Same(reported, failure);
			Assert.Equal(new Exception[] { map ? mapped : original, cleanup }, failure.InnerExceptions);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(false, true)]
	public async Task NamedCommand_WrapsAggregateReplacedByDriverOrHandler(bool driver, bool cleanup)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Insert);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var original = new ProviderException();
			var mapped = new DataAccessException(scope.Driver.Name, 17, original);
			var release = new ApplicationException();
			var replacement = cleanup ? new AggregateException(mapped, release) : new AggregateException(mapped);
			scope.Driver.Execute = _ => throw original;
			scope.Driver.Error = (_, _, _) => ValueTask.FromResult<Exception>(driver ? replacement : mapped);

			if(cleanup)
				scope.Driver.CommandDispose = () => throw release;

			if(!driver)
			{
				scope.Provider.Error += (_, args, _) =>
				{
					if(cleanup)
						Assert.Equal(replacement.InnerExceptions, Assert.IsType<AggregateException>(args.Exception).InnerExceptions);
					else
						Assert.Same(mapped, args.Exception);

					args.Exception = replacement;
					return ValueTask.CompletedTask;
				};
			}

			var failure = await Assert.ThrowsAsync<DataException>(() => scope.Access.ExecuteAsync(scope.Name, CancellationToken.None).AsTask().WaitAsync(Timeout));
			Assert.Same(replacement, failure.InnerException);
			Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.RollbackCount);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task NamedCommand_FailedMappingPreservesProviderAndCleanupExceptions(bool cleanup)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Update);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var original = new ProviderException();
			var release = new ApplicationException();
			var mapping = new InvalidOperationException();
			scope.Driver.Read = _ => throw original;
			scope.Driver.Error = (_, _, _) => throw mapping;

			if(cleanup)
				scope.Driver.ReaderDispose = () => throw release;

			await using var iterator = scope.Access.ExecuteAsync<int>(scope.Name).GetAsyncEnumerator();
			var error = await Assert.ThrowsAsync<AggregateException>(() => iterator.MoveNextAsync().AsTask().WaitAsync(Timeout));

			Assert.Equal(cleanup ? new Exception[] { original, release, mapping } : [original, mapping], error.InnerExceptions);
			Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.RollbackCount);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task NamedCommand_ReportsCleanupRepeatedByMappingOnce(bool deferred, bool rethrow)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name, deferred ? DataCommandMutability.None : DataCommandMutability.Update);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var original = new ProviderException();
			var cleanup = new AggregateException(new ProviderException());
			var calls = 0;
			scope.Driver.Read = _ => throw original;
			scope.Driver.ReaderDispose = () => throw cleanup;
			scope.Driver.Error = (_, error, _) =>
			{
				calls++;
				Assert.Same(original, error);
				return rethrow ? throw cleanup : ValueTask.FromResult<Exception>(cleanup);
			};

			await using var iterator = scope.Access.ExecuteAsync<int>(scope.Name).GetAsyncEnumerator();
			var failure = await Assert.ThrowsAsync<AggregateException>(() => iterator.MoveNextAsync().AsTask().WaitAsync(Timeout));
			Assert.Equal(1, calls);
			Assert.Equal(new Exception[] { original, cleanup }, failure.InnerExceptions);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Fact]
	public async Task NamedCommand_DoesNotReturnRolledBackRowsWhenCleanupErrorIsHandled()
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Insert);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var cause = new AggregateException(new ProviderException());
			scope.Driver.StatementDispose = () => throw cause;
			scope.Provider.Error += (_, args, _) =>
			{
				Assert.Same(cause, args.Exception);
				Assert.Null(Assert.IsType<DataExecuteContext>(args.Context).Result);
				args.ExceptionHandled = true;
				return ValueTask.CompletedTask;
			};

			await using var iterator = scope.Access.ExecuteAsync<int>(scope.Name).GetAsyncEnumerator();
			Assert.False(await iterator.MoveNextAsync().AsTask().WaitAsync(Timeout));
			Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.RollbackCount);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task NamedCommand_KeepsExecutionAndCommandDisposalFailures(bool scalar)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var execution = new ApplicationException();
			var release = new AggregateException();
			scope.Driver.Execute = _ => throw execution;
			scope.Driver.CommandDispose = () => throw release;
			using var context = new DataExecuteContext(scope.Access, scope.Name, scalar, scalar ? typeof(object) : null, null);
			await using var session = context.Session;
			var executor = new DataExecuteExecutor();
			var error = await Assert.ThrowsAsync<AggregateException>(() => executor.ExecuteAsync(context, new ExecutionStatement(metadata), CancellationToken.None).AsTask());

			Assert.Equal(new Exception[] { execution, release }, error.InnerExceptions);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
			await session.RollbackAsync().AsTask().WaitAsync(Timeout);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public async Task Command_KeepsExecutionFailureWhenCleanupAlsoFails(int kind)
	{
		await using var scope = new Scope();
		var execution = new ApplicationException();
		var release = new AggregateException();
		scope.Driver.Execute = _ => throw execution;
		scope.Driver.CommandDispose = () => throw release;
		using var aggregate = kind == 0 ? new DataAggregateContext(scope.Access, scope.Name, DataAggregate.Count(nameof(Row.Value)), null) : null;
		using var exists = kind == 0 ? null : new DataExistContext(scope.Access, scope.Name, null);
		IDataAccessContext context = kind == 0 ? aggregate : exists;
		await using var session = context.Session;
		IStatementBase statement = kind switch
		{
			0 => new AggregateStatement(scope.Entity),
			1 => new ExistStatement(scope.Entity),
			_ => new Statement(),
		};
		var error = await Assert.ThrowsAsync<AggregateException>(() => new CommandExecutor().ExecuteAsync(context, statement).AsTask());
		Assert.Equal(new Exception[] { execution, release }, error.InnerExceptions);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
		await session.RollbackAsync().AsTask().WaitAsync(Timeout);
	}

	[Fact]
	public async Task OpenStream_PreservesOpenConnectionAndCommandFailures()
	{
		var open = new ApplicationException();
		var connection = new AggregateException();
		var command = new ApplicationException();
		await using var scope = new Scope(_ => throw open);
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, null, null);
		await using var session = context.Session;
		DataConnectorManager.GetConnector(context.Source).Failed += (_, args, _) =>
		{
			args.ExceptionHandled = true;
			return ValueTask.CompletedTask;
		};
		await new DataSelectExecutor().ExecuteAsync(context, new SelectStatement(scope.Entity), CancellationToken.None);
		await session.CommitAsync();
		scope.Driver.ConnectionDispose = () => throw connection;
		scope.Driver.CommandDispose = () => throw command;
		await using var iterator = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result).GetAsyncEnumerator();
		var error = await Assert.ThrowsAsync<AggregateException>(() => iterator.MoveNextAsync().AsTask());
		Assert.Equal(new Exception[] { open, connection, command }, error.InnerExceptions);
		Assert.Equal(1, Assert.Single(scope.Driver.Connections).DisposeCount);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
	}

	[Fact]
	public async Task OpenStream_PreservesAnAggregateRethrownByAnotherOperation()
	{
		await using var scope = new Scope();
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, null, null);
		await using var session = context.Session;
		await new DataSelectExecutor().ExecuteAsync(context, new SelectStatement(scope.Entity), CancellationToken.None);
		var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
		await session.CommitAsync();
		var read = new ApplicationException();
		var connection = new ApplicationException();
		var release = new ApplicationException();
		scope.Driver.Execute = _ => throw read;
		scope.Driver.ConnectionDispose = () => throw connection;

		await using var first = result.GetAsyncEnumerator();
		var original = await Assert.ThrowsAsync<AggregateException>(() => first.MoveNextAsync().AsTask());
		Assert.Equal(new Exception[] { read, connection }, original.InnerExceptions);

		scope.Driver.ConnectionDispose = null;
		scope.Driver.Execute = _ => throw original;
		scope.Driver.CommandDispose = () => throw release;
		await using var second = result.GetAsyncEnumerator();
		var error = await Assert.ThrowsAsync<AggregateException>(() => second.MoveNextAsync().AsTask());
		Assert.Equal(new Exception[] { original, release }, error.InnerExceptions);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task BatchAsync_PreservesWriteAndSourceDisposalFailures(bool upsert)
	{
		await using var scope = new Scope();
		var write = new ApplicationException();
		var cleanup = new ApplicationException();
		var disposed = 0;
		scope.Driver.Batch = (_, _, _) => throw write;
		var error = await Assert.ThrowsAsync<AggregateException>(() => upsert ?
			scope.Access.UpsertManyAsync(scope.Name, Read(), (ISchema)null, null).AsTask() :
			scope.Access.InsertManyAsync(scope.Name, Read(), (ISchema)null, null).AsTask());
		Assert.Equal(new Exception[] { write, cleanup }, error.InnerExceptions);
		Assert.Equal(1, disposed);

		IEnumerable<Row> Read()
		{
			try
			{
				for(int i = 0; i < 257; i++)
					yield return new Row { Value = i };
			}
			finally
			{
				disposed++;
				throw cleanup;
			}
		}
	}

	[Fact]
	public async Task BatchAsync_PreservesCommandAndStatementEnumeratorFailures()
	{
		await using var scope = new Scope();
		var execute = new AggregateException(new ApplicationException());
		var cleanup = new ApplicationException();
		scope.Driver.Execute = _ => throw execute;
		scope.Driver.StatementDispose = () => throw cleanup;
		var error = await Assert.ThrowsAsync<AggregateException>(() =>
			scope.Access.InsertManyAsync(scope.Name, new[] { new Row() }, (ISchema)null, null).AsTask());
		Assert.Equal(new Exception[] { execute, cleanup }, error.InnerExceptions);
		Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.RollbackCount);
	}

	private sealed class CommandExecutor : DataExecutor { }

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task OpenStream_KeepsIndependentConnectionFailureBeforeCommandFailure(bool named)
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			using var select = named ? null : new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, null, null);
			using var execute = named ? new DataExecuteContext(scope.Access, metadata.Name, false, typeof(int), null) : null;
			await using var session = named ? execute.Session : select.Session;

			if(named)
				await new DataExecuteExecutor().ExecuteAsync(execute, new ExecutionStatement(metadata), CancellationToken.None);
			else
				await new DataSelectExecutor().ExecuteAsync(select, new SelectStatement(scope.Entity), CancellationToken.None);

			await session.CommitAsync();
			var execution = new AggregateException(new ProviderException());
			scope.Driver.Error = (_, _, _) => throw new Xunit.Sdk.XunitException("Provider aggregates are opaque.");
			var connection = new AggregateException();
			var release = new ApplicationException();
			scope.Driver.Execute = _ => throw execution;
			scope.Driver.ConnectionDispose = () => throw connection;
			scope.Driver.CommandDispose = () => throw release;
			var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(named ? execute.Result : select.Result);
			await using var iterator = result.GetAsyncEnumerator();
			var error = await Assert.ThrowsAsync<AggregateException>(() => iterator.MoveNextAsync().AsTask());

			Assert.Equal(new Exception[] { execution, connection, release }, error.InnerExceptions);
			Assert.Equal(1, Assert.Single(scope.Driver.Connections).DisposeCount);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Fact]
	public async Task OpenStream_KeepsExecutionAndCommandDisposalFailures()
	{
		await using var scope = new Scope();
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, null, null);
		await using var session = context.Session;
		var execution = new ApplicationException();
		var release = new ApplicationException();
		scope.Driver.Execute = _ => throw execution;
		scope.Driver.CommandDispose = () => throw release;
		await new DataSelectExecutor().ExecuteAsync(context, new SelectStatement(scope.Entity), CancellationToken.None);
		var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
		await using var iterator = result.GetAsyncEnumerator();
		var error = await Assert.ThrowsAsync<AggregateException>(() => iterator.MoveNextAsync().AsTask());
		Assert.Equal(new Exception[] { execution, release }, error.InnerExceptions);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
		await session.RollbackAsync().AsTask().WaitAsync(Timeout);
	}

	private static async Task AssertBufferedResultCancellationAsync(Scope scope, IAsyncEnumerable<int> result)
	{
		using var cancellation = new CancellationTokenSource();
		var reads = 0;
		var readerCleanup = new Gate();
		var commandCleanup = new Gate();
		scope.Driver.ReaderDispose = () => readerCleanup.WaitAsync(CancellationToken.None).AsTask();
		scope.Driver.CommandDispose = () => commandCleanup.WaitAsync(CancellationToken.None).AsTask();
		scope.Driver.Read = token =>
		{
			Assert.Equal(cancellation.Token, token);

			//即使令牌已取消，提供程序也可能返回已缓冲的记录。
			return Task.FromResult(++reads <= 2);
		};
		await using var iterator = result.GetAsyncEnumerator(cancellation.Token);
		Assert.True(await iterator.MoveNextAsync());
		Assert.Equal(1, iterator.Current);
		cancellation.Cancel();
		var operation = iterator.MoveNextAsync().AsTask();

		try
		{
			Assert.False(operation.IsCompleted);
			await readerCleanup.Entered.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			var command = Assert.Single(scope.Driver.Commands);
			Assert.Equal(0, command.DisposeCount);
			readerCleanup.Release.TrySetResult();
			await commandCleanup.Entered.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			commandCleanup.Release.TrySetResult();
			var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(Timeout));
			Assert.Equal(cancellation.Token, error.CancellationToken);
			Assert.Equal(1, reads);
			Assert.Equal(1, command.Reader.DisposeCount);
			Assert.Equal(1, command.DisposeCount);
		}
		finally
		{
			readerCleanup.Release.TrySetResult();
			commandCleanup.Release.TrySetResult();
			await Record.ExceptionAsync(() => operation.WaitAsync(Timeout));
		}
	}

	[Theory]
	[InlineData(DbType.Date)]
	[InlineData(DbType.Time)]
	public async Task ExplicitTemporalNullDoesNotUseDefaultAsync(DbType type)
	{
		await using var scope = new Scope();
		scope.Entity.Properties.Simplex(nameof(TemporalRow.Stamp), type, true).DefaultValue = new DateTime(2024, 2, 29, 12, 30, 0);
		var rows = new[] { new TemporalRow(), new TemporalRow { Stamp = DBNull.Value } };

		var count = await scope.Access.ImportAsync(scope.Name, rows, [nameof(TemporalRow.Stamp)], null, TestContext.Current.CancellationToken);

		Assert.Equal(2, count);
		Assert.Equal(2, scope.Driver.Rows.Count);
		Assert.All(scope.Driver.Rows, Assert.Null);
	}

	private sealed class TemporalRow
	{
		public object Stamp { get; init; }
	}

	[Fact]
	public async Task ImportAsync_ReferenceSourcePreservesModelAndRecordIdentity()
	{
		await using var scope = new Scope();
		var rows = new[] { new Parent { Value = 17 }, new Parent { Value = 23 } };
		var source = new Input<Parent>(rows, -1);
		scope.Access.Imported += (_, args, _) =>
		{
			Assert.Equal(typeof(Parent), args.Context.ModelType);
			Assert.Same(source, args.Context.Data);
			return ValueTask.CompletedTask;
		};
		Assert.Equal(2, await scope.Access.ImportAsync(scope.Name, source, [nameof(Parent.Value)], null, CancellationToken.None));
		Assert.Equal([17, 23], scope.Driver.Rows.Cast<int>());
		Assert.Collection(scope.Driver.ImportTargets,
			target => Assert.Same(rows[0], target),
			target => Assert.Same(rows[1], target));
		Assert.Equal(1, source.Enumerations);
		Assert.Equal(1, source.Disposals);
	}

	[Fact]
	public async Task ImportAsync_GeneratedSequenceReturnsUpdatedStructTarget()
	{
		await using var scope = new Scope();
		var property = (IDataEntitySimplexProperty)scope.Entity.Properties[nameof(Row.Value)];
		property.Sequence = DataEntityPropertySequence.Create(property, new DataPropertySequence("#", 101, 7));
		scope.Access.Sequencer.Sequence = new SequenceMocker();
		var rows = new[] { new Row { Value = 0 } };
		var source = new Input<Row>(rows, -1);
		Assert.Equal(1, await scope.Access.ImportAsync(scope.Name, source, [nameof(Row.Value)], null, CancellationToken.None));
		Assert.Equal(101, Assert.IsType<int>(Assert.Single(scope.Driver.Rows)));
		Assert.Equal(101, Assert.IsType<Row>(Assert.Single(scope.Driver.ImportTargets)).Value);
		Assert.Equal(0, rows[0].Value);
	}

	private struct Row
	{
		public int Value;
	}

	private sealed class UpdateRow
	{
		public int ParentId { get; set; }
		public int Id { get; set; }
		public int Value { get; set; }
	}

	private sealed class UpdateService : DataServiceBase<UpdateRow>
	{
		public UpdateService(Scope scope, IServiceProvider services) : base(scope.Name, services)
		{
			scope.Entity.Properties.Simplex(nameof(UpdateRow.ParentId), DataType.Int32, false);
			scope.Entity.Properties.Simplex(nameof(UpdateRow.Id), DataType.Int32, false);
			scope.Entity.SetKey(nameof(UpdateRow.ParentId), nameof(UpdateRow.Id));
			this.Accessor = scope.Access;
		}

		protected override ValueTask AuthorizeAsync(DataServiceMethod method, IDataOptions options, CancellationToken cancellation) => ValueTask.CompletedTask;
	}

	[Fact]
	public async Task UpdateManyAsync_BindsParentKeyAndSkipsNullItemsInCollection()
	{
		await using var scope = new Scope();
		using var services = new ServiceCollection().BuildServiceProvider();
		IDataService service = new UpdateService(scope, services);
		UpdateRow[] items = [new() { Id = 1, Value = 17 }, null, new() { Id = 2, Value = 23 }];

		Assert.Equal(0, await service.UpdateManyAsync("42", null));
		Assert.Empty(scope.Driver.Connections);
		Assert.Equal(2, await service.UpdateManyAsync("42", items));
		Assert.Equal([1, 2], scope.Driver.Rows.Cast<IDataDictionary<UpdateRow>>().Select(row => row.GetValue<int>(nameof(UpdateRow.Id), 0)));
		Assert.All(scope.Driver.Rows.Cast<IDataDictionary<UpdateRow>>(), row => Assert.Equal(42, row.GetValue<int>(nameof(UpdateRow.ParentId), 0)));
		Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.CommitCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task UpdateManyAsync_StreamsRecordsAndCommitsOnlyAfterInputCompletes(bool cancel)
	{
		await using var scope = new Scope();
		using var cancellation = new CancellationTokenSource();
		using var services = new ServiceCollection().BuildServiceProvider();
		IDataService service = new UpdateService(scope, services);
		var source = new Input<UpdateRow>([new() { Id = 1, Value = 17 }, new() { Id = 2, Value = 23 }], 1);
		scope.Driver.Batch = (context, batch, token) =>
		{
			var criteria = Assert.IsType<DataUpdateContext>(context).Criteria;
			Assert.True(criteria.TryGetValue(nameof(UpdateRow.ParentId), out var parentId));
			Assert.Equal(42, parentId);
			Assert.True(criteria.TryGetValue(nameof(UpdateRow.Id), out var id));
			Assert.Equal(scope.Driver.Rows.Count + 1, id);
		};
		var operation = service.UpdateManyAsync("42", source, cancellation.Token).AsTask();

		try
		{
			await source.Paused.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			Assert.Equal(17, Assert.IsAssignableFrom<IDataDictionary<UpdateRow>>(Assert.Single(scope.Driver.Rows)).GetValue<int>(nameof(UpdateRow.Value), 0));
			var connection = Assert.Single(scope.Driver.Connections);
			Assert.Equal(0, connection.Transaction.CommitCount);

			if(cancel)
			{
				cancellation.Cancel();
				var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(Timeout));
				Assert.Equal(cancellation.Token, error.CancellationToken);
				Assert.Equal(0, connection.Transaction.CommitCount);
				Assert.Equal(1, connection.Transaction.RollbackCount);
				Assert.Single(scope.Driver.Rows);
			}
			else
			{
				source.Release.TrySetResult();
				Assert.Equal(2, await operation.WaitAsync(Timeout));
				Assert.Equal([17, 23], scope.Driver.Rows.Cast<IDataDictionary<UpdateRow>>().Select(row => row.GetValue<int>(nameof(UpdateRow.Value), 0)));
				Assert.Equal(1, connection.Transaction.CommitCount);
				Assert.Equal(0, connection.Transaction.RollbackCount);
			}

			Assert.Equal(1, connection.BeginCount);
			Assert.Equal(1, connection.Transaction.DisposeCount);
			Assert.Equal(1, connection.DisposeCount);
			Assert.Equal(cancellation.Token, source.Token);
			Assert.Equal(1, source.Disposals);
		}
		finally { source.Release.TrySetResult(); }
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task AccessorPreparation_ReleasesOnlyIndependentSessions(bool ambient, bool filter)
	{
		await using var scope = new Scope();
		await using var root = ambient ? new Transaction() : null;
		var cause = new ApplicationException();
		var rollback = new InvalidOperationException();

		if(!ambient)
			scope.Driver.Rollback = _ => throw rollback;
		if(filter)
			scope.Access.Filters.Add(new FailingFilter(cause));

		var operation = scope.Access.InsertManyAsync(scope.Name, new[] { new Row() }, (ISchema)null, null, async (context, token) =>
		{
			await using var lease = await ((IDataAccessContext)context).Session.AcquireLeaseAsync(cancellation: token);
			return !filter;
		}, CancellationToken.None).AsTask();

		if(ambient && !filter)
			Assert.Equal(0, await operation.WaitAsync(Timeout));
		else if(ambient)
			Assert.Same(cause, await Assert.ThrowsAsync<ApplicationException>(() => operation.WaitAsync(Timeout)));
		else if(filter)
			Assert.Equal(new Exception[] { cause, rollback }, (await Assert.ThrowsAsync<AggregateException>(() => operation.WaitAsync(Timeout))).InnerExceptions);
		else
			Assert.Same(rollback, await Assert.ThrowsAsync<InvalidOperationException>(() => operation.WaitAsync(Timeout)));

		Assert.Empty(scope.Driver.Commands);
		var connection = Assert.Single(scope.Driver.Connections);

		if(ambient)
		{
			Assert.Equal(0, connection.DisposeCount);
			Assert.Equal(0, connection.Transaction.RollbackCount);
			await root.CommitAsync().WaitAsync(Timeout);
			Assert.Equal(1, connection.Transaction.CommitCount);
		}
		else
			Assert.Equal(1, connection.Transaction.RollbackCount);

		Assert.Equal(1, connection.Transaction.DisposeCount);
		Assert.Equal(1, connection.DisposeCount);
	}

	private sealed class FailingFilter(Exception cause) : IDataAccessFilter<DataInsertContextBase>
	{
		public ValueTask OnFilteringAsync(DataInsertContextBase context, CancellationToken cancellation = default) => throw cause;
		public ValueTask OnFilteredAsync(DataInsertContextBase context, CancellationToken cancellation = default) => throw new InvalidOperationException();
	}

	[Fact]
	public async Task AccessorPreparation_DisposedDuringStrictParameterSnapshotRejectsOperation()
	{
		await using var scope = new Scope();
		var metadata = new DataCommand(null, scope.Name, DataCommandMutability.Insert);
		metadata.Parameters.Add("Value", DataType.Int32);
		Mapping.Default.Commands.Add(metadata);

		try
		{
			var cancellation = TestContext.Current.CancellationToken;
			var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var resume = new ManualResetEventSlim();
			var options = new DataExecuteOptions { Strict = true };
			var operation = Task.Run(() => scope.Access.ExecuteAsync(scope.Name, Parameters(), options, cancellation).AsTask(), cancellation);

			try
			{
				await entered.Task.WaitAsync(Timeout, cancellation);
				await scope.Access.DisposeAsync();
			}
			finally { resume.Set(); }

			var failure = await Assert.ThrowsAsync<ObjectDisposedException>(() => operation.WaitAsync(Timeout, cancellation));
			Assert.Equal(scope.Access.GetType().FullName, failure.ObjectName);
			Assert.Empty(scope.Driver.Commands);
			Assert.Empty(scope.Driver.Connections);

			IEnumerable<Parameter> Parameters()
			{
				yield return new Parameter("Value", 1);
				entered.TrySetResult();
				if(!resume.Wait(Timeout, cancellation))
					throw new TimeoutException();
			}
		}
		finally { Mapping.Default.Commands.Remove(metadata.QualifiedName); }
	}

	[Fact]
	public async Task AccessorPreparation_InFlightOperationRetainsItsProvider()
	{
		await using var scope = new Scope();
		var count = await scope.Access.InsertManyAsync(scope.Name, new[] { new Row() }, (ISchema)null, null, async (context, token) =>
		{
			await using var lease = await ((IDataAccessContext)context).Session.AcquireLeaseAsync(cancellation: token);
			await scope.Access.DisposeAsync();
			return false;
		}, CancellationToken.None);

		Assert.Equal(1, count);
		var connection = Assert.Single(scope.Driver.Connections);
		Assert.Equal(1, connection.Transaction.CommitCount);
		Assert.Equal(1, connection.DisposeCount);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task ExecutingFailure_ReleasesIndependentSessionAndPreservesErrors(bool import, bool failRollback)
	{
		await using var scope = new Scope();
		var cause = new ApplicationException();
		var rollback = new InvalidOperationException();
		bool handled = false;
		scope.Provider.Executing += async (_, args, _) =>
		{
			await using var lease = await args.Context.Session.AcquireLeaseAsync();
			throw cause;
		};
		scope.Provider.Error += (_, _, _) => { handled = true; return ValueTask.CompletedTask; };

		if(failRollback)
			scope.Driver.Rollback = _ => throw rollback;

		var input = new Input<Row>([new() { Value = 17 }], -1);
		var error = await Record.ExceptionAsync(() => import ?
			scope.Access.ImportAsync(scope.Name, input, [nameof(Row.Value)], null, CancellationToken.None).AsTask() :
			scope.Access.InsertManyAsync(scope.Name, input, (ISchema)null, null).AsTask());

		if(failRollback)
			Assert.Collection(Assert.IsType<AggregateException>(error).InnerExceptions, item => Assert.Same(cause, item), item => Assert.Same(rollback, item));
		else
			Assert.Same(cause, error);

		Assert.False(handled);
		var connection = Assert.Single(scope.Driver.Connections);
		Assert.Equal(1, connection.Transaction.RollbackCount);
		Assert.Equal(1, connection.Transaction.DisposeCount);
		Assert.Equal(1, connection.DisposeCount);
	}

	[Fact]
	public async Task ExecutingFailure_AmbientSessionRemainsOwnedByRoot()
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		var cause = new ApplicationException();
		scope.Provider.Executing += async (_, args, _) =>
		{
			await using var lease = await args.Context.Session.AcquireLeaseAsync();
			throw cause;
		};

		var input = new Input<Row>([new() { Value = 17 }], -1);
		Assert.Same(cause, await Assert.ThrowsAsync<ApplicationException>(() => scope.Access.InsertManyAsync(scope.Name, input, (ISchema)null, null).AsTask()));
		var connection = Assert.Single(scope.Driver.Connections);
		Assert.Equal(0, connection.Transaction.RollbackCount);
		Assert.Equal(0, connection.DisposeCount);
		await root.RollbackAsync(cause);
		Assert.Equal(1, connection.Transaction.RollbackCount);
		Assert.Equal(1, connection.DisposeCount);
	}

	[Fact]
	public async Task ConcurrentFirstAccessSharesOneSessionWithoutBusinessParameters()
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		var sessions = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() =>
		{
			using var operation = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
			return operation.Session;
		})));

		Assert.All(sessions, session => Assert.Same(sessions[0], session));
		Assert.Empty(root.Context.Parameters);
		Assert.True(root.Context.IsEnlisted);
		await root.CommitAsync();
		Assert.True(sessions[0].IsCompleted);
	}

	[Fact]
	public async Task ClearingBusinessParametersKeepsTheRootSession()
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		using var first = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		root.Context.Parameters.Clear();

		await using var child = new Transaction();
		using var second = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		Assert.Same(first.Session, second.Session);
		await child.CommitAsync();
		await root.CommitAsync();
	}

	[Fact]
	public async Task CopyingBusinessParametersCannotTransferTheSession()
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		using var first = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);

		await TransactionContext.SuppressAsync(async () =>
		{
			await using var independent = new Transaction();
			IDictionary<object, object> parameters = independent.Context.Parameters;
			foreach(var parameter in root.Context.Parameters)
				parameters.Add(parameter);

			using var second = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
			Assert.NotSame(first.Session, second.Session);
			Assert.True(independent.Context.IsEnlisted);
			await independent.RollbackAsync();
			Assert.True(second.Session.IsCompleted);
		});

		Assert.False(first.Session.IsCompletionRequested);
		await root.CommitAsync();
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RootNotificationCanUseTheSameAccessorInANewTransaction(bool commit)
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		var completed = false;
		root.OnCompleted(async status =>
		{
			Assert.Null(Transaction.Current);
			await using var next = new Transaction();
			using var operation = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
			Assert.NotSame(context.Session, operation.Session);

			await using(var lease = await operation.Session.AcquireLeaseAsync())
				Assert.NotNull(lease.Transaction);

			await next.CommitAsync();
			completed = true;
		});

		await (commit ? root.CommitAsync() : root.RollbackAsync());
		Assert.True(completed);
		Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.CommitCount);
	}

	[Fact]
	public async Task CompletedChild_RestoresParentButRejectsCapturedChildContext()
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		await using var child = new Transaction();
		using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		var session = context.Session;
		var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var captured = Task.Run(async () =>
		{
			await ready.Task;
			Assert.Throws<DataException>(() => new DataInsertContext(scope.Access, scope.Name, false, new Row(), null));
			await Assert.ThrowsAsync<DataException>(() => session.AcquireLeaseAsync().AsTask());
		});

		await child.CommitAsync();
		ready.SetResult();
		await captured.WaitAsync(Timeout);
		Assert.Same(root, Transaction.Current);
		using var next = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		Assert.Same(session, next.Session);

		await using(var lease = await session.AcquireLeaseAsync())
			Assert.NotNull(lease.Transaction);

		await root.CommitAsync();
		Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.CommitCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ProviderAsync_SynchronousPreparationFlowsThroughExecution(bool import)
	{
		await using var scope = new Scope();
		var marker = new AsyncLocal<int> { Value = 1 };
		var provider = new PreparingProvider(marker) { Executor = scope.Provider.Executor };
		var rows = new[] { new Row { Value = 17 } };
		scope.Driver.Execute = _ =>
		{
			Assert.Equal(2, marker.Value);
			return Task.CompletedTask;
		};

		if(import)
		{
			using var context = new DataImportContext(scope.Access, scope.Name, rows, [nameof(Row.Value)]);
			await provider.ImportAsync(context, TestContext.Current.CancellationToken);
		}
		else
		{
			using var context = new DataInsertContext(scope.Access, scope.Name, true, rows, null);
			await provider.ExecuteAsync(context, TestContext.Current.CancellationToken);
		}

		Assert.Single(scope.Driver.Commands);
		Assert.Equal(1, marker.Value);
	}

	private sealed class PreparingProvider(AsyncLocal<int> marker) : DataProvider("Preparation", [])
	{
		protected override ValueTask OnExecutingAsync(IDataAccessContext context, CancellationToken cancellation)
		{
			marker.Value = 2;
			return base.OnExecutingAsync(context, cancellation);
		}
	}

	[Fact]
	public async Task ProviderAsync_FailureAwaitsRollbackAndErrorNotifications()
	{
		await using var scope = new Scope();
		using var cancellation = new CancellationTokenSource();
		var failure = new InvalidOperationException();
		var rollback = new Gate();
		var driverError = new Gate();
		var observerError = new Gate();
		var calls = new List<string>();
		var source = new Input<Row>([new() { Value = 17 }], -1);
		scope.Driver.Execute = _ => throw failure;
		scope.Driver.Rollback = async token =>
		{
			Assert.Equal(CancellationToken.None, token);
			calls.Add("rollback");
			await rollback.WaitAsync(token);
		};
		scope.Driver.Error = async (_, error, token) =>
		{
			Assert.Same(failure, error);
			Assert.Equal(CancellationToken.None, token);
			calls.Add("driver-error");
			await driverError.WaitAsync(token);
			return error;
		};
		scope.Provider.Error += async (_, args, token) =>
		{
			Assert.Same(failure, args.Exception);
			Assert.Equal(CancellationToken.None, token);
			calls.Add("observer-error");
			await observerError.WaitAsync(token);
		};
		scope.Provider.Executed += (_, _, _) => throw new Xunit.Sdk.XunitException("Failed execution must not publish completion.");
		var operation = scope.Access.InsertManyAsync(scope.Name, source, (ISchema)null, null, cancellation.Token).AsTask();

		try
		{
			await rollback.Entered.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			Assert.Equal(["rollback"], calls);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
			rollback.Release.TrySetResult();
			await driverError.Entered.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			Assert.Equal(["rollback", "driver-error"], calls);
			driverError.Release.TrySetResult();
			await observerError.Entered.Task.WaitAsync(Timeout);
			Assert.False(operation.IsCompleted);
			observerError.Release.TrySetResult();
			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => operation.WaitAsync(Timeout)));
			Assert.Equal(["rollback", "driver-error", "observer-error"], calls);
			Assert.Equal(1, source.Disposals);
		}
		finally
		{
			rollback.Release.TrySetResult();
			driverError.Release.TrySetResult();
			observerError.Release.TrySetResult();
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ImportAsync_ErrorNotificationPreservesProviderAggregate(bool rethrow)
	{
		await using var scope = new Scope();
		var cause = new AggregateException(new ProviderException());
		var notification = new InvalidOperationException();
		Exception reported = null;
		scope.Driver.Execute = _ => throw cause;
		scope.Provider.Error += (_, args, _) =>
		{
			reported = args.Exception;
			throw rethrow ? reported : notification;
		};

		var source = new Input<Row>([new() { Value = 17 }], -1);
		var operation = scope.Access.ImportAsync(scope.Name, source, [nameof(Row.Value)], null, CancellationToken.None).AsTask();
		var failure = await Assert.ThrowsAsync<AggregateException>(() => operation.WaitAsync(Timeout));
		Assert.Same(cause, reported);

		if(rethrow)
			Assert.Same(cause, failure);
		else
			Assert.Equal(new Exception[] { cause, notification }, failure.InnerExceptions);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ProviderAsync_ErrorNotificationCanReplaceOrHandleException(bool handled)
	{
		await using var scope = new Scope();
		var original = new ProviderException();
		var replacement = new DataAccessException(scope.Driver.Name, 17, original);
		scope.Driver.Execute = _ => throw original;
		scope.Access.Error += (_, args, _) =>
		{
			Assert.Same(original, args.Exception);
			args.Exception = replacement;
			return ValueTask.CompletedTask;
		};
		scope.Provider.Error += (_, args, _) =>
		{
			Assert.Same(replacement, args.Exception);
			args.ExceptionHandled = handled;
			return ValueTask.CompletedTask;
		};

		var operation = scope.Access.InsertManyAsync(scope.Name, new[] { new Row() }, (ISchema)null, null, CancellationToken.None).AsTask();
		if(handled)
			Assert.Equal(0, await operation.WaitAsync(Timeout));
		else
			Assert.Same(replacement, await Assert.ThrowsAsync<DataAccessException>(() => operation.WaitAsync(Timeout)));

		Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.RollbackCount);
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(true, true)]
	[InlineData(false, true)]
	public async Task ProviderAsync_DriverMappingPreservesBothFailures(bool import, bool rethrow)
	{
		await using var scope = new Scope();
		var cause = new AggregateException(new ProviderException());
		var mapping = new InvalidOperationException();
		scope.Driver.Execute = _ => throw cause;
		scope.Driver.Error = (_, error, _) => throw (rethrow ? error : mapping);
		var input = new Input<Row>([new() { Value = 17 }], -1);
		var failure = await Assert.ThrowsAsync<AggregateException>(() => import ?
			scope.Access.ImportAsync(scope.Name, input, [nameof(Row.Value)], null, CancellationToken.None).AsTask() :
			scope.Access.InsertManyAsync(scope.Name, input, (ISchema)null, null).AsTask());

		if(rethrow)
			Assert.Same(cause, failure);
		else
			Assert.Equal(new Exception[] { cause, mapping }, failure.InnerExceptions);

		Assert.Equal(1, Assert.Single(scope.Driver.Connections).Transaction.RollbackCount);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ProviderAsync_ExecutionAndRollbackFailuresPreserveBothCauses(bool import)
	{
		await using var scope = new Scope();
		var execution = new InvalidOperationException();
		var rollback = new InvalidOperationException();
		scope.Driver.Execute = _ => throw execution;
		scope.Driver.Rollback = _ => throw rollback;
		var source = new Input<Row>([new() { Value = 17 }], -1);
		var failure = await Assert.ThrowsAsync<AggregateException>(() => import ?
			scope.Access.ImportAsync(scope.Name, source, [nameof(Row.Value)], null, CancellationToken.None).AsTask() :
			scope.Access.InsertManyAsync(scope.Name, source, (ISchema)null, null).AsTask());
		Assert.Collection(failure.InnerExceptions,
			error => Assert.Same(execution, error),
			error => Assert.Same(rollback, error));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ProviderAsync_CommitFailureCannotBeSuppressedOrRolledBack(bool mappingFailure)
	{
		await using var scope = new Scope();
		var commit = new CommitException();
		var mapping = new InvalidOperationException();
		DataSession session = null;
		scope.Provider.Executing += (_, args, _) =>
		{
			session = args.Context.Session;
			return ValueTask.CompletedTask;
		};
		scope.Driver.Commit = _ => throw commit;
		scope.Driver.Error = (context, error, token) =>
		{
			Assert.Null(context);
			Assert.Same(commit, error);
			Assert.False(token.CanBeCanceled);
			return mappingFailure ? throw mapping : ValueTask.FromResult<Exception>(null);
		};

		var source = new Input<Row>([new() { Value = 17 }], -1);
		var operation = scope.Access.InsertManyAsync(scope.Name, source, (ISchema)null, null).AsTask();

		Assert.Same(commit, await Assert.ThrowsAsync<CommitException>(() => operation.WaitAsync(Timeout)));
		Assert.Equal(Transactions.TransactionStatus.Undetermined, session.Completion.Status);
		Assert.Same(commit, session.Completion.Exception);

		var connection = Assert.Single(scope.Driver.Connections);
		Assert.Equal(1, connection.Transaction.CommitCount);
		Assert.Equal(0, connection.Transaction.RollbackCount);
		Assert.Equal(1, connection.Transaction.DisposeCount);
		Assert.Equal(1, connection.DisposeCount);
	}

	private sealed class CommitException : System.Data.Common.DbException;

	[Fact]
	public async Task ProviderAsync_CompletionFailureDoesNotRollBackCommittedData()
	{
		await using var scope = new Scope();
		var failure = new InvalidOperationException();
		var errorNotified = false;
		scope.Provider.Error += (_, _, _) => { errorNotified = true; return ValueTask.CompletedTask; };
		scope.Provider.Executed += (_, _, _) => throw failure;
		var source = new Input<Row>([new() { Value = 17 }], -1);
		var operation = scope.Access.InsertManyAsync(scope.Name, source, (ISchema)null, null, CancellationToken.None).AsTask();
		Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => operation.WaitAsync(Timeout)));
		var connection = Assert.Single(scope.Driver.Connections);
		Assert.Equal(1, connection.Transaction.CommitCount);
		Assert.Equal(0, connection.Transaction.RollbackCount);
		Assert.Equal(1, connection.DisposeCount);
		Assert.False(errorNotified);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SelectAsync_MaterializesSharedChildrenWithCancellationBetweenRows(bool cancel)
	{
		await using var scope = new Scope();
		await using var root = new Transaction();
		using var cancellation = new CancellationTokenSource();
		scope.Driver.Features.Set<Features.IConnectionSharingFeature>(new SharedConnectionFeature());
		var child = new DataEntity(null, $"Child{Guid.NewGuid():N}");
		child.Properties.Simplex(nameof(Parent.Value), DataType.Int32, false);
		Mapping.Default.Entities.Add(child);

		try
		{
			scope.Entity.Properties.Complex(nameof(Parent.Children), child.Name, false, DataAssociationMultiplicity.Many);
			var schema = new SchemaParser(Mapping.Default).Parse(scope.Name, "Value,Children{Value}", typeof(Parent));
			using var context = new DataSelectContext(scope.Access, scope.Name, typeof(Parent), null, null, schema, null, null);
			await using var session = context.Session;
			var statement = new SelectStatement(scope.Entity);
			statement.Slaves.Add(new SelectStatement(child, nameof(Parent.Children)));
			await new DataSelectExecutor().ExecuteAsync(context, statement, CancellationToken.None);
			var result = Assert.IsAssignableFrom<IAsyncEnumerable<Parent>>(context.Result);
			await using var iterator = result.GetAsyncEnumerator(cancellation.Token);
			var reads = 0;
			scope.Driver.Read = async token =>
			{
				Assert.Equal(cancellation.Token, token);
				if(++reads == 3)
				{
					await Task.Yield();
					await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync().WaitAsync(Timeout));

					if(cancel)
						cancellation.Cancel();
				}

				// 从属命令开始前，先读完只有一行的主结果。
				return reads == 1 || reads is >= 3 and <= 6;
			};

			if(cancel)
			{
				var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => iterator.MoveNextAsync().AsTask().WaitAsync(Timeout));
				Assert.Equal(cancellation.Token, error.CancellationToken);
				Assert.Equal(3, reads);
			}
			else
			{
				Assert.True(await iterator.MoveNextAsync());
				Assert.Equal(4, iterator.Current.Children.Count);
				Assert.All(iterator.Current.Children, item => Assert.Equal(1, item.Value));
				Assert.Equal(7, reads);
				await Assert.ThrowsAsync<InvalidOperationException>(() => root.CommitAsync());
				Assert.False(await iterator.MoveNextAsync());
			}

			Assert.Single(scope.Driver.Connections);
			Assert.Equal(2, scope.Driver.Commands.Length);
			Assert.All(scope.Driver.Commands, command =>
			{
				Assert.Equal(1, command.Reader.DisposeCount);
				Assert.Equal(1, command.DisposeCount);
			});

			Assert.False(root.Context.IsCompletionRequested);
			await root.RollbackAsync().WaitAsync(Timeout);
		}
		finally { Mapping.Default.Entities.Remove(child.Name); }
	}

	private sealed class SharedConnectionFeature : Features.ConnectionSharingFeature
	{
		public override bool CanShare(IDataSource source) => true;
	}

	[Fact]
	public async Task SelectAsync_AssociatedReadFailureDisposesBothReadersAndCommands()
	{
		await using var scope = new Scope();
		var child = new DataEntity(null, $"Child{Guid.NewGuid():N}");
		child.Properties.Simplex(nameof(Parent.Value), DataType.Int32, false);
		Mapping.Default.Entities.Add(child);
		scope.Entity.Properties.Complex(nameof(Parent.Children), child.Name, false, DataAssociationMultiplicity.Many);
		var failure = new InvalidOperationException();
		var entered = new Gate();
		var reads = 0;
		scope.Driver.Read = async token =>
		{
			if(Interlocked.Increment(ref reads) == 1)
				return true;
			await entered.WaitAsync(token);
			throw failure;
		};

		try
		{
			var schema = new SchemaParser(Mapping.Default).Parse(scope.Name, "Value,Children{Value}", typeof(Parent));
			using var context = new DataSelectContext(scope.Access, scope.Name, typeof(Parent), null, null, schema, null, null);
			await using var session = context.Session;
			var statement = new SelectStatement(scope.Entity);
			statement.Slaves.Add(new SelectStatement(child, nameof(Parent.Children)));
			await new DataSelectExecutor().ExecuteAsync(context, statement, CancellationToken.None);
			var result = Assert.IsAssignableFrom<IAsyncEnumerable<Parent>>(context.Result);
			await using var iterator = result.GetAsyncEnumerator();
			var operation = iterator.MoveNextAsync().AsTask();

			try
			{
				await entered.Entered.Task.WaitAsync(Timeout);
				Assert.False(operation.IsCompleted);
				Assert.Equal(2, scope.Driver.Commands.Length);
				Assert.All(scope.Driver.Commands, command => Assert.Equal(0, command.Reader.DisposeCount));
			}
			finally { entered.Release.TrySetResult(); }

			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => operation.WaitAsync(Timeout)));
			Assert.All(scope.Driver.Commands, command =>
			{
				Assert.Equal(1, command.Reader.DisposeCount);
				Assert.Equal(1, command.DisposeCount);
			});
		}
		finally
		{
			entered.Release.TrySetResult();
			Mapping.Default.Entities.Remove(child.Name);
		}
	}

	public sealed class Parent
	{
		public int Value { get; set; }
		public List<Parent> Children { get; set; }
	}

	private sealed class Scope : IAsyncDisposable
	{
		public Scope(Func<CancellationToken, Task> open = null)
		{
			this.Driver = new Driver(open);
			this.Entity = new DataEntity(null, $"Engine{Guid.NewGuid():N}");
			this.Entity.Properties.Simplex(nameof(Row.Value), DataType.Int32, false);
			Mapping.Default.Entities.Add(this.Entity);
			this.Access = new DataAccessor("Engine");
			this.Provider = (DataProvider)this.Access.Provider;
			this.Provider.Multiplexer = new Multiplexer(new DataConnectorTest.DataSourceMocker(this.Driver));
			this.Provider.Executor = new Executor(this.Driver);
		}
		public string Name => this.Entity.Name;
		public DataEntity Entity { get; }
		public DataAccessor Access { get; }
		public DataProvider Provider { get; }
		public Driver Driver { get; }
		public async ValueTask DisposeAsync()
		{
			try
			{
				await this.Access.DisposeAsync();
			}
			finally
			{
				Mapping.Default.Entities.Remove(this.Entity.Name);
			}
		}
	}

	private sealed class Multiplexer(IDataSource source) : IDataMultiplexer
	{
		public IDataSourceProvider Provider => throw new NotSupportedException();
		public IDataSourceSelector Selector => throw new NotSupportedException();
		public IDataSource GetSource(IDataAccessContextBase context) => source;
	}

	private sealed class Driver(Func<CancellationToken, Task> open = null) : DataConnectorTest.DataDriverMocker(open)
	{
		public List<object> Rows { get; } = [];
		public List<object> ImportTargets { get; } = [];
		public Exception BuilderFailure { get; set; }
		public Exception CommandCreationFailure { get; set; }
		public Action StatementDispose { get; set; }
		public Action<IDataAccessContext, IList, CancellationToken> Batch { get; set; }
		public CancellationToken ErrorToken { get; private set; }
		public Func<IDataAccessContext, Exception, CancellationToken, ValueTask<Exception>> Error { get; set; }
		public override IStatementBuilder Builder => this.BuilderFailure is { } error ? throw error : new Builder(this);
		public override System.Data.Common.DbCommand CreateCommand(IDataAccessContextBase context, IStatementBase statement) =>
			this.CommandCreationFailure is { } error ? throw error : base.CreateCommand(context, statement);
		protected override IDataImporter CreateImporter() => new Importer();
		public override ValueTask<Exception> OnErrorAsync(IDataAccessContext context, Exception exception, CancellationToken cancellation = default)
		{
			this.ErrorToken = cancellation;
			return this.Error == null ? ValueTask.FromResult(exception) : this.Error(context, exception, cancellation);
		}
	}

	private sealed class Builder(Driver driver) : IStatementBuilder
	{
		public async IAsyncEnumerable<IStatementBase> BuildAsync(IDataAccessContext context, [EnumeratorCancellation] CancellationToken cancellation = default)
		{
			cancellation.ThrowIfCancellationRequested();
			if(context is DataExecuteContext execution)
			{
				try
				{
					yield return new ExecutionStatement(execution.Command);
				}
				finally
				{
					driver.StatementDispose?.Invoke();
				}

				yield break;
			}

			var batch = context is DataUpdateContext update ? new object[] { update.Data } : Assert.IsAssignableFrom<IList>(((IDataMutateContextBase)context).Data);
			driver.Batch?.Invoke(context, batch, cancellation);
			driver.Rows.AddRange(batch.Cast<object>());

			try
			{
				yield return new Statement();
				await Task.CompletedTask;
			}
			finally { driver.StatementDispose?.Invoke(); }
		}
	}

	private sealed class Statement : StatementBase { }

	private sealed class Executor(Driver driver) : IDataExecutor
	{
		public async ValueTask ExecuteAsync(IDataAccessContext context, IStatementBase statement, CancellationToken cancellation = default)
		{
			if(statement is ExecutionStatement execution)
			{
				await new DataExecuteExecutor().ExecuteAsync(context, execution, cancellation);
				return;
			}

			await using var command = context.Session.Build(context, statement);
			await command.ExecuteNonQueryAsync(cancellation);
			var count = context is DataUpdateContext ? 1 : ((IList)((IDataMutateContextBase)context).Data).Count;

			if(context is DataInsertContext insertion)
				insertion.Count += count;
			else if(context is DataUpsertContext upsertion)
				upsertion.Count += count;
			else if(context is DataUpdateContext update)
				update.Count += count;
			Assert.Single(driver.Connections);
		}
	}

	private sealed class Importer : DataImporterBase, IDataImporter
	{
		public int Calls { get; private set; }

		ValueTask IDataImporter.ImportAsync(DataImportContext context, CancellationToken cancellation)
		{
			this.Calls++;
			return base.ImportAsync(context, cancellation);
		}

		protected override async ValueTask OnImportAsync(DataImportContext context, MemberCollection members, CancellationToken cancellation = default)
		{
			var driver = Assert.IsType<Driver>(context.Source.Driver);
			await using var command = context.Session.Build(context, new Statement());
			await command.ExecuteNonQueryAsync(cancellation);
			var member = Assert.Single(members);

			await foreach(var row in GetRecordsAsync(context).WithCancellation(cancellation))
			{
				var result = await member.GetValueAsync(row, cancellation);
				Assert.IsType(context.ModelType, result.Target);
				driver.ImportTargets.Add(result.Target);
				driver.Rows.Add(result.Value);
				context.Count++;
			}
		}
	}

	private sealed class Gate
	{
		public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public async ValueTask WaitAsync(CancellationToken cancellation)
		{
			this.Entered.TrySetResult();
			await this.Release.Task.WaitAsync(cancellation);
		}
	}

	private sealed class Input<T>(T[] items, int pause) : IAsyncEnumerable<T>
	{
		public TaskCompletionSource Paused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public int Enumerations { get; private set; }
		public int Disposals { get; private set; }
		public CancellationToken Token { get; private set; }
		public async IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellation = default)
		{
			this.Enumerations++;
			this.Token = cancellation;

			try
			{
				for(var index = 0; index < items.Length; index++)
				{
					if(index == pause)
					{
						this.Paused.TrySetResult();
						await this.Release.Task.WaitAsync(cancellation);
					}

					cancellation.ThrowIfCancellationRequested();
					yield return items[index];
				}
			}
			finally { this.Disposals++; }
		}
	}
}
