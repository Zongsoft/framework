using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Zongsoft.Services;

using Zongsoft.Data.Common;
using Zongsoft.Configuration;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.SQLite.Tests;

[Collection("Database")]
public sealed class AccessIsolationTest
{
	private static Configuration.SQLiteConnectionSettingsDriver Driver => Configuration.SQLiteConnectionSettingsDriver.Instance;

	[Fact]
	public async Task LogicalNamesAndConnectionGroupsAreIndependentAsync()
	{
		var previous = ApplicationContext.Current;
		using var configuration = new ConfigurationManager();
		configuration["Data:ConnectionSettings:Default"] = "Shared";

		foreach(var name in new[] { "Shared", "Orders#A", "Orders#B" })
		{
			configuration[$"Data:ConnectionSettings:{name}:Name"] = name;
			configuration[$"Data:ConnectionSettings:{name}:Driver"] = Driver.Name;
			configuration[$"Data:ConnectionSettings:{name}:Value"] = "Database=:memory:";
		}

		try
		{
			var services = new ServiceCollection();
			services.AddSingleton<IConfigurationRoot>(configuration);
			services.AddSingleton<IApplicationContext>(provider => new Host(provider));
			services.AddSingleton(new Mapping.LoaderCollection(new ModuleLoader()));
			services.AddSingleton<IServiceProvider<Mapping>>(provider => provider.GetRequiredService<Mapping.LoaderCollection>());
			services.AddSingleton<DataAccessorProvider>();
			services.AddSingleton<IDataAccessorProvider>(provider => provider.GetRequiredService<DataAccessorProvider>());
			var provider = new ServiceProviderFactory().CreateServiceProvider(services);
			await using var lifetime = (IAsyncDisposable)provider;
			var accessors = provider.GetRequiredService<DataAccessorProvider>();

			await using var orders = accessors.GetAccessor("Orders");
			Assert.Same(Mapping.Get("Orders"), orders.Mapping);
			Assert.Equal("Orders", orders.Name);
			Assert.Equal(["Orders#A", "Orders#B"], orders.Provider.Multiplexer.Provider.GetSources(orders.Name).Select(source => source.Name));
			Assert.True(accessors.TryGetAccessor("Orders", out var strict));
			Assert.Same(orders, strict);
			await using var direct = new DataAccessor("Orders");
			Assert.Same(orders.Mapping, direct.Mapping);
			await using var independent = accessors.Create("Orders", new DataAccessOptions([Driver.GetSettings("Other", "Database=:memory:")]));
			Assert.Same(orders.Mapping, independent.Mapping);

			await using var shared = accessors.GetAccessor();
			await using var payments = accessors.GetAccessor("Payments");
			Assert.Equal("Shared", shared.Name);
			Assert.Equal("Payments", payments.Name);
			Assert.Equal("Shared", Source(payments).Name);
			Assert.Same(Mapping.Default, payments.Mapping);
			Assert.NotSame(shared, payments);
			Assert.False(accessors.TryGetAccessor("Payments", out _));
			var service = new OrderService(provider);
			Assert.Same(shared, service.Accessor);
			Assert.Same(service.Accessor, new OrderService(provider).Accessor);
			Assert.Same(service.Accessor, new ItemService(service).Accessor);
		}
		finally
		{
			typeof(ApplicationContext).GetField("_current", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, previous);
		}
	}

	private sealed class Host(IServiceProvider services) : ApplicationContext(services);
	private sealed class OrderService(IServiceProvider services) : DataServiceBase<Order>("Order", services);
	private sealed class ItemService(IDataService service) : DataServiceBase<Order>("Item", service);
	private sealed class Order
	{
		public int Id { get; set; }
	}

