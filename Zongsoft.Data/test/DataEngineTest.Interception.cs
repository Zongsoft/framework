using System;
using System.Linq;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.Tests;

partial class DataEngineTest
{
	[Fact]
	public async Task Interception_OrderAndSnapshotAsync()
	{
		await using var scope = new Scope();
		var calls = new List<string>();
		var global = new Interceptor("global", calls);
		var local = new Interceptor("local", calls);
		var next = new Interceptor("next", calls);
		var access = scope.Access;
		var items = access.Interceptors;
		var command = new DataCommand(null, scope.Name);
		Mapping.Default.Commands.Add(command);

		try
		{
			Assert.True(DataEnvironment.Interceptors.Add(global));
			Assert.True(items.Add(local));
			Assert.False(items.Add(local));
			Assert.True(items.Add(global));
			Assert.Equal(2, items.Count);

			global.Executing = context =>
			{
				context.Parameters.SetValue("stamp", 42);
				context.OnReady(ready => calls.Add(ready.Command.CommandText));
			};

			local.Executing = context =>
			{
				Assert.Equal(42, context.Parameters.GetValue("stamp"));

				context.Command.CommandText = "final";

				items.Clear();
				items.Add(next);
			};

			scope.Driver.Execute = _ =>
			{
				calls.Add("driver");
				return Task.CompletedTask;
			};

			var result = access.ExecuteAsync<int>(scope.Name);

			Assert.Empty(calls);

			await foreach(var item in result)
				Assert.Equal(1, item);

			Assert.Equal(["global.enter", "local.enter", "global.ready", "final", "local.ready", "driver",
				"global.fetch", "local.fetch", "local.fetched", "global.fetched", "local.exit", "global.exit"], calls);
			Assert.Same(local.Current, global.Current);
			Assert.Same(access, local.Current.Context.DataAccess);
			Assert.Equal(scope.Driver.Name, local.Current.Driver);
			Assert.Null(local.Current.Reader);

			Assert.Throws<InvalidOperationException>(() => local.Current.OnReady(_ => { }));
			Assert.Throws<ArgumentNullException>("callback", () => local.Current.OnReady(null));

			calls.Clear();
			global.Executing = null;

			var scalar = await access.ExecuteScalarAsync(scope.Name, CancellationToken.None);

			Assert.Equal(1, scalar);
			Assert.Same(scalar, Assert.IsType<DataExecuteContext>(next.Current.Context).Result);
			Assert.NotSame(local.Current, next.Current);
			Assert.Equal(["global.enter", "next.enter", "global.ready", "next.ready", "driver", "next.exit", "global.exit"], calls);
			Assert.Null(next.Current.Statistics.RecordsAffected);
			Assert.Null(next.Current.Statistics.RecordsRead);
		}
		finally
		{
			DataEnvironment.Interceptors.Remove(global);
			Mapping.Default.Commands.Remove(scope.Name);
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public async Task Interception_ReadingAsync(bool stop, bool empty)
	{
		await using var scope = new Scope();
		var calls = new List<string>();
		var observer = new Interceptor("local", calls);
		scope.Access.Interceptors.Add(observer);
		Mapping.Default.Commands.Add(new DataCommand(null, scope.Name));

		try
		{
			var reads = 0;
			scope.Driver.Read = _ => Task.FromResult(!empty && ++reads <= 2);
			await using var iterator = scope.Access.ExecuteAsync<int>(scope.Name).GetAsyncEnumerator();

			Assert.Equal(!empty, await iterator.MoveNextAsync());

			if(!empty)
			{
				var snapshot = observer.Current.Statistics;

				await Task.Delay(20);

				Assert.Equal(snapshot.Duration.Elapsed, observer.Current.Statistics.Duration.Elapsed);
				Assert.Equal(1, snapshot.RecordsRead);

				if(!stop)
				{
					Assert.True(await iterator.MoveNextAsync());
					Assert.False(await iterator.MoveNextAsync());
				}
			}

			await iterator.DisposeAsync();
			var statistics = observer.Current.Statistics;

			Assert.Equal(["local.enter", "local.ready", "local.fetch", "local.fetched", "local.exit"], calls);
			Assert.Equal(empty ? 0 : stop ? 1 : 2, statistics.RecordsRead);
			Assert.Equal(!stop, statistics.IsExhausted);
			Assert.Null(statistics.RecordsAffected);
			Assert.Equal(statistics.Duration.Execution + statistics.Duration.Fetching, statistics.Duration.Elapsed);

			Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
			Assert.Equal(1, scope.Driver.Commands[0].Reader.DisposeCount);
		}
		finally { Mapping.Default.Commands.Remove(scope.Name); }
	}

	[Theory]
	[InlineData("enter")]
	[InlineData("ready")]
	[InlineData("fetch")]
	[InlineData("fetched")]
	[InlineData("exit")]
	public async Task Interception_FailureAsync(string stage)
	{
		await using var scope = new Scope();
		var calls = new List<string>();
		var failure = new ProviderException();
		var first = new Interceptor("a", calls);
		var second = new Interceptor("b", calls) { Failure = failure, Stage = stage };
		var last = new Interceptor("c", calls);
		scope.Access.Interceptors.Add(first);
		scope.Access.Interceptors.Add(second);
		scope.Access.Interceptors.Add(last);
		Mapping.Default.Commands.Add(new DataCommand(null, scope.Name));

		try
		{
			scope.Driver.Error = (_, _, _) => throw new InvalidOperationException();

			var error = await Record.ExceptionAsync(async () =>
			{
				await foreach(var item in scope.Access.ExecuteAsync<int>(scope.Name))
					Assert.Equal(1, item);
			});

			Assert.Same(failure, error);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);

			if(stage == "enter")
				Assert.Equal(["a.enter", "b.enter", "a.error"], calls);
			else if(stage == "exit")
				Assert.Equal(["c.exit", "b.exit", "a.exit"], calls.TakeLast(3));
			else
				Assert.Equal(["c.error", "b.error", "a.error"], calls.TakeLast(3));

			if(stage == "fetched")
				Assert.Contains("a.fetched", calls);

			if(stage == "fetch")
				Assert.DoesNotContain("c.fetch", calls);

			if(stage is "enter" or "ready")
				Assert.Null(scope.Driver.Commands[0].Reader);
			else
				Assert.Equal(1, scope.Driver.Commands[0].Reader.DisposeCount);
		}
		finally { Mapping.Default.Commands.Remove(scope.Name); }
	}

	[Fact]
	public async Task Interception_KeepPrimaryAndNotificationErrorsAsync()
	{
		await using var scope = new Scope();
		var calls = new List<string>();
		var original = new ProviderException();
		var one = new ApplicationException();
		var two = new InvalidOperationException();
		var first = new Interceptor("a", calls) { Stage = "error", Failure = one };
		var second = new Interceptor("b", calls) { Stage = "error", Failure = two };
		scope.Access.Interceptors.Add(first);
		scope.Access.Interceptors.Add(second);
		Mapping.Default.Commands.Add(new DataCommand(null, scope.Name));

		try
		{
			scope.Driver.Read = _ => throw original;

			var error = await Assert.ThrowsAsync<AggregateException>(async () =>
			{
				await foreach(var item in scope.Access.ExecuteAsync<int>(scope.Name))
					Assert.Fail();
			});

			Assert.Equal([original, two, one], error.InnerExceptions);
			Assert.Same(original, first.Current.Exception);
			Assert.Equal(["b.error", "a.error"], calls.TakeLast(2));
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
		}
		finally { Mapping.Default.Commands.Remove(scope.Name); }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Interception_PagedQueryAsync(bool separate)
	{
		await using var scope = new Scope();
		var calls = new List<string>();
		var observer = new Interceptor("local", calls);
		scope.Access.Interceptors.Add(observer);
		await using var root = new Transaction();
		var paging = Paging.Page(1, 20);
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, paging, null);
		await using var session = context.Session;
		var rows = 0;
		var sets = 0;
		var statement = new SelectStatement(scope.Entity);

		if(separate)
			statement.Paging = paging.ToLimited();
		else
		{
			scope.Driver.Read = _ => Task.FromResult(++rows <= 3);
			scope.Driver.NextResult = _ => Task.FromResult(++sets == 1);
		}

		await new DataSelectExecutor().ExecuteAsync(context, statement, TestContext.Current.CancellationToken);
		var result = Assert.IsAssignableFrom<IAsyncEnumerable<int>>(context.Result);
		Assert.IsAssignableFrom<IPageable>(result).Paginated += async (_, _, token) =>
		{
			Assert.Equal("local.fetch", calls.Last());

			await using var command = session.Build(null, null);
			await command.ExecuteNonQueryAsync(token);
		};

		var values = await result.ToArrayAsync();

		Assert.Equal(separate ? 1 : 2, values.Length);
		Assert.Equal(1, paging.Total);
		Assert.Equal(values.Length, observer.Current.Statistics.RecordsRead);
		Assert.True(observer.Current.Statistics.IsExhausted);
		Assert.Same(context, observer.Current.Context);
		Assert.Equal(["local.enter", "local.ready", "local.fetch", "local.fetched", "local.exit"], calls.TakeLast(5));
		Assert.Equal(separate ? 8 : 5, calls.Count);

		await root.CommitAsync();
	}

	[Fact]
	public async Task ReaderUsesSourceConverterWithoutAdvancingAsync()
	{
		await using var scope = new Scope();
		scope.Driver.Features.Set<Func<DbColumn, Field>>(column => column.ToField(DataType.UInt32));

		using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		await using var session = context.Session;
		await using var command = session.Build(context, new Statement());
		var cancellation = TestContext.Current.CancellationToken;
		await using var reader = await command.ExecuteReaderAsync(cancellation);

		var fields = await reader.GetFieldsAsync(cancellation);
		var supplied = await reader.GetFieldsAsync(column => column.ToField(DataType.Int64), cancellation);
		var fallback = await reader.GetFieldsAsync(_ => null, cancellation);

		Assert.Equal(DataType.UInt32, Assert.Single(fields).Type);
		Assert.Equal("Value", fields[0].Name);

		Assert.Equal(DataType.Int64, Assert.Single(supplied).Type);
		Assert.Equal(DataType.Int32, Assert.Single(fallback).Type);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await reader.GetFieldsAsync(new CancellationToken(true)));

		Assert.True(await reader.ReadAsync(cancellation));
		Assert.False(await reader.ReadAsync(cancellation));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task Interception_SchemaFailureAsync(bool independent, bool table)
	{
		await using var scope = new Scope();
		var calls = new List<string>();
		var observer = new Interceptor("local", calls);
		scope.Access.Interceptors.Add(observer);

		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, null, null);
		await using var session = context.Session;
		var cancellation = TestContext.Current.CancellationToken;

		if(independent)
			await session.CommitAsync(cancellation);

		await using var command = session.Build(context, new SelectStatement(scope.Entity));
		Exception error;

		await using(var reader = await command.ExecuteReaderAsync(cancellation))
		{
			if(table)
			{
				var failure = new ProviderException();
				scope.Driver.ReadSchema = _ => Task.FromException(failure);

				error = await Assert.ThrowsAsync<ProviderException>(() => reader.GetSchemaTableAsync(cancellation));

				Assert.Same(failure, error);
			}
			else
				error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.GetColumnSchemaAsync(new CancellationToken(true)));
		}

