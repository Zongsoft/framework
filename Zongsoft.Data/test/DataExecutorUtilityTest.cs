using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Claims;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

public class DataExecutorUtilityTest
{
	[Fact]
	public async Task GroupAwaitsEveryFeatureBeforeExecutingAnyStatement()
	{
		var events = new List<string>();
		var first = new SelectStatement();
		var second = new SelectStatement();
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var firstFeature = new Feature
		{
			Before = (_, statements, _) =>
			{
				Assert.Same(first, Assert.Single(statements));
				events.Add("prepare:first");
				return ValueTask.CompletedTask;
			},
			After = (_, _, _) => { events.Add("complete:first"); return ValueTask.CompletedTask; },
		};
		var secondFeature = new Feature
		{
			Before = async (_, statements, token) =>
			{
				Assert.Same(second, Assert.Single(statements));
				events.Add("prepare:second");
				entered.SetResult();
				await release.Task.WaitAsync(token);
			},
			After = (_, _, _) => { events.Add("complete:second"); return ValueTask.CompletedTask; },
		};
		first.Features.Set<IStatementExecutionFeature>(firstFeature);
		second.Features.Set<IStatementExecutionFeature>(secondFeature);
		var executor = new Executor((_, statement, _) =>
		{
			events.Add(statement == first ? "execute:first" : "execute:second");
			return ValueTask.CompletedTask;
		});
		var group = new StatementGroup([first, new StatementGroup([second])]);
		var operation = DataExecutorUtility.ExecuteAsync(new Context(), group, executor).AsTask();

		try
		{
			await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.False(operation.IsCompleted);
			Assert.Equal(new[] { "prepare:first", "prepare:second" }, events);
		}
		finally { release.TrySetResult(); }

		await operation.WaitAsync(TimeSpan.FromSeconds(10));
		Assert.Equal(new[] { "prepare:first", "prepare:second", "execute:first", "execute:second", "complete:second", "complete:first" }, events);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SharedFeatureSeesPlannedSlavesOnceAndPreservesContinuation(bool continued)
	{
		var parent = new SelectStatement();
		var child = new SelectStatement();
		parent.Slaves.Add(new StatementGroup([child]));
		var before = 0;
		var after = 0;
		IReadOnlyList<IStatementBase> declarations = null;
		var feature = new Feature
		{
			Before = (_, statements, _) =>
			{
				before++;
				declarations = statements;
				Assert.Equal(new IStatementBase[] { parent, child }, statements);
				return ValueTask.CompletedTask;
			},
			After = (_, statements, _) =>
			{
				after++;
				Assert.Same(declarations, statements);
				return ValueTask.CompletedTask;
			},
		};
		parent.Features.Set<IStatementExecutionFeature>(feature);
		child.Features.Set<IStatementExecutionFeature>(feature);
		var executor = new TreeExecutor(continued);
		await DataExecutorUtility.ExecuteAsync(new Context(), parent, executor);
		Assert.Equal(1, before);
		Assert.Equal(1, after);
		Assert.Equal(continued ? new[] { parent, child } : [parent], executor.Statements);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task DynamicStatementsRunTheirOwnFeatures(bool grouped, bool fails)
	{
		var context = new Context();
		var events = new List<string>();
		var parent = new SelectStatement();
		var planned = new SelectStatement();
		var added = new SelectStatement();
		var failure = new InvalidOperationException();
		parent.Slaves.Add(planned);
		var feature = new Feature
		{
			Before = (_, statements, _) =>
			{
				if(statements[0] == parent)
					Assert.Equal(new IStatementBase[] { parent, planned }, statements);
				else
					Assert.Same(added, Assert.Single(statements));
				events.Add(statements[0] == parent ? "prepare:root" : "prepare:added");
				return fails && statements[0] == added ? ValueTask.FromException(failure) : ValueTask.CompletedTask;
			},
			After = (_, statements, _) =>
			{
				events.Add(statements[0] == parent ? "complete:root" : "complete:added");
				return ValueTask.CompletedTask;
			},
		};
		parent.Features.Set<IStatementExecutionFeature>(feature);
		planned.Features.Set<IStatementExecutionFeature>(feature);
		added.Features.Set<IStatementExecutionFeature>(feature);
		var executor = new TreeExecutor(true)
		{
			Execute = statement =>
			{
				events.Add(statement == parent ? "execute:root" : statement == planned ? "execute:planned" : "execute:added");
				if(statement == parent)
					parent.Slaves.Add(grouped ? new StatementGroup([new StatementGroup([added])]) : added);
			},
		};

		if(fails)
		{
			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => executor.ExecuteAsync(context, parent).AsTask()));
			Assert.Equal(new[] { "prepare:root", "execute:root", "execute:planned", "prepare:added" }, events);
			Assert.Equal(new[] { parent, planned }, executor.Statements);
			fails = false;
			events.Clear();
			await executor.ExecuteAsync(context, added);
			Assert.Equal(new[] { "prepare:added", "execute:added", "complete:added" }, events);
		}
		else
		{
			await DataExecutorUtility.ExecuteAsync(context, parent, executor);
			Assert.Equal(new[] { "prepare:root", "execute:root", "execute:planned", "prepare:added", "execute:added", "complete:added", "complete:root" }, events);
			Assert.Equal(new[] { parent, planned, added }, executor.Statements);
		}
	}