	[Fact]
	public async Task RejectReplacedSchemaBeforeExecutionAsync()
	{
		var provider = new DataAccessorProvider();
		var mapping = new Mapping("Shop");
		var other = new Mapping("Shop");
		var settings = Driver.GetSettings("Shop", "Database=:memory:");
		await using var first = provider.Create("One", new DataAccessOptions([settings], mapping: mapping));
		await using var second = provider.Create("Two", new DataAccessOptions([settings], mapping: mapping));
		mapping.Entities.Add(new DataEntity(null, "Order").Property("Id", DataType.Int32));
		other.Entities.Add(new DataEntity(null, "Order").Property("Id", DataType.Int32));
		var schema = first.Schema.Parse("Order", "*", typeof(Order));
		using var context = new DataSelectContext(second, "Order", typeof(Order), null, null, schema, null, null);
		Assert.Same(schema, context.Schema);
		((DataSelectContextBase)context).Schema = new SchemaParser(other).Parse("Order", "*", typeof(Order));
		var error = await Assert.ThrowsAsync<ArgumentException>(() => second.Provider.ExecuteAsync(context, TestContext.Current.CancellationToken).AsTask());
		Assert.Equal("schema", error.ParamName);
	}

	[Fact]
	public async Task MappingIdentitySeparatesSharedAccessorsAndStrictGroupsAsync()
	{
		var loaders = new Mapping.LoaderCollection(new ModuleLoader());
		var provider = new DataAccessorProvider(mappings: loaders);
		var connections = new ConnectionSettingsCollection
		{
			Driver.GetSettings("Orders#A", "Database=one.db"),
			Driver.GetSettings("Orders#B", "Database=two.db"),
		};
		var selected = loaders.GetMapping("orders");
		var other = new ModuleLoader();
		var explicitMapping = new Mapping.LoaderCollection(other).GetMapping("Orders");

		Assert.True(provider.TryGetAccessor("Orders", connections, out var first));
		await using var firstLease = first;
		Assert.Same(selected, first.Mapping);
		Assert.Equal(2, first.Provider.Multiplexer.Provider.GetSources(first.Name).Count());
		Assert.True(provider.TryGetAccessor("orders", connections, out var second, explicitMapping));
		await using var secondLease = second;
		Assert.NotSame(first, second);
		Assert.Same(explicitMapping, second.Mapping);

		var options = new DataAccessOptions(connections, mapping: selected);
		Assert.Same(first, provider.GetAccessor("ORDERS", options));
		options.Mapping = explicitMapping;
		Assert.Same(second, provider.GetAccessor("Orders", options));
		await using var standalone = provider.Create("Orders", options);
		Assert.Same(explicitMapping, standalone.Mapping);
		Assert.Equal(2, provider.Count);

		var requests = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => Task.Run(() =>
			provider.GetAccessor("Orders", new DataAccessOptions(connections, mapping: i % 2 == 0 ? null : explicitMapping)), TestContext.Current.CancellationToken)));
		Assert.All(requests, (access, i) => Assert.Same(i % 2 == 0 ? first : second, access));

		await using var replacement = provider.GetAccessor("Orders", new DataAccessOptions([connections["Orders#A"]]));
		Assert.NotSame(first, replacement);
		Assert.False(first.IsDisposed);
		await first.DisposeAsync();
		Assert.Same(second, provider.GetAccessor("Orders", options));
		Assert.Same(replacement, provider.GetAccessor("Orders", new DataAccessOptions([connections["Orders#A"]])));
		Assert.False(provider.TryGetAccessor("Payments", connections, out _, selected));
		await using var fallback = provider.GetAccessor("Payments", new DataAccessOptions(connections));
		Assert.Same(loaders.GetMapping(), fallback.Mapping);
		Assert.Equal("Payments", fallback.Name);
	}

	private sealed class ModuleLoader : Mapping.Loader
	{
		protected override IEnumerable<Result> OnLoad() => [new("Orders", "code")];
	}

	[Fact]
	public async Task StrictLookupNeverBorrowsDefaultOrStaleAccessorAsync()
	{
		var provider = new Provider();
		var connections = new ConnectionSettingsCollection
		{
			Driver.GetSettings("Default", "Database=unused.db"),
			Driver.GetSettings("ReportsOld", "Database=other.db"),
		};
		connections.Default = "Default";

		Assert.Throws<ArgumentException>(() => provider.TryGetAccessor(" ", connections, out _));
		Assert.False(provider.TryGetAccessor("Reports", connections, out var missing));
		Assert.Null(missing);
		Assert.Equal(0, provider.Created);

		var settings = Driver.GetSettings("Reports#A", "Data Source=first.db");
		connections.Add(settings);

		Assert.True(provider.TryGetAccessor("reports", connections, out var first));
		await using var firstLease = first;

		Assert.Equal("Reports#A", Source(first).Name);
		Assert.Equal("first.db", Database(first));

		Assert.True(provider.TryGetAccessor("Reports", connections, out var same));
		Assert.Same(first, same);

		settings.Database = "second.db";
		Assert.True(provider.TryGetAccessor("REPORTS", connections, out var second));
		await using var secondLease = second;

		Assert.NotSame(first, second);
		Assert.False(first.IsDisposed);
		Assert.Equal("first.db", Database(first));
		Assert.Equal("second.db", Database(second));

		connections.Add(Driver.GetSettings("Reports#B", "Mode=ReadOnly"));
		Assert.Throws<ArgumentException>(() => provider.TryGetAccessor("Reports", connections, out _));

		connections.Clear();
		Assert.False(provider.TryGetAccessor("Reports", connections, out _));
		Assert.Equal(2, provider.Created);
	}

	[Fact]
	public async Task ConcurrentAcquisitionRetriesFailuresAndHonorsConfigurationAsync()
	{
		var provider = new Provider { Fail = true };
		var options = new DataAccessOptions([Driver.GetSettings("Primary", "DataSource=first.db")]);

		Assert.Throws<InvalidOperationException>(() => provider.GetAccessor("Test", options));
		provider.Fail = false;

		var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ =>
			Task.Run(() => provider.GetAccessor("Test", options), TestContext.Current.CancellationToken)));
		await using var first = results[0];

		Assert.All(results, item => Assert.Same(first, item));
		Assert.Equal(2, provider.Created);

		await using var independent = provider.Create("Test", options);

		Assert.NotSame(first, independent);
		Assert.Same(first, provider.GetAccessor("Test", options));
		Assert.Throws<ArgumentException>(() => provider.Create("Test", new DataAccessOptions([])));

		options.Settings = [Driver.GetSettings("Primary", "Database=second.db")];
		var second = provider.GetAccessor("Test", options);

		await using(second)
		{
			Assert.Equal("first.db", Database(first));
			Assert.Equal("second.db", Database(second));
			Assert.Equal(1, provider.Count);
		}

		await using var replacement = provider.GetAccessor("Test", options);

		Assert.NotSame(second, replacement);
		Assert.Equal("second.db", Database(replacement));
	}

	[Fact]
	public async Task ReconfigurationKeepsActiveReaderAndPinsGroupMemberAsync()
	{
		var provider = new DataAccessorProvider();
		var connections = new ConnectionSettingsCollection
		{
			Driver.GetSettings("Reports#A", "Database=:memory:"),
			Driver.GetSettings("Reports#B", "Database=:memory:"),
		};

		var command = Mapping.Default.Commands.Add($"Stream{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT 1 UNION ALL SELECT 2");

		try
		{
			Assert.True(provider.TryGetAccessor("Reports", connections, out var first));
			await using var original = first;
			var cancellation = TestContext.Current.CancellationToken;

			await using(var reader = first.ExecuteAsync<long>(command.QualifiedName, cancellation).GetAsyncEnumerator(cancellation))
			{
				Assert.True(await reader.MoveNextAsync());
				Assert.Equal(1L, reader.Current);

				connections.Remove("Reports#B");
				Assert.True(provider.TryGetAccessor("Reports", connections, out var next));
				await using var replacement = next;

				Assert.NotSame(first, next);
				Assert.Equal("Reports#A", Source(next).Name);

				Assert.True(await reader.MoveNextAsync());
				Assert.Equal(2L, reader.Current);
				Assert.False(await reader.MoveNextAsync());
			}

			await using var transaction = new Transaction();
			using var pinned = new DataExecuteContext(first, command.QualifiedName, true, typeof(long), null);

			for(int i = 0; i < 4; i++)
			{
				using var repeated = new DataExecuteContext(first, command.QualifiedName, true, typeof(long), null);
				Assert.Same(pinned.Source, repeated.Source);
				Assert.Same(pinned.Session, repeated.Session);
			}

			await transaction.RollbackAsync();
		}
		finally
		{
			Mapping.Default.Commands.Remove(command.QualifiedName);
		}
	}

	[Fact]
	public async Task AmbientTransactionPinsOneCompatibleSourceAsync()
	{
		var provider = new DataAccessorProvider();
		var replica = Driver.GetSettings("Reports#Replica", "Database=:memory:");
		var primary = Driver.GetSettings("Reports#Primary", "Database=:memory:");
		var settings = new DataAccessOptions([replica, primary]);
		await using var first = provider.Create("Reports", settings);

		foreach(var source in first.Provider.Multiplexer.Provider.GetSources(first.Name))
			source.Mode = source.Name == replica.Name ? DataAccessMode.Read : DataAccessMode.Write;

		await using var other = provider.Create("Reports", new DataAccessOptions([Driver.GetSettings("Shared", "Database=other.db")]));

		var read = Mapping.Default.Commands.Add($"Read{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT 42");
		var write = Mapping.Default.Commands.Add($"Write{Guid.NewGuid():N}", DataCommandMutability.Update).Script(SQLiteDriver.NAME, "SELECT 43");
		var foreign = Mapping.Default.Commands.Add($"Foreign{Guid.NewGuid():N}").Script("Other", "SELECT 44");
		var cancellation = TestContext.Current.CancellationToken;

		try
		{
			using(var query = new DataExecuteContext(first, read.QualifiedName, true, typeof(long), null))
			{
				Assert.Equal(DataAccessMode.Read, query.Source.Mode);
				await query.Session.DisposeAsync();
			}

			await using var transaction = new Transaction();

			Assert.Equal(42L, await first.ExecuteScalarAsync(read.QualifiedName, cancellation));

			using var context = new DataExecuteContext(first, read.QualifiedName, true, typeof(long), null);
			using var repeated = new DataExecuteContext(first, read.QualifiedName, true, typeof(long), null);

			Assert.Equal(DataAccessMode.Write, context.Source.Mode);
			Assert.Same(context.Session, repeated.Session);

			Assert.Throws<DataException>(() => new DataExecuteContext(other, read.QualifiedName, true, typeof(long), null));

			await using(var child = new Transaction())
			{
				using var update = new DataExecuteContext(first, write.QualifiedName, true, typeof(long), null);
				Assert.Same(context.Session, update.Session);
				await child.CommitAsync(cancellation);
			}

			Assert.Throws<DataException>(() => new DataExecuteContext(first, foreign.QualifiedName, true, typeof(long), null));

			Assert.Equal(42L, await first.ExecuteScalarAsync(read.QualifiedName, cancellation));

			await transaction.RollbackAsync();
		}
		finally
		{
			Mapping.Default.Commands.Remove(read.QualifiedName);
			Mapping.Default.Commands.Remove(write.QualifiedName);
			Mapping.Default.Commands.Remove(foreign.QualifiedName);
		}
	}

	[Fact]
	public async Task ReadOnlySourceCannotStartAmbientReads()
	{
		var replica = Driver.GetSettings("Reports", "Database=:memory:");
		await using var access = new DataAccessorProvider().Create("Reports", new DataAccessOptions([replica]));
		Source(access).Mode = DataAccessMode.Read;
		var command = Mapping.Default.Commands.Add($"Read{Guid.NewGuid():N}").Script(SQLiteDriver.NAME, "SELECT 1");

		try
		{
			await using var transaction = new Transaction();
			Assert.Throws<DataException>(() => new DataExecuteContext(access, command.QualifiedName, true, typeof(long), null));
			Assert.False(transaction.Context.IsEnlisted);
			await transaction.RollbackAsync();
		}
		finally { Mapping.Default.Commands.Remove(command.QualifiedName); }
	}

	private static IDataSource Source(DataAccessor access) => Assert.Single(access.Provider.Multiplexer.Provider.GetSources(access.Name));
	private static string Database(DataAccessor access) => Driver.GetSettings(Source(access).ConnectionString).Database;

	private sealed class Provider : DataAccessorProvider
	{
		private int _created;

		public bool Fail { get; set; }
		public int Created => Volatile.Read(ref _created);

		protected override DataAccessor CreateAccessor(string name, IDataAccessOptions options)
		{
			Interlocked.Increment(ref _created);

			if(this.Fail)
				throw new InvalidOperationException();

			return base.CreateAccessor(name, options);
		}
	}
}