		Assert.Same(error, observer.Current.Exception);
		Assert.Equal(["local.enter", "local.ready", "local.error"], calls);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task Interception_FieldFailureAsync(bool independent, bool cancel)
	{
		await using var scope = new Scope();
		var calls = new List<string>();
		var observer = new Interceptor("local", calls);
		scope.Access.Interceptors.Add(observer);
		using var context = new DataSelectContext(scope.Access, scope.Name, typeof(int), null, null, null, null, null);
		await using var session = context.Session;
		var cancellation = TestContext.Current.CancellationToken;

		if(independent)
			await session.CommitAsync(cancellation);

		await using var command = session.Build(context, new SelectStatement(scope.Entity));
		Exception error;

		await using(var reader = await command.ExecuteReaderAsync(cancellation))
		{
			Assert.True(await reader.ReadAsync(cancellation));

			if(cancel)
			{
				scope.Driver.ReadField = token => Task.FromCanceled<bool>(token);
				error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.IsDBNullAsync(0, new CancellationToken(true)));
			}
			else
			{
				scope.Driver.ReadField = _ => Task.FromException<bool>(new FormatException());
				error = await Assert.ThrowsAsync<FormatException>(() => reader.GetFieldValueAsync<bool>(0, cancellation));
			}
		}

		Assert.Same(error, observer.Current.Exception);
		Assert.Equal(["local.enter", "local.ready", "local.error"], calls);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Interception_MultipleResultsAsync(bool complete)
	{
		await using var scope = new Scope();
		var observer = new Interceptor("local", []);
		scope.Access.Interceptors.Add(observer);
		using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		await using var session = context.Session;
		await using var command = session.Build(context, new Statement());
		var cancellation = TestContext.Current.CancellationToken;
		var rows = 0;
		var results = 0;
		scope.Driver.Read = _ => Task.FromResult(++rows is 1 or 3 or 4);
		scope.Driver.NextResult = _ => Task.FromResult(++results == 1);

		await using(var reader = await command.ExecuteReaderAsync(cancellation))
		{
			Assert.True(await reader.ReadAsync(cancellation));
			Assert.False(await reader.ReadAsync(cancellation));
			Assert.True(observer.Current.Statistics.IsExhausted);

			Assert.True(await reader.NextResultAsync(cancellation));
			Assert.False(observer.Current.Statistics.IsExhausted);
			Assert.True(await reader.ReadAsync(cancellation));

			if(complete)
			{
				Assert.True(await reader.ReadAsync(cancellation));
				Assert.False(await reader.ReadAsync(cancellation));
				Assert.False(await reader.NextResultAsync(cancellation));
			}
		}

		Assert.Equal(complete, observer.Current.Statistics.IsExhausted);
		Assert.Equal(complete ? 3 : 2, observer.Current.Statistics.RecordsRead);
	}