	[Fact]
	public async Task SkippedDynamicStatementsDoNotRunFeatures()
	{
		var parent = new SelectStatement();
		var child = new SelectStatement();
		child.Features.Set<IStatementExecutionFeature>(new Feature
		{
			Before = (_, _, _) => throw new InvalidOperationException(),
			After = (_, _, _) => throw new InvalidOperationException(),
		});
		var executor = new TreeExecutor(false) { Execute = _ => parent.Slaves.Add(child) };
		await executor.ExecuteAsync(new Context(), parent);
		Assert.Same(parent, Assert.Single(executor.Statements));
	}

	[Fact]
	public async Task CompositePreservesExistingFeatureAndUnwindsInReverseOrder()
	{
		var events = new List<string>();
		var statement = new SelectStatement();
		var first = CreateFeature("first");
		statement.Features.Set<IStatementExecutionFeature>(first);
		var items = new[] { statement.Features.Get<IStatementExecutionFeature>(), CreateFeature("second") };
		statement.Features.Set<IStatementExecutionFeature>(new StatementExecutionFeature(items));
		items[0] = null;
		var executor = new Executor((_, _, _) => { events.Add("execute"); return ValueTask.CompletedTask; });
		await DataExecutorUtility.ExecuteAsync(new Context(), statement, executor);
		Assert.Equal(new[] { "prepare:first", "prepare:second", "execute", "complete:second", "complete:first" }, events);

		Feature CreateFeature(string name) => new()
		{
			Before = (_, _, _) => { events.Add($"prepare:{name}"); return ValueTask.CompletedTask; },
			After = (_, _, _) => { events.Add($"complete:{name}"); return ValueTask.CompletedTask; },
		};
	}

	[Theory]
	[InlineData("preparation")]
	[InlineData("execution")]
	[InlineData("completion")]
	public async Task FailuresPropagateAndStopRemainingWork(string stage)
	{
		var failure = new InvalidOperationException();
		var first = new SelectStatement();
		var second = new SelectStatement();
		var completed = 0;
		var executed = new List<IStatementBase>();
		first.Features.Set<IStatementExecutionFeature>(new Feature
		{
			After = (_, _, _) => { completed++; return ValueTask.CompletedTask; },
		});
		second.Features.Set<IStatementExecutionFeature>(new Feature
		{
			Before = (_, _, _) => stage == "preparation" ? ValueTask.FromException(failure) : ValueTask.CompletedTask,
			After = (_, _, _) => stage == "completion" ? ValueTask.FromException(failure) : ValueTask.CompletedTask,
		});
		var executor = new Executor((_, statement, _) =>
		{
			executed.Add(statement);
			return stage == "execution" ? ValueTask.FromException(failure) : ValueTask.CompletedTask;
		});
		var actual = await Assert.ThrowsAsync<InvalidOperationException>(() => DataExecutorUtility.ExecuteAsync(new Context(), new StatementGroup([first, second]), executor).AsTask());
		Assert.Same(failure, actual);
		Assert.Equal(0, completed);
		Assert.Equal(stage == "preparation" ? [] : stage == "execution" ? new IStatementBase[] { first } : [first, second], executed);
	}

