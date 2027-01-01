using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

[Collection(nameof(DataConnectorCollection))]
public sealed class UpdateStatementBuilderTest
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task NestedUpdate_UsesParentTarget(bool indirect)
	{
		await using var access = CreateAccess();
		var root = CreateEntity(access.Mapping, "Order");
		var store = CreateEntity(access.Mapping, "Store");
		var address = CreateEntity(access.Mapping, "Address");
		address.Properties.Simplex("Name", DataType.String, 50, true);
		Link(store, "Address", "Address");

		if(indirect)
			Link(CreateEntity(access.Mapping, "Bridge"), "Target", "Store");

		Link(root, "Current", indirect ? "Bridge:Target" : "Store");
		var data = new Dictionary<string, object>
		{
			["Current"] = new Dictionary<string, object>
			{
				["Address"] = new Dictionary<string, object> { ["Name"] = "North" },
			},
		};

		var statement = await BuildAsync(access, data, "Current{Address{Name}}", true);
		var parent = Assert.Single(statement.From.OfType<JoinClause>(), join => ((TableIdentifier)join.Target).Entity == store);
		var child = Assert.IsType<JoinClause>(statement.From["Current.Address"]);
		var link = Assert.IsType<BinaryExpression>(Assert.Single(child.Conditions));
		Assert.Same(parent, Assert.IsType<FieldIdentifier>(link.Right).Table);
		Assert.Same(child.Target, Assert.Single(statement.Fields).Field.Table);
		Assert.Equal([root, store, address], statement.Tables.Select(table => table.Entity));
	}

	[Fact]
	public async Task IndirectUpdate_MatchesCompositeKeysOnTarget()
	{
		await using var access = CreateAccess();
		var root = CreateEntity(access.Mapping, "Order");
		root.Properties.Simplex("TenantId", DataType.Int32, false);
		root.Properties.Simplex("Amount", DataType.Int32, false);
		var payment = CreateEntity(access.Mapping, "Payment");
		payment.Properties.Simplex("TenantId", DataType.Int32, false).Alias = "tenant_bridge";
		payment.Properties.Simplex("BranchId", DataType.Int32, false);
		var branch = new DataEntity(null, "Branch");
		branch.Properties.Simplex("TenantId", DataType.Int32, false).Alias = "tenant_target";
		branch.Properties.Simplex("BranchId", DataType.Int32, false).Alias = "branch_target";
		branch.Properties.Simplex("Name", DataType.String, 50, true).Alias = "DisplayName";
		branch.SetKey("TenantId", "BranchId");
		access.Mapping.Entities.Add(branch);
		var current = root.Properties.Complex("Current", "Payment:Branch", false);
		current.Links = [new(current, "TenantId")];
		var target = payment.Properties.Complex("Branch", "Branch", false);
		target.Links = [new(target, "TenantId"), new(target, "BranchId")];
		var data = new Dictionary<string, object>
		{
			["Amount"] = 12,
			["Current"] = new Dictionary<string, object> { ["TenantId"] = 3, ["BranchId"] = 8, ["Name"] = "North" },
		};

		var statement = await BuildAsync(access, data, "Amount,Current{TenantId,BranchId,Name}", true);
		var table = Assert.Single(statement.Tables, item => item.Entity == branch);
		var where = Assert.IsType<ConditionExpression>(statement.Where);
		var keys = where.OfType<BinaryExpression>().Select(item => item.Left).OfType<FieldIdentifier>().Where(field => field.Table == table).ToArray();
		Assert.Equal(["tenant_target", "branch_target"], keys.Select(field => field.Name));
		Assert.Same(branch.Properties["TenantId"], keys[0].Token.Property);
		Assert.Same(branch.Properties["BranchId"], keys[1].Token.Property);
		Assert.Equal("DisplayName", Assert.Single(statement.Fields, item => item.Field.Table == table).Field.Name);

		var bridge = Assert.IsType<JoinClause>(statement.From["Current"]);
		var condition = Assert.IsType<BinaryExpression>(Assert.Single(bridge.Conditions));
		Assert.Equal("tenant_bridge", Assert.IsType<FieldIdentifier>(condition.Left).Name);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task IndirectUpdate_RejectsStandaloneOrImmutableIntermediate(bool multiple)
	{
		await using var access = CreateAccess();
		var root = CreateEntity(access.Mapping, "Order");
		root.Properties.Simplex("Value", DataType.Int32, false);
		var bridge = CreateEntity(access.Mapping, "Bridge");
		var store = CreateEntity(access.Mapping, "Store");
		store.Properties.Simplex("Name", DataType.String, 50, true);
		var target = bridge.Properties.Complex("Target", "Store", immutable: multiple);
		target.Links = [new(target, "Id")];
		Link(root, "Current", "Bridge:Target");
		var data = new Dictionary<string, object>
		{
			["Value"] = 17,
			["Current"] = new Dictionary<string, object> { ["Name"] = "North" },
		};

		await Assert.ThrowsAsync<DataException>(() => BuildAsync(access, data, "Value,Current{Name}", multiple));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task IndirectCollectionUpdate_RejectsWritesToBridge(bool multiple)
	{
		await using var access = CreateAccess();
		var root = CreateEntity(access.Mapping, "Order");
		root.Properties.Simplex("Value", DataType.Int32, false);
		var bridge = CreateEntity(access.Mapping, "Bridge");
		var store = CreateEntity(access.Mapping, "Store");
		store.Properties.Simplex("Name", DataType.String, 50, true);
		Link(bridge, "Target", "Store");
		var stores = root.Properties.Complex("Stores", "Bridge:Target", false, DataAssociationMultiplicity.Many);
		stores.Links = [new(stores, "Id")];
		var data = new Dictionary<string, object>
		{
			["Value"] = 17,
			["Stores"] = new[] { new Dictionary<string, object> { ["Name"] = "North" } },
		};

		await Assert.ThrowsAsync<DataException>(() => BuildAsync(access, data, "Value,Stores{Name}", multiple));
	}

	[Fact]
	public async Task StandaloneUpdate_ResolvesSameNamedAnchorsFromTheirOwnParents()
	{
		await using var access = CreateAccess();
		var root = CreateEntity(access.Mapping, "Order");
		root.Properties.Simplex("Value", DataType.Int32, false);
		var store = CreateEntity(access.Mapping, "Store");
		CreateEntity(access.Mapping, "Customer");
		Link(root, "Customer", "Customer");
		Link(root, "At", "Store");
		Link(store, "Customer", "Customer");

		var child = CreateEntity(access.Mapping, "Result");
		child.Properties.Simplex("StoreCustomerId", DataType.Int32, false);
		child.Properties.Simplex("Value", DataType.Int32, false);
		var result = root.Properties.Complex("Result", child.Name, false);
		result.Links = [new(result, "Id", "Customer.Id"), new(result, "StoreCustomerId", "At.Customer.Id")];
		var data = new Dictionary<string, object>
		{
			["Value"] = 17,
			["Result"] = new Dictionary<string, object> { ["Value"] = 3 },
		};

		var statement = await BuildAsync(access, data, "Value,Result{Value}", false);
		var fields = statement.Returning.Members.Select(member => member.Field.Table).ToArray();
		Assert.Equal(2, fields.Length);
		Assert.Contains(statement.From["Customer"], fields);
		Assert.Contains(statement.From["At.Customer"], fields);
		Assert.Same(child, Assert.IsType<UpdateStatement>(Assert.Single(statement.Slaves)).Table.Entity);
	}

	private static DataAccessor CreateAccess()
	{
		var access = new DataAccessor("Updates", new DataAccessOptions(mapping: new Mapping()));
		access.Provider.Multiplexer = new Multiplexer(new DataConnectorTest.DataSourceMocker());
		return access;
	}

	private static DataEntity CreateEntity(Mapping mapping, string name)
	{
		var entity = new DataEntity(null, name);
		entity.Properties.Simplex("Id", DataType.Int32, false);
		entity.SetKey("Id");
		mapping.Entities.Add(entity);
		return entity;
	}

	private static void Link(DataEntity parent, string name, string port)
	{
		var navigation = parent.Properties.Complex(name, port, false);
		navigation.Links = [new(navigation, "Id")];
	}

	private static async Task<UpdateStatement> BuildAsync(DataAccessor access, object data, string members, bool multiple)
	{
		var cancellation = TestContext.Current.CancellationToken;
		var schema = new SchemaParser(access.Mapping).Parse("Order", members, data.GetType());
		using var context = new DataUpdateContext(access, "Order", data, Condition.Equal("Id", 1), schema);
		await using var session = context.Session;
		return Assert.IsType<UpdateStatement>(await new Builder(multiple).BuildAsync(context, cancellation).SingleAsync(cancellation));
	}

	private sealed class Builder(bool multiple) : UpdateStatementBuilder
	{
		protected override bool CanUpdateMultiple(DataUpdateContext context) => multiple;
	}

	private sealed class Multiplexer(IDataSource source) : IDataMultiplexer
	{
		public IDataSourceProvider Provider => throw new NotSupportedException();
		public IDataSourceSelector Selector => throw new NotSupportedException();
		public IDataSource GetSource(IDataAccessContextBase context) => source;
	}
}