	[Fact]
	public async Task Interception_DirectCommandsAsync()
	{
		await using var scope = new Scope();
		var calls = new List<string>();
		var observer = new Interceptor("local", calls);
		scope.Access.Interceptors.Add(observer);
		using var context = new DataInsertContext(scope.Access, scope.Name, false, new Row(), null);
		await using var session = context.Session;
		await using var command = session.Build(context, new Statement());
		var cancellation = TestContext.Current.CancellationToken;

		Assert.Equal(1, await command.ExecuteNonQueryAsync(cancellation));

		var first = observer.Current;

		Assert.Equal(1, first.Statistics.RecordsAffected);
		Assert.Null(first.Statistics.RecordsRead);
		Assert.Equal(["local.enter", "local.ready", "local.exit"], calls);

		calls.Clear();

		await using(var reader = await command.ExecuteReaderAsync(cancellation))
		{
			Assert.True(await reader.ReadAsync(cancellation));
			Assert.DoesNotContain("local.exit", calls);
		}

		Assert.Equal(["local.enter", "local.ready", "local.exit"], calls);
		Assert.Same(first.Context, observer.Current.Context);
		Assert.NotSame(first, observer.Current);
		Assert.Equal(1, observer.Current.Statistics.RecordsRead);

		calls.Clear();
		var failure = new ProviderException();
		scope.Driver.Execute = _ => throw failure;

		var error = await Assert.ThrowsAsync<ProviderException>(() => command.ExecuteScalarAsync(cancellation));

		Assert.Same(failure, error);
		Assert.Same(failure, observer.Current.Exception);
		Assert.Equal(["local.enter", "local.ready", "local.error"], calls);
	}