	[Theory]
	[InlineData("before")]
	[InlineData("preparation")]
	[InlineData("execution")]
	public async Task CancellationStopsTheGroupWithoutSuccessCallbacks(string stage)
	{
		using var cancellation = new CancellationTokenSource();
		var executions = 0;
		var completions = 0;
		var statement = new SelectStatement();
		statement.Features.Set<IStatementExecutionFeature>(new Feature
		{
			Before = (_, _, token) =>
			{
				Assert.Equal(cancellation.Token, token);
				if(stage == "preparation")
					cancellation.Cancel();
				return ValueTask.CompletedTask;
			},
			After = (_, _, _) => { completions++; return ValueTask.CompletedTask; },
		});
		var executor = new Executor((_, _, token) =>
		{
			Assert.Equal(cancellation.Token, token);
			executions++;
			cancellation.Cancel();
			return ValueTask.CompletedTask;
		});

		if(stage == "before")
			cancellation.Cancel();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DataExecutorUtility.ExecuteAsync(new Context(), new StatementGroup([statement, new SelectStatement()]), executor, cancellation.Token).AsTask());
		Assert.Equal(stage == "execution" ? 1 : 0, executions);
		Assert.Equal(0, completions);
	}

	[Fact]
	public async Task ConcurrentUnitsKeepSharedFeatureDeclarationsSeparate()
	{
		var arrivals = 0;
		var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var declarations = new ConcurrentDictionary<IDataAccessContext, IReadOnlyList<IStatementBase>>();
		var feature = new Feature
		{
			Before = async (context, statements, token) =>
			{
				Assert.True(declarations.TryAdd(context, statements));
				if(Interlocked.Increment(ref arrivals) == 2)
					ready.TrySetResult();
				await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
			},
			After = (context, statements, _) =>
			{
				Assert.True(declarations.TryRemove(context, out var original));
				Assert.Same(original, statements);
				Assert.Single(statements);
				return ValueTask.CompletedTask;
			},
		};
		var first = new SelectStatement();
		var second = new SelectStatement();
		first.Features.Set<IStatementExecutionFeature>(feature);
		second.Features.Set<IStatementExecutionFeature>(feature);
		var executor = new Executor((_, _, _) => ValueTask.CompletedTask);
		await Task.WhenAll(
			DataExecutorUtility.ExecuteAsync(new Context(), first, executor).AsTask(),
			DataExecutorUtility.ExecuteAsync(new Context(), second, executor).AsTask());
		Assert.Empty(declarations);
	}

	[Fact]
	public async Task ProviderDrivesFeaturesWithCustomExecutorAndStreamsSeparateUnits()
	{
		var events = new List<string>();
		var driver = new Driver();
		var entity = new DataEntity(null, $"Features{Guid.NewGuid():N}");
		Mapping.Default.Entities.Add(entity);
		await using var access = new DataAccessor("Features");
		access.Provider.Multiplexer = new Multiplexer(new DataConnectorTest.DataSourceMocker(driver));
		access.Provider.Executor = new Executor((_, _, _) => { events.Add("execute"); return ValueTask.CompletedTask; });
		driver.Build = Build;

		try
		{
			using var context = new DataExistContext(access, entity.Name, null);
			await using var session = context.Session;
			await access.Provider.ExecuteAsync(context, CancellationToken.None);
			Assert.Equal(2, events.Count(item => item == "execute"));
			Assert.Empty(driver.Commands);
		}
		finally { Mapping.Default.Entities.Remove(entity.Name); }

		async IAsyncEnumerable<IStatementBase> Build([EnumeratorCancellation] CancellationToken cancellation)
		{
			var statement = new SelectStatement();
			statement.Features.Set<IStatementExecutionFeature>(new Feature
			{
				Before = (_, _, _) => { events.Add("prepare"); return ValueTask.CompletedTask; },
				After = (_, _, _) => { events.Add("complete"); return ValueTask.CompletedTask; },
			});
			yield return statement;
			Assert.Equal(new[] { "prepare", "execute", "complete" }, events);
			yield return new StatementGroup([new SelectStatement()]);
			await Task.CompletedTask;
		}
	}

	[Theory]
	[InlineData("preparation", false)]
	[InlineData("preparation", true)]
	[InlineData("execution", false)]
	[InlineData("execution", true)]
	[InlineData("completion", false)]
	[InlineData("completion", true)]
	public async Task NamedCommand_MapsOnlyExecutorFailures(string stage, bool failCleanup)
	{
		var command = new DataCommand(null, $"Features{Guid.NewGuid():N}", DataCommandMutability.Insert);
		var cause = new ProviderException();
		var cleanup = new ApplicationException();
		var executions = 0;
		Exception reported = null;
		var driver = new Driver { Build = Build };
		await using var access = new DataAccessor("Features");
		access.Provider.Multiplexer = new Multiplexer(new DataConnectorTest.DataSourceMocker(driver));
		access.Provider.Executor = new Executor((_, _, _) =>
		{
			executions++;
			return stage == "execution" ? ValueTask.FromException(cause) : ValueTask.CompletedTask;
		});
		access.Provider.Error += (_, args, _) =>
		{
			reported = args.Exception;
			return ValueTask.CompletedTask;
		};

		Mapping.Default.Commands.Add(command);

		try
		{
			using var context = new DataExecuteContext(access, command.Name, true, typeof(int), null);
			await using var session = context.Session;
			var failure = await Record.ExceptionAsync(() => access.Provider.ExecuteAsync(context, CancellationToken.None).AsTask());

			Assert.Same(failure, reported);
			Assert.Equal(stage == "preparation" ? 0 : 1, executions);
			Assert.Same(stage == "execution" ? cause : null, driver.Mapped);

			if(failCleanup)
				Assert.Equal(new Exception[] { cause, cleanup }, Assert.IsType<AggregateException>(failure).InnerExceptions);
			else
				Assert.Same(cause, failure);
		}
		finally { Mapping.Default.Commands.Remove(command.QualifiedName); }

		async IAsyncEnumerable<IStatementBase> Build([EnumeratorCancellation] CancellationToken cancellation)
		{
			var statement = new ExecutionStatement(command);
			statement.Features.Set<IStatementExecutionFeature>(new Feature
			{
				Before = (_, _, _) => stage == "preparation" ? throw cause : ValueTask.CompletedTask,
				After = (_, _, _) => stage == "completion" ? ValueTask.FromException(cause) : ValueTask.CompletedTask,
			});

			try
			{
				yield return new StatementGroup([statement]);
			}
			finally
			{
				await Task.Yield();

				if(failCleanup)
					throw cleanup;
			}
		}
	}

	[Theory]
	[InlineData("construction", false)]
	[InlineData("execution", false)]
	[InlineData("execution", true)]
	[InlineData("success", true)]
	[InlineData("success", false)]
	public async Task NamedCommand_PreparationStatementMapsOnlyExecutionFailures(string stage, bool failCleanup)
	{
		var command = new DataCommand(null, $"Preparation{Guid.NewGuid():N}", DataCommandMutability.Insert);
		var cause = new ProviderException();
		var cleanup = new ProviderException();
		var driver = new Driver
		{
			Build = Build,
			CreationFailure = stage == "construction" ? cause : null,
			Execute = stage == "execution" ? _ => throw cause : null,
			CommandDispose = failCleanup ? () => throw cleanup : null,
		};
		await using var access = new DataAccessor("Preparation");
		access.Provider.Multiplexer = new Multiplexer(new DataConnectorTest.DataSourceMocker(driver));
		Mapping.Default.Commands.Add(command);

		try
		{
			using var context = new DataExecuteContext(access, command.Name, true, typeof(int), null);
			await using var session = context.Session;
			var failure = await Record.ExceptionAsync(() => access.Provider.ExecuteAsync(context, TestContext.Current.CancellationToken).AsTask());

			Assert.Same(stage == "execution" ? cause : null, driver.Mapped);
			Assert.All(driver.Commands, item => Assert.Equal(1, item.DisposeCount));

			if(stage == "success" && !failCleanup)
			{
				Assert.Null(failure);
				Assert.Equal(1, context.Result);
			}
			else if(stage == "execution" && failCleanup)
				Assert.Equal(new Exception[] { cause, cleanup }, Assert.IsType<AggregateException>(failure).InnerExceptions);
			else
				Assert.Same(failCleanup ? cleanup : cause, failure);
		}
		finally { Mapping.Default.Commands.Remove(command.QualifiedName); }

		async IAsyncEnumerable<IStatementBase> Build([EnumeratorCancellation] CancellationToken cancellation)
		{
			var preparation = new PreparationStatement();
			preparation.Slaves.Add(new ExecutionStatement(command));
			yield return new StatementGroup([preparation]);
			await Task.CompletedTask;
		}
	}

	private sealed class PreparationStatement : StatementBase;
	private sealed class ProviderException : System.Data.Common.DbException;

	private sealed class Feature : IStatementExecutionFeature
	{
		public Func<IDataAccessContext, IReadOnlyList<IStatementBase>, CancellationToken, ValueTask> Before { get; init; }
		public Func<IDataAccessContext, IReadOnlyList<IStatementBase>, CancellationToken, ValueTask> After { get; init; }
		public ValueTask OnExecutingAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default) => this.Before?.Invoke(context, statements, cancellation) ?? ValueTask.CompletedTask;
		public ValueTask OnExecutedAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default) => this.After?.Invoke(context, statements, cancellation) ?? ValueTask.CompletedTask;
	}

	private sealed class Executor(Func<IDataAccessContext, IStatementBase, CancellationToken, ValueTask> execute) : IDataExecutor
	{
		public ValueTask ExecuteAsync(IDataAccessContext context, IStatementBase statement, CancellationToken cancellation = default) => execute(context, statement, cancellation);
	}

	private sealed class TreeExecutor(bool continued) : DataExecutor, IDataExecutor<SelectStatement>
	{
		public List<SelectStatement> Statements { get; } = [];
		public Action<SelectStatement> Execute { get; init; }
		protected override IDataExecutor<SelectStatement> CreateSelectExecutor() => this;
		ValueTask<bool> IDataExecutor<SelectStatement>.ExecuteAsync(IDataAccessContext context, SelectStatement statement, CancellationToken cancellation)
		{
			this.Statements.Add(statement);
			this.Execute?.Invoke(statement);
			return ValueTask.FromResult(continued);
		}
	}

	private sealed class Driver : DataConnectorTest.DataDriverMocker, IStatementBuilder
	{
		public Func<CancellationToken, IAsyncEnumerable<IStatementBase>> Build { get; set; }
		public override IStatementBuilder Builder => this;
		public Exception CreationFailure { get; init; }
		public Exception Mapped { get; private set; }
		public override System.Data.Common.DbCommand CreateCommand(IDataAccessContextBase context, IStatementBase statement) =>
			this.CreationFailure == null ? base.CreateCommand(context, statement) : throw this.CreationFailure;
		public override ValueTask<Exception> OnErrorAsync(IDataAccessContext context, Exception exception, CancellationToken cancellation = default) =>
			ValueTask.FromResult(this.Mapped = exception);
		public IAsyncEnumerable<IStatementBase> BuildAsync(IDataAccessContext context, CancellationToken cancellation = default) => this.Build(cancellation);
	}

	private sealed class Multiplexer(IDataSource source) : IDataMultiplexer
	{
		public IDataSourceProvider Provider => throw new NotSupportedException();
		public IDataSourceSelector Selector => throw new NotSupportedException();
		public IDataSource GetSource(IDataAccessContextBase context) => source;
	}

	private sealed class Context : IDataAccessContext
	{
		public string Name => "Features";
		public DataAccessMethod Method => DataAccessMethod.Select;
		public IDataAccessor Accessor => null;
		public ClaimsPrincipal Principal => null;
		public IDataSource Source => null;
		public IDataProvider Provider => null;
		public DataSession Session => null;
		public TFeature GetFeature<TFeature>() => default;
	}
}
