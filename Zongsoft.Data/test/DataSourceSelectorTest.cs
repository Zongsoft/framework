using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Exploring;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Tests;

public class DataSourceSelectorTest
{
	[Fact]
	public async Task GetSource_MultiScriptCommand_PrefersDefaultDriver()
	{
		var command = CreateCommand();
		command.Script("Secondary", "SELECT 'secondary';");
		command.Script("Default", "SELECT 'default';");

		var secondary = new DataSourceMocker("Selector#secondary", "Secondary");
		var primary = new DataSourceMocker("Selector", "Default");
		var selector = new DataSourceSelector([secondary, primary]);

		try
		{
			await using var accessor = new DataAccessor("Selector");
			using var context = new DataExecuteContextMocker(accessor, command.QualifiedName);

			Assert.Same(primary, selector.GetSource(context));
		}
		finally
		{
			Mapping.Default.Commands.Remove(command.QualifiedName);
		}
	}

	[Fact]
	public async Task GetSource_DefaultDriverWithoutScript_FallsBackToCompatibleScriptDriver()
	{
		var command = CreateCommand();
		command.Script("Unavailable", "SELECT 'unavailable';");
		command.Script("Fallback", "SELECT 'fallback';");

		var fallback = new DataSourceMocker("Selector#fallback", "Fallback");
		var primary = new DataSourceMocker("Selector", "Default");
		var selector = new DataSourceSelector([fallback, primary]);

		try
		{
			await using var accessor = new DataAccessor("Selector");
			using var context = new DataExecuteContextMocker(accessor, command.QualifiedName);

			Assert.Same(fallback, selector.GetSource(context));
		}
		finally
		{
			Mapping.Default.Commands.Remove(command.QualifiedName);
		}
	}

	[Theory]
	[InlineData(true, true, "Default")]
	[InlineData(false, true, "DuckDB")]
	[InlineData(false, false, "DuckDB")]
	public async Task ExplorerUsesExecutionDriverWithoutSelectingSource(bool defaultScript, bool support, string expected)
	{
		var primary = new DataSourceMocker("Test", "Default");
		var sqlite = new DataSourceMocker("Test#1", "SQLite");
		var duckdb = new DataSourceMocker("Test#2", "DuckDB");
		var providers = new Sources(sqlite, duckdb, primary);

		foreach(var source in providers.Items)
		{
			if(support || source != duckdb)
				source.Features.Set<IProberFeature>(new Feature());
		}

		var mapping = new Mapping();
		var command = mapping.Commands.Add("Sales.Daily");
		command.Script("Missing", "SELECT 0");
		command.Script("duckdb", "SELECT 1");
		command.Script("SQLite", "SELECT 2");

		if(defaultScript)
			command.Script("Default", "SELECT 3");

		await using var access = new DataAccessor("Test", new DataAccessOptions(mapping: mapping));
		access.Provider.Multiplexer = providers;
		var cancellation = TestContext.Current.CancellationToken;

		await foreach(var item in access.Explorer.GetProceduresAsync(cancellation))
			Assert.Null(item.Result);

		Assert.Equal(0, providers.Reads);

		var operation = await access.Explorer.GetProcedureAsync(command.QualifiedName, cancellation);

		Assert.Equal(1, providers.Reads);
		Assert.Equal(0, providers.Selections);

		if(support)
			Assert.Equal(expected, Assert.Single(operation.Result).Name);
		else
			Assert.Null(operation.Result);

		using var context = new DataExecuteContextMocker(access, command.QualifiedName);

		Assert.Equal(expected, providers.GetSource(context).Driver.Name);
	}

