using System.Linq;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

public class JoinClauseTest
{
	[Theory]
	[InlineData(3)]
	[InlineData(1)]
	[InlineData(2)]
	public void IndirectNavigation(int reused)
	{
		var mapping = new Mapping();
		var order = CreateEntity(mapping, "Order");
		var link = CreateEntity(mapping, "Link");
		var other = CreateEntity(mapping, "Other");
		var user = CreateEntity(mapping, "User");
		user.Property("Nickname", DataType.String);
		var owner = Associate(order, "Owner", "Link:Contact");
		Associate(link, "Contact", "Other:User");
		Associate(other, "User", "User");

		var statement = new SelectStatement(order);
		var aliaser = new Aliaser();
		var first = statement.Join(aliaser, statement.Table, owner);
		Assert.Equal("Owner-Contact-User", first.Name);
		Assert.Same(user, Assert.IsType<TableIdentifier>(first.Target).Entity);
		Assert.Equal("T3", first.Alias);
		var joins = statement.From.OfType<JoinClause>().ToArray();
		Assert.Equal(["Owner", "Owner-Contact", "Owner-Contact-User"], joins.Select(join => join.Name));

		for(int i = joins.Length - 1; i >= reused; i--)
			statement.From.Remove(joins[i]);

		var target = statement.Join(aliaser, statement.Table, owner);
		if(reused == joins.Length)
			Assert.Same(first, target);

		for(int i = 0; i < reused; i++)
			Assert.Same(joins[i], statement.From[i + 1]);

		Assert.Same(target, statement.From("Owner.Nickname", aliaser, null, out var property));
		Assert.Same(user.Properties["Nickname"], property);
		Assert.Same(user, Assert.IsType<TableIdentifier>(target.Target).Entity);
		Assert.Equal(4, statement.From.Count);
		Assert.All(statement.From.OfType<JoinClause>(), join => Assert.Single(join.Conditions));
		Assert.Same(statement.From[2], GetAnchor(target));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RelativeAnchor(bool subquery)
	{
		var mapping = new Mapping();
		var order = CreateEntity(mapping, "Order");
		var address = CreateEntity(mapping, "Address");
		CreateEntity(mapping, "User");
		var person = CreateEntity(mapping, "Person");
		CreateEntity(mapping, "Link");
		Associate(order, "Customer", "User");
		Associate(order, "At", "Address");
		Associate(address, "Customer", "Person");
		Associate(address, "Destination", "Link", "Customer.Id", subquery);

		var statement = new SelectStatement(order);
		var aliaser = new Aliaser();
		var customer = statement.From("Customer.Id", aliaser, null, out _);
		ISource anchor;

		if(subquery)
		{
			var exists = Assert.IsType<UnaryExpression>(statement.Where(Condition.Exists("At.Destination"), aliaser));
			var query = Assert.IsAssignableFrom<SelectStatement>(exists.Operand);
			anchor = GetAnchor(Assert.IsType<ConditionExpression>(query.Where));
		}
		else
		{
			var destination = statement.From("At.Destination.Id", aliaser, null, out _);
			anchor = GetAnchor(Assert.IsType<JoinClause>(destination));
		}

		Assert.NotSame(customer, anchor);
		Assert.Same(statement.From["At.Customer"], anchor);
		Assert.Same(person, Assert.IsType<TableIdentifier>(Assert.IsType<JoinClause>(anchor).Target).Entity);
		Assert.Same(anchor, statement.From("At.Customer.Id", aliaser, null, out _));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AnchorAfterIndirectNavigation(bool explicitFirst)
	{
		var mapping = new Mapping();
		var order = CreateEntity(mapping, "Order");
		var link = CreateEntity(mapping, "Link");
		var other = CreateEntity(mapping, "Other");
		var user = CreateEntity(mapping, "User");
		CreateEntity(mapping, "Person");
		Associate(order, "Owner", "Link:Contact");
		Associate(link, "Contact", "Other:User");
		Associate(other, "User", "User");
		Associate(user, "Customer", "Person");
		Associate(user, "Destination", "Link", "Customer.Id");
		var query = new SelectStatement(order);
		var aliaser = new Aliaser();

		if(explicitFirst)
			query.From("Owner.Customer.Id", aliaser, null, out _);

		var destination = query.From("Owner.Destination.Id", aliaser, null, out _);
		var customer = query.From("Owner.Customer.Id", aliaser, null, out _);
		Assert.Same(customer, GetAnchor(Assert.IsType<JoinClause>(destination)));
		Assert.Same(query.From["Owner.Customer"], customer);
		Assert.Same(query.From["Owner-Contact-User"], GetAnchor(Assert.IsType<JoinClause>(customer)));
		Assert.Equal(6, query.From.Count);
	}

	[Fact]
	public void IntermediateAnchorHasItsOwnSource()
	{
		var mapping = new Mapping();
		var order = CreateEntity(mapping, "Order");
		var link = CreateEntity(mapping, "Link");
		var other = CreateEntity(mapping, "Other");
		var user = CreateEntity(mapping, "User");
		var referrer = CreateEntity(mapping, "Referrer");
		var person = CreateEntity(mapping, "Person");
		user.Property("Nickname", DataType.String);
		Associate(order, "Owner", "Link:Contact");
		Associate(link, "Customer", "Referrer");
		Associate(link, "Contact", "Other:User", "Customer.Id");
		Associate(other, "User", "User");
		Associate(user, "Customer", "Person");

		var query = new SelectStatement(order);
		var aliaser = new Aliaser();
		query.From("Owner.Nickname", aliaser, null, out _);
		var customer = query.From("Owner.Customer.Id", aliaser, null, out var property);
		var source = GetAnchor(Assert.IsType<JoinClause>(query.From["Owner-Contact"]));
		Assert.Same(referrer, Assert.IsType<TableIdentifier>(Assert.IsType<JoinClause>(source).Target).Entity);
		Assert.Same(person, Assert.IsType<TableIdentifier>(Assert.IsType<JoinClause>(customer).Target).Entity);
		Assert.Same(person.Properties["Id"], property);
		Assert.Same(query.From["Owner.Customer"], customer);
	}

	[Fact]
	public void CircularAnchors()
	{
		var mapping = new Mapping();
		var entity = CreateEntity(mapping, "Node");
		var first = Associate(entity, "First", "Node", "Second.Id");
		Associate(entity, "Second", "Node", "First.Id");
		var statement = new SelectStatement(entity);
		var aliaser = new Aliaser();
		Assert.Throws<DataException>(() => statement.Join(aliaser, statement.Table, first));
		Assert.Single(statement.From);

		var parent = Associate(entity, "Parent", "Node");
		var branch = entity.Properties.Complex("Branch", "Node");
		branch.Links = [new(branch, "Id", "Parent.Id"), new(branch, "Id", "Parent.Parent.Id")];
		var result = statement.Join(aliaser, statement.Table, branch);
		Assert.Equal(2, result.Conditions.Count);
		Assert.Same(statement.From["Parent"], statement.Join(aliaser, statement.Table, parent));
		Assert.Same(statement.From["Parent.Parent"], statement.From("Parent.Parent.Id", aliaser, null, out _));
	}

	[Fact]
	public void CircularNavigation()
	{
		var mapping = new Mapping();
		var entity = CreateEntity(mapping, "Node");
		var parent = Associate(entity, "Parent", "Node:Parent");
		var statement = new SelectStatement(entity);
		Assert.Throws<DataException>(() => statement.Join(new Aliaser(), statement.Table, parent));
		Assert.Single(statement.From);
	}

	private static ISource GetAnchor(JoinClause join) => GetAnchor(join.Conditions);
	private static ISource GetAnchor(ConditionExpression conditions) =>
		Assert.IsType<FieldIdentifier>(Assert.IsType<BinaryExpression>(Assert.Single(conditions)).Right).Table;

	private static DataEntity CreateEntity(Mapping mapping, string name)
	{
		var entity = new DataEntity(null, name);
		entity.Property("Id", DataType.Int32, false);
		entity.SetKey("Id");
		mapping.Entities.Add(entity);
		return entity;
	}

	private static IDataEntityComplexProperty Associate(DataEntity entity, string name, string port, string anchor = "Id", bool many = false)
	{
		var property = entity.Properties.Complex(name, port, false, many ? DataAssociationMultiplicity.Many : DataAssociationMultiplicity.One);
		property.Links = [new(property, "Id", anchor)];
		return property;
	}
}