	[Theory]
	[InlineData("enter")]
	[InlineData("ready")]
	[InlineData("exit")]
	public async Task Interception_MutationKeepsCallbackErrorAsync(string stage)
	{
		await using var scope = new Scope();
		var failure = new ProviderException();
		var observer = new Interceptor("local", []) { Stage = stage, Failure = failure };
		scope.Access.Interceptors.Add(observer);
		scope.Driver.Error = (_, _, _) => throw new InvalidOperationException();

		var error = await Assert.ThrowsAsync<ProviderException>(() =>
			scope.Access.InsertManyAsync(scope.Name, new[] { new Row() }, (ISchema)null, null).AsTask());

		Assert.Same(failure, error);
		Assert.Equal(1, Assert.Single(scope.Driver.Commands).DisposeCount);
	}

	[Fact]
	public async Task Interception_WriteAndBufferedResultsAsync()
	{
		await using var scope = new Scope();
		var calls = new List<string>();
		var observer = new Interceptor("local", calls);
		scope.Access.Interceptors.Add(observer);
		Mapping.Default.Commands.Add(new DataCommand(null, scope.Name, DataCommandMutability.Update));

		try
		{
			var affected = await scope.Access.ExecuteAsync(scope.Name, CancellationToken.None);

			Assert.Equal(1, affected);
			Assert.Equal(affected, observer.Current.Statistics.RecordsAffected);
			Assert.Equal(["local.enter", "local.ready", "local.exit"], calls);

			calls.Clear();
			var result = 0;
			var reads = 0;
			scope.Driver.NextResult = _ => Task.FromResult(++result == 1);
			scope.Driver.Read = _ => Task.FromResult(++reads is 1 or 3);

			var rows = scope.Access.ExecuteAsync<int>(scope.Name);

			await foreach(var row in rows)
			{
				Assert.Equal(1, row);
				Assert.Equal("local.exit", calls.Last());
			}

			Assert.Equal(4, reads);
			Assert.Equal(1, observer.Current.Statistics.RecordsRead);
			Assert.True(observer.Current.Statistics.IsExhausted);
			Assert.Equal(["local.enter", "local.ready", "local.fetch", "local.fetched", "local.exit"], calls);
		}
		finally { Mapping.Default.Commands.Remove(scope.Name); }
	}

