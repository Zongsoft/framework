using System;
using System.IO;
using System.Xml;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.Extensions.DependencyInjection;

using Zongsoft.Services;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Metadata.Profiles;

namespace Zongsoft.Data.Tests;

[Collection(nameof(SchemaMappingCollection))]
public class MappingTest
{
	private const string DOCUMENT = """
		<schema xmlns="http://schemas.zongsoft.com/data" name=" Retail.Orders ">
			<container name="Shop">
				<entity name="Order">
					<property name="Id" type="int" />
					<complexProperty name="Store" port="Store">
						<link port="Id" />
					</complexProperty>
				</entity>
			</container>
		</schema>
		""";

	[Fact]
	public void InheritanceAndMultiHopNavigationStayWithTheRoot()
	{
		var a = Create();
		var b = Create();
		var schema = Assert.IsType<Schema>(new SchemaParser(a).Parse("Shop.Order", "*", typeof(object)));
		Assert.Same(a.Entities["Shop.Base"], schema.Entity.GetBaseEntity());
		Assert.True(schema.Contains("Id"));
		schema.Include("Owner{Name}");
		Assert.True(schema.Contains("Owner.Name"));
		Assert.Same(a.Entities["User"].Properties["Name"], schema.Entity.Find("Owner.Name"));
		Assert.NotSame(b.Entities["Shop.Order"].Find("Owner.Name"), schema.Entity.Find("Owner.Name"));

		static Mapping Create()
		{
			var mapping = new Mapping("Retail");
			var order = new DataEntity("Shop", "Order", "Base");
			var link = new DataEntity("Shop", "Link");
			var other = new DataEntity("Shop", "Other");
			order.Properties.Complex("Owner", "Link:Owner");
			link.Properties.Complex("Owner", "Other:User");
			other.Properties.Complex("User", "User");
			mapping.Entities.Add(order);
			mapping.Entities.Add(link);
			mapping.Entities.Add(other);
			mapping.Entities.Add(new DataEntity(null, "User").Property("Name", DataType.String));
			mapping.Entities.Add(new DataEntity(null, "Base"));
			mapping.Entities.Add(new DataEntity("Shop", "Base").Property("Id", DataType.Int32));
			return mapping;
		}
	}

	[Fact]
	public void FileNameSelectsMappingIndependentlyOfContainer()
	{
		var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema };
		settings.Schemas.Add("http://schemas.zongsoft.com/data", Path.GetFullPath("../../../../Zongsoft.Data.xsd", AppContext.BaseDirectory));
		using var text = new StringReader(DOCUMENT);
		using var reader = XmlReader.Create(text, settings);
		new XmlDocument().Load(reader);

		var file = Load(DOCUMENT, " retail.orders ");
		Assert.Equal("Retail.Orders", file.Name);
		Assert.Null(file.Entities["Shop.Order"].Mapping);
		Assert.Null(Load(DOCUMENT, "Retail"));
		Assert.Null(Load(DOCUMENT, ""));
		var unnamed = DOCUMENT.Replace("Retail.Orders", "");
		Assert.Null(Load(unnamed, "Shop"));
		Assert.Equal(string.Empty, Load(unnamed, " ").Name);