	[Fact]
	public async Task ProberWithoutFeaturePreservesDeclarationsAsync()
	{
		var providers = new Sources(new DataSourceMocker("Test", "Sample"), new DataSourceMocker("Test#1", "sample"));
		await using var access = new DataAccessor("Test", new DataAccessOptions(mapping: new Mapping()));
		access.Provider.Multiplexer = providers;
		var prober = Assert.Single(access.Explorer.Probers);
		var cancellation = TestContext.Current.CancellationToken;
		var store = new Procedure.Parameter("Store", DataType.Int32) { Alias = "id", DefaultValue = null };
		var script = "SELECT @id AS Store";

		var procedure = await prober.ProbeAsync(DataCommandMutability.None, script, [store], cancellation);

		Assert.Equal("Sample", prober.Driver);
		Assert.Null(procedure.Result);
		Assert.Same(store, Assert.Single(procedure.Parameters));
		Assert.Equal(DataCommandMutability.None, procedure.Mutability);

		var unknown = await prober.ProbeAsync(script, cancellation);

		Assert.Empty(unknown.Parameters);
		Assert.Null(unknown.Result);
		Assert.Null(unknown.Mutability);

		await Assert.ThrowsAsync<ArgumentException>(async () => await prober.ProbeAsync(" ", cancellation));
		await Assert.ThrowsAsync<ArgumentException>(async () => await prober.ProbeAsync(script, [store, new("store", DataType.Int32)], cancellation));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await prober.ProbeAsync(script, new CancellationToken(true)));
		Assert.Equal(0, providers.Selections);
	}

	[Fact]
	public async Task ProbersCaptureFeatureAndForwardCancellation()
	{
		var primary = new DataSourceMocker("Test", "Sample");
		var secondary = new DataSourceMocker("Test#1", "sample");
		var feature = new Feature();
		primary.Features.Set<IProberFeature>(feature);
		secondary.Features.Set<IProberFeature>(new Feature());
		var mapping = new Mapping();
		var command = mapping.Commands.Add("Sales.Daily", DataCommandType.Procedure);
		await using var access = new DataAccessor("Test", new DataAccessOptions(mapping: mapping));
		access.Provider.Multiplexer = new Sources(secondary, primary);
		var prober = Assert.Single(access.Explorer.Probers);
		primary.Features.Set<IProberFeature>(null);
		var cancellation = TestContext.Current.CancellationToken;
		var procedure = await access.Explorer.GetProcedureAsync(command.QualifiedName, cancellation);
		var script = await prober.ProbeAsync(DataCommandMutability.None, "SELECT 1", cancellation);

		Assert.Equal("Sample", Assert.Single(procedure.Result).Name);
		Assert.Equal(DataCommandMutability.None, script.Mutability);
		Assert.Equal(cancellation, feature.Cancellation);
		Assert.Equal(2, feature.Calls);

		await prober.ProbeAsync(DataCommandMutability.None, "SELECT 1", cancellation: cancellation);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
			await prober.ProbeAsync(DataCommandMutability.None, "SELECT 1", new CancellationToken(true)));

		Assert.Equal(3, feature.Calls);
	}

	private sealed class Sources(params IDataSource[] sources) : IDataMultiplexer, IDataSourceProvider
	{
		public int Selections { get; private set; }
		public int Reads { get; private set; }
		public IDataSource[] Items { get; } = sources;
		public IDataSourceProvider Provider => this;
		public IDataSourceSelector Selector { get; } = new DataSourceSelector(sources);

		public IEnumerable<IDataSource> GetSources(string name)
		{
			this.Reads++;
			return this.Items;
		}

		public IDataSource GetSource(IDataAccessContextBase context)
		{
			this.Selections++;
			return this.Selector.GetSource(context);
		}
	}

	private sealed class Feature : ProberFeature
	{
		public int Calls { get; private set; }
		public CancellationToken Cancellation { get; private set; }

		public override ValueTask<Procedure> ProbeAsync(IDataSource source, DataCommandMutability? mutability, string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation = default)
		{
			this.Calls++;
			this.Cancellation = cancellation;
			return ValueTask.FromResult(new Procedure(parameters) { Mutability = mutability });
		}

		public override ValueTask<IReadOnlyList<Field>> ProbeAsync(IDataSource source, IDataCommand command, CancellationToken cancellation = default)
		{
			this.Calls++;
			return ValueTask.FromResult<IReadOnlyList<Field>>([new(source.Driver.Name, DataType.Int32)]);
		}
	}

	private static DataCommand CreateCommand()
	{
		var command = new DataCommand("SelectorTests", $"Command{Guid.NewGuid():N}");
		Mapping.Default.Commands.Add(command);
		return command;
	}

	private sealed class DataExecuteContextMocker(IDataAccessor accessor, string name) : DataExecuteContextBase(accessor, name, false, null, null)
	{
		public override TFeature GetFeature<TFeature>() => default;
	}

	private sealed class DataSourceMocker(string name, string driver) : IDataSource
	{
		public string Name { get; } = name;
		public string ConnectionString => string.Empty;
		public DataAccessMode Mode { get; set; } = DataAccessMode.All;
		public IDataDriver Driver { get; } = new DataDriverMocker(driver);
		public FeatureCollection Features { get; } = new();
		public IDictionary<string, object> Properties { get; } = new Dictionary<string, object>();

		public ValueTask<DataTable> GetSchemaAsync(string name, bool refresh = false, CancellationToken cancellation = default) => ValueTask.FromResult<DataTable>(null);
		public bool Equals(IDataSource other) => ReferenceEquals(this, other);
	}

	private sealed class DataDriverMocker(string name) : IDataDriver
	{
		public string Name { get; } = name;
		public FeatureCollection Features => null;
		public IDataRecordGetter Getter => null;
		public IDataParameterSetter Setter => null;
		public IDataImporter Importer => null;
		public IDataExecutor Executor => DataExecutor.Instance;
		public IStatementBinder Binder => StatementBinder.Default;
		public IStatementSlotEvaluator Slotter => null;
		public IStatementBuilder Builder => null;

		public ValueTask<Exception> OnErrorAsync(IDataAccessContext context, Exception exception, CancellationToken cancellation = default) => ValueTask.FromResult(exception);
		public DbCommand CreateCommand() => throw new NotSupportedException();
		public DbCommand CreateCommand(string text, CommandType commandType = CommandType.Text) => throw new NotSupportedException();
		public DbCommand CreateCommand(IDataAccessContextBase context, IStatementBase statement) => throw new NotSupportedException();
		public DbConnection CreateConnection(string connectionString = null) => throw new NotSupportedException();
		public DbConnectionStringBuilder CreateConnectionBuilder(string connectionString = null) => throw new NotSupportedException();
	}
}