	[Fact]
	public async Task Interception_CancelReadingAsync()
	{
		await using var scope = new Scope();
		using var cancellation = new CancellationTokenSource();
		var calls = new List<string>();
		var observer = new Interceptor("local", calls);
		scope.Access.Interceptors.Add(observer);
		Mapping.Default.Commands.Add(new DataCommand(null, scope.Name));

		try
		{
			await using var iterator = scope.Access.ExecuteAsync<int>(scope.Name).GetAsyncEnumerator(cancellation.Token);

			Assert.True(await iterator.MoveNextAsync());

			cancellation.Cancel();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => iterator.MoveNextAsync().AsTask());

			Assert.Equal(["local.enter", "local.ready", "local.fetch", "local.error"], calls);
			Assert.IsAssignableFrom<OperationCanceledException>(observer.Current.Exception);
			Assert.False(observer.Current.Statistics.IsExhausted);
			Assert.Equal(1, Assert.Single(scope.Driver.Commands).Reader.DisposeCount);
		}
		finally { Mapping.Default.Commands.Remove(scope.Name); }
	}

	[Fact]
	public async Task Interception_SharedAccessorAsync()
	{
		await using var scope = new Scope();
		var observer = new ConcurrentInterceptor();
		scope.Access.Interceptors.Add(observer);
		Mapping.Default.Commands.Add(new DataCommand(null, scope.Name));

		try
		{
			var cancellation = TestContext.Current.CancellationToken;
			var first = scope.Access.ExecuteScalarAsync(scope.Name, cancellation).AsTask();
			var second = scope.Access.ExecuteScalarAsync(scope.Name, cancellation).AsTask();

			await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10), cancellation);

			Assert.Equal(2, observer.Completed);
		}
		finally { Mapping.Default.Commands.Remove(scope.Name); }
	}

	private sealed class ConcurrentInterceptor : IDataInterceptor
	{
		private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private IDataAccessContextBase _first;
		public int Completed;

		public async ValueTask OnExecutingAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			context.Parameters.SetValue("owner", context.Context);

			if(Interlocked.CompareExchange(ref _first, context.Context, null) == null)
				await _ready.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellation);
			else
			{
				_ready.SetResult();
				Assert.NotSame(_first, context.Context);
			}
		}

		public ValueTask OnExecutedAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			Assert.Same(context.Context, context.Parameters.GetValue("owner"));
			Interlocked.Increment(ref this.Completed);
			return default;
		}
	}

	private sealed class Interceptor(string name, List<string> calls) : IDataInterceptor
	{
		public DataInterceptionContext Current { get; private set; }
		public Action<DataInterceptionContext> Executing { get; set; }
		public string Stage { get; init; }
		public Exception Failure { get; init; }

		public ValueTask OnExecutingAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			this.Current = context;
			context.OnReady(ready => this.Notify(ready, "ready"));
			this.Executing?.Invoke(context);
			this.Notify(context, "enter");
			return default;
		}

		public async ValueTask OnFetchingAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			var columns = await context.Reader.GetColumnSchemaAsync(cancellation);

			Assert.Equal("Value", Assert.Single(columns).ColumnName);
			Assert.Equal(typeof(int), columns[0].DataType);

			this.Notify(context, "fetch");
		}

		public ValueTask OnFetchedAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			Assert.False(context.Reader.IsClosed);
			this.Notify(context, "fetched");
			return default;
		}

		public async ValueTask OnExecutedAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			await Task.Yield();
			Assert.Null(context.Reader);
			Assert.Null(context.Exception);
			this.Notify(context, "exit");
		}

		public ValueTask OnErrorAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			Assert.False(cancellation.CanBeCanceled);
			Assert.NotNull(context.Exception);
			this.Notify(context, "error");
			return default;
		}

		private void Notify(DataInterceptionContext context, string stage)
		{
			Assert.Same(this.Current, context);
			calls.Add($"{name}.{stage}");

			if(this.Stage == stage)
				throw this.Failure;
		}
	}
}