		static MetadataFile Load(string xml, string name)
		{
			using var input = new StringReader(xml);
			return MetadataFile.Load(input, name);
		}
	}

	[Fact]
	public async Task FinalContainerSharesAllSourcesBeforeInitializationAsync()
	{
		var previous = ApplicationContext.Current;
		var folder = Directory.CreateTempSubdirectory();
		var path = Path.Combine(folder.FullName, "Orders.mapping");

		try
		{
			var services = new ServiceCollection();
			services.AddSingleton<IApplicationContext>(provider => new Host(provider, folder.FullName));
			services.Register(typeof(DataAccessor).Assembly, null);
			var loader = new StoreLoader();
			services.AddSingleton<Mapping.Loader>(loader);
			services.AddSingleton<Mapping.Loader>(loader);
			var initializer = new Initializer();
			services.AddSingleton<IApplicationInitializer>(initializer);
			var provider = new ServiceProviderFactory().CreateServiceProvider(services);
			await using var lifetime = (IAsyncDisposable)provider;
			var host = Assert.IsType<Host>(provider.GetRequiredService<IApplicationContext>());
			var collection = provider.GetRequiredService<Mapping.LoaderCollection>();
			var mappings = provider.GetRequiredService<IServiceProvider<Mapping>>();
			Assert.Same(collection, mappings);
			Assert.Same(collection, Mapping.Loaders);
			Assert.Same(provider.GetRequiredService<IDataAccessorProvider>(), DataAccessorProvider.Instance);
			Assert.Equal(2, collection.Count);
			Assert.Equal(folder.FullName, Assert.Single(collection.OfType<MetadataFileLoader>()).Path);
			Assert.Equal(0, loader.Calls);

			await File.WriteAllTextAsync(path, DOCUMENT, TestContext.Current.CancellationToken);
			Assert.True(host.Initialize());
			var orders = initializer.Orders;
			Assert.Same(orders, collection.GetMapping("retail.orders"));
			Assert.Same(orders, mappings.GetService("Retail.Orders"));
			Assert.Same(orders, Mapping.Get("Retail.Orders"));
			Assert.Same(Mapping.Default, mappings.GetService());
			Assert.Empty(Mapping.Default.Entities);
			Assert.Null(Mapping.Get("Retail"));
			Assert.Same(orders, orders.Commands["Shop.Read"].Mapping);
			var store = Assert.IsType<DataEntityComplexProperty>(orders.Entities["Shop.Order"].Properties["Store"]);
			Assert.Same(orders.Entities["Shop.Store"], store.Foreign);
			Assert.Same(store.Foreign.Properties["Id"], Assert.Single(store.Links).ForeignKey);
			await using var access = new DataAccessor("Retail.Orders");
			Assert.Same(orders, access.Mapping);
			Assert.Equal(1, loader.Calls);
		}
		finally
		{
			typeof(ApplicationContext).GetField("_current", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, previous);
			File.Delete(path);
			folder.Delete();
		}
	}

	[Fact]
	public void FileFailureIsRetryableAndSuccessfulAssemblyIsStable()
	{
		var folder = Directory.CreateTempSubdirectory();
		var path = Path.Combine(folder.FullName, "Orders.mapping");

		try
		{
			var loader = new StoreLoader();
			var collection = new Mapping.LoaderCollection(loader, new MetadataFileLoader(folder.FullName));
			File.WriteAllText(path, "<schema");
			Assert.Throws<DataException>(() => collection.GetMapping());
			File.WriteAllText(path, DOCUMENT);
			var orders = collection.GetMapping("Retail.Orders");
			File.Delete(path);
			Assert.Same(orders, collection.GetMapping("retail.orders"));
			Assert.Equal(2, orders.Entities.Count);
			Assert.Equal(2, loader.Calls);
		}
		finally
		{
			File.Delete(path);
			folder.Delete();
		}
	}

	[Fact]
	public async Task SameNameDifferentMappingsKeepSchemaAndServiceMetadataSeparateAsync()
	{
		var a = Create("first_id");
		var b = Create("second_id");
		await using var first = new DataAccessor("Orders", new DataAccessOptions(mapping: a));
		await using var second = new DataAccessor("Orders", new DataAccessOptions(mapping: b));
		Assert.Same(first.Schema, first.Schema);
		var schema = Assert.IsType<Schema>(first.Schema.Parse("Shop.Order", "*", typeof(Row)));
		Assert.Same(a.Entities["Shop.Order"], schema.Entity);
		Assert.NotSame(schema, first.Schema.Parse("Shop.Order", "*", typeof(Row)));
		Assert.Throws<ArgumentException>(() => new DataSelectContext(second, "Shop.Order", typeof(Row), null, null, schema, null, null));
		Assert.Throws<ArgumentException>(() => new DataDeleteContext(first, "Shop.Store", null, schema));
		Assert.Throws<DataException>(() => new DataExecuteContext(second, "Shop.Read", false, null, null));
		var command = a.Commands.Add("Shop.Read");
		Assert.Same(a, command.Mapping);
		Assert.False(b.Commands.Contains(command.QualifiedName));
		Assert.NotSame(schema.Entity.GetTokens(typeof(Row)), b.Entities["Shop.Order"].GetTokens(typeof(Row)));

		using var services = new ServiceCollection().BuildServiceProvider();
		var intrinsic = Model.GetDescriptor<Row>();
		var service = new OrderService(services) { Accessor = first };
		Assert.Equal("first_id", GetAlias(service.Descriptor.Model));
		Assert.Same(schema.Entity, service.GetEntity());
		service.Accessor = second;
		Assert.Equal("second_id", GetAlias(service.Descriptor.Model));
		Assert.Same(intrinsic, Model.GetDescriptor<Row>());
		Assert.NotEqual("second_id", GetAlias(intrinsic));

		static string GetAlias(ModelDescriptor descriptor) => Assert.IsType<ModelPropertyDescriptor.SimplexPropertyDescriptor>(descriptor.Properties["Id"]).Alias;

		static Mapping Create(string alias)
		{
			var mapping = new Mapping("Orders");
			var entity = new DataEntity("Shop", "Order");
			entity.Properties.Simplex("Id", DataType.Int32, false).Alias = alias;
			mapping.Entities.Add(entity);
			mapping.Entities.Add(new DataEntity("Shop", "Store"));
			return mapping;
		}
	}

	private sealed class Host(IServiceProvider services, string directory) : ApplicationContext(services)
	{
		public override string ApplicationPath => directory;
	}

	private sealed class Initializer : IApplicationInitializer
	{
		public Mapping Orders { get; private set; }
		public void Initialize(IApplicationContext context) => this.Orders = Mapping.Get("Retail.Orders");
	}

	private sealed class StoreLoader : Mapping.Loader
	{
		public int Calls { get; private set; }

		protected override IEnumerable<Result> OnLoad()
		{
			this.Calls++;
			var store = new DataEntity("Shop", "Store");
			store.Properties.Simplex("Id", DataType.Int32, false);
			yield return new("Retail.Orders", "store", [store], [new DataCommand("Shop", "Read")]);
		}
	}

	private sealed class Row
	{
		public int Id { get; set; }
	}

	private sealed class OrderService(IServiceProvider services) : DataServiceBase<Row>("Shop.Order", services);
}
