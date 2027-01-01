using System;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

[Collection(nameof(DataConnectorCollection))]
public sealed class TableIdentifierExtensionTest
{
	[Fact]
	public void ReduceFollowsDeclaredAssociations()
	{
		var mapping = CreateMapping();
		var order = mapping.Entities["Shop.Order"];
		var table = new TableIdentifier(order);
		var id = mapping.Entities["People.Customer"].Properties["Id"];
		order.Properties.Complex("Customer", "People.Customer");
		order.Properties.Complex("Other", "Link:Target");
		order.Properties.Complex("Parent", "Order");
		Assert.Same(id, table.Reduce("Customer.Id").Property);
		Assert.Same(id, table.Reduce("Owner.Id").Property);
		Assert.Same(id, table.Reduce("Other.Id").Property);
		Assert.Same(id, table.Reduce("Parent.Parent.Owner.Id").Property);
	}

	[Fact]
	public void ReducePreservesInheritanceJoins()
	{
		var mapping = new Mapping();
		var parent = new DataEntity("Shop", "Base");
		var child = new DataEntity("Shop", "Order", "Base");
		parent.Property("Id", DataType.Int32).Property("Title", DataType.String);
		child.Property("Id", DataType.Int32);
		parent.SetKey("Id");
		child.SetKey("Id");
		mapping.Entities.Add(parent);
		mapping.Entities.Add(child);

		var statement = new SelectStatement(child);
		var source = statement.From("Title", new Aliaser(), null, out var field);
		var join = Assert.IsType<JoinClause>(source);
		Assert.Same(parent, Assert.IsType<TableIdentifier>(join.Target).Entity);
		Assert.Same(parent.Properties["Title"], field);
		Assert.Single(join.Conditions);
	}

	[Fact]
	public void ReduceStopsAtProjectedValues()
	{
		var mapping = CreateMapping();
		var order = mapping.Entities["Shop.Order"];
		var table = new TableIdentifier(order);
		var direct = order.Properties.Complex("CustomerId", "People.Customer:Id");
		mapping.Entities["Shop.Link"].Properties.Complex("Identifier", "People.Customer:Id");
		var indirect = order.Properties.Complex("OwnerId", "Link:Identifier");

		Assert.Same(direct, table.Reduce("CustomerId").Property);
		Assert.Same(indirect, table.Reduce("OwnerId").Property);
		Assert.True(table.Reduce("CustomerId.Id").IsFailed);
		Assert.True(table.Reduce("OwnerId.Id").IsFailed);
	}

	[Fact]
	public void ReduceUsesTheSamePortRulesAsMetadata()
	{
		var mapping = CreateMapping();
		var order = mapping.Entities["Shop.Order"];
		var table = new TableIdentifier(order);
		var parent = new DataEntity("Shop", "Base");
		parent.Properties.Complex("Inherited", "People.Customer");
		mapping.Entities.Add(parent);
		mapping.Entities["Shop.Link"].BaseName = "Base";
		order.Properties.Complex("InheritedOwner", "Link:Inherited");
		order.Properties.Complex("Dotted", "Link:Target.Id");
		order.Properties.Complex("Cycle", "Link:Back");
		mapping.Entities["Shop.Link"].Properties.Complex("Back", "Order:Cycle");

		Assert.Throws<KeyNotFoundException>(() => table.Reduce("InheritedOwner.Id"));
		Assert.Throws<KeyNotFoundException>(() => table.Reduce("Dotted.Id"));
		Assert.Throws<DataException>(() => table.Reduce("Cycle.Id"));
	}

	[Theory]
	[InlineData("Shop.Order", "Owner")]
	[InlineData("Shop.Link", "Target")]
	[InlineData("Shop.Account", "Customer")]
	public async Task DeleteRejectsImmutableAssociationsAsync(string name, string member)
	{
		var mapping = CreateMapping();
		mapping.Entities[name].Properties[member].Immutable = true;
		var driver = new DataConnectorTest.DataDriverMocker();
		await using var access = new DataAccessor("Sales", new DataAccessOptions(mapping: mapping));
		access.Provider.Multiplexer = new Multiplexer(new DataConnectorTest.DataSourceMocker(driver));
		var schema = new SchemaParser(mapping).Parse("Shop.Order", "Owner{Id}", typeof(object));
		using var context = new DataDeleteContext(access, "Shop.Order", Condition.Equal("Id", 1), schema);
		await using var session = context.Session;
		await using var statements = new DeleteStatementBuilder().BuildAsync(context).GetAsyncEnumerator(TestContext.Current.CancellationToken);
		await Assert.ThrowsAsync<DataException>(() => statements.MoveNextAsync().AsTask());
		Assert.Empty(driver.Commands);
	}

	private static Mapping CreateMapping()
	{
		var mapping = new Mapping("Sales");
		var order = new DataEntity("Shop", "Order");
		var link = new DataEntity("Shop", "Link");
		var account = new DataEntity("Shop", "Account");
		var customer = new DataEntity("People", "Customer");
		order.Property("Id", DataType.Int32);
		link.Property("Id", DataType.Int32);
		account.Property("Id", DataType.Int32);
		customer.Property("Id", DataType.Int32);
		var owner = order.Properties.Complex("Owner", "Link:Target", false);
		var target = link.Properties.Complex("Target", "Account:Customer", false);
		var related = account.Properties.Complex("Customer", "People.Customer", false);
		owner.Links = [new(owner, "Id")];
		target.Links = [new(target, "Id")];
		related.Links = [new(related, "Id")];
		mapping.Entities.Add(order);
		mapping.Entities.Add(link);
		mapping.Entities.Add(account);
		mapping.Entities.Add(customer);
		return mapping;
	}

	private sealed class Multiplexer(IDataSource source) : IDataMultiplexer
	{
		public IDataSourceProvider Provider => throw new NotSupportedException();
		public IDataSourceSelector Selector => throw new NotSupportedException();
		public IDataSource GetSource(IDataAccessContextBase context) => source;
	}
}
