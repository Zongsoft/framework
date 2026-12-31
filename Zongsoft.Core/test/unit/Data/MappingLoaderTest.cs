using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Services;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Tests;

[Collection(MappingCollection.Name)]
public class MappingLoaderTest
{
	[Fact]
	public void SnapshotOrdersDistinctInstancesAndGroupsResults()
	{
		var first = new Loader(() => [new(" Orders ", "first", [new DataEntity("Shop", "Order")])], 1);
		var second = new Loader(() => [new("orders", "second", commands: [new DataCommand("Shop", "Daily")])], 1);
		var early = new Loader(() => [new("Payments", "payments"), new(" ", "default")]);
		Mapping.Loader[] input = [first, early, first, second];
		var enumerations = 0;
		var loaders = new Mapping.LoaderCollection(Enumerate());
		input[0] = null;

		Assert.Equal(1, enumerations);
		Assert.Equal(3, loaders.Count);
		Assert.Equal([early, first, second], loaders.ToArray());
		Assert.Equal(0, first.Calls);
		Assert.Null(loaders.GetMapping("Shop"));
		var orders = loaders.GetMapping("ORDERS");
		Assert.Equal("Orders", orders.Name);
		Assert.Same(orders, ((IServiceProvider<Mapping>)loaders).GetService(" orders "));
		Assert.Same(orders, orders.Entities["Shop.Order"].Mapping);
		Assert.Same(orders, orders.Commands["Shop.Daily"].Mapping);
		Assert.NotSame(orders, loaders.GetMapping("Payments"));
		Assert.Same(loaders.GetMapping(), loaders.GetMapping(" "));
		Assert.Empty(loaders.GetMapping().Entities);
		Assert.NotSame(loaders.GetMapping(), new Mapping.LoaderCollection().GetMapping());
		Assert.Equal(1, first.Calls);
		Assert.Equal(1, early.Calls);
		Assert.Equal(1, second.Calls);
		Assert.NotSame(orders, new Mapping.LoaderCollection(first).GetMapping("orders"));
		Assert.Equal(2, first.Calls);
		Assert.Throws<ArgumentNullException>(() => new Mapping.LoaderCollection((IEnumerable<Mapping.Loader>)null));
		Assert.Throws<ArgumentNullException>(() => new Mapping.LoaderCollection(input));

		IEnumerable<Mapping.Loader> Enumerate()
		{
			enumerations++;
			foreach(var loader in input)
				yield return loader;
		}
	}

	[Fact]
	public async Task ConcurrentLookupsShareOneCompleteAssembly()
	{
		var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		using var release = new ManualResetEventSlim();
		var cancellation = TestContext.Current.CancellationToken;
		var source = new Loader(Load);
		var loaders = new Mapping.LoaderCollection(source);
		var requests = Enumerable.Range(0, 16).Select(i => Task.Run(() => loaders.GetMapping(i % 2 == 0 ? "A" : "B"), cancellation)).ToArray();
		await started.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellation);

		try
		{
			Assert.All(requests, request => Assert.False(request.IsCompleted));
		}
		finally
		{
			release.Set();
		}

		var results = await Task.WhenAll(requests);
		Assert.Equal(1, source.Calls);
		Assert.NotSame(results[0], results[1]);
		Assert.All(results, (mapping, index) => Assert.Same(results[index % 2], mapping));

		IEnumerable<Mapping.Loader.Result> Load()
		{
			yield return new("A", "first");
			started.SetResult();
			Assert.True(release.Wait(TimeSpan.FromSeconds(10), cancellation));
			yield return new("B", "second");
		}
	}

	[Fact]
	public void FailedEnumerationDiscardsEveryMappingAndReentryFails()
	{
		bool fail = true;
		var first = new Loader(() => [new("A", "first", commands: [new DataCommand(null, "Query")])]);
		var second = new Loader(Load);
		var loaders = new Mapping.LoaderCollection(first, second);
		Assert.IsType<FormatException>(Assert.Throws<DataException>(() => loaders.GetMapping("A")).InnerException);
		fail = false;
		Assert.Single(loaders.GetMapping("A").Commands);
		Assert.Single(loaders.GetMapping("B").Entities);
		Assert.Equal(2, first.Calls);
		Assert.Equal(2, second.Calls);

		Mapping.LoaderCollection circular = null;
		circular = new(new Loader(() =>
		{
			circular.GetMapping("A");
			return [];
		}));
		Assert.IsType<InvalidOperationException>(Assert.Throws<DataException>(() => circular.GetMapping()).InnerException);

		IEnumerable<Mapping.Loader.Result> Load()
		{
			yield return new("B", "second", [new DataEntity(null, "Payment")]);
			if(fail)
				throw new FormatException();
		}
	}

	[Fact]
	public void OwnershipSurvivesRemovalAndOnlyWinnersAreBound()
	{
		var mapping = new Mapping("One");
		var other = new Mapping("One");
		var entity = new DataEntity(null, "Row");
		var candidate = new DataEntity(null, "Row");
		var temporary = new DataEntityCollection { entity };
		Assert.Null(temporary["Row"].Mapping);
		Assert.Same(entity, mapping.Entities.GetOrAdd(entity));
		Assert.False(mapping.Entities.TryAdd(candidate));
		Assert.Same(entity, mapping.Entities.GetOrAdd(candidate));
		Assert.Null(candidate.Mapping);
		Assert.True(mapping.Entities.Remove("Row"));
		Assert.Same(mapping, entity.Mapping);
		Assert.Throws<InvalidOperationException>(() => other.Entities.Add(entity));
		Assert.Empty(other.Entities);
		var command = mapping.Commands.Script("SQLite", "SELECT 1");
		Assert.Same(mapping, command.Mapping);
		Assert.True(mapping.Commands.Remove(command.QualifiedName));
		Assert.Throws<InvalidOperationException>(() => other.Commands.GetOrAdd(command));
		Assert.Empty(other.Commands);
	}

	[Fact]
	public void PropertiesKeepTheirBoundOwner()
	{
		var first = new Mapping("Sales");
		var second = new Mapping("Sales");
		var source = new DataEntity(null, "Order");
		var target = new DataEntity(null, "Order");
		first.Entities.Add(source);
		second.Entities.Add(target);
		first.Entities.Add(new DataEntity(null, "Customer"));
		second.Entities.Add(new DataEntity(null, "Customer"));
		var customer = source.Properties.Complex("Customer", "Customer");
		var id = source.Properties.Simplex("Id", DataType.Int32, false);
		Assert.Same(first.Entities["Customer"], customer.Foreign);
		Assert.Throws<InvalidOperationException>(() => target.Properties.Add(customer));
		Assert.Throws<InvalidOperationException>(() => target.Properties.TryAdd(id));
		Assert.Throws<InvalidOperationException>(() => target.Properties.GetOrAdd(customer));
		Assert.Throws<InvalidOperationException>(() => target.Properties.Replace(id));
		Assert.Empty(target.Properties);
		Assert.Same(source, id.Entity);
		Assert.Same(source, customer.Entity);
		Assert.Same(first.Entities["Customer"], customer.Foreign);
		Assert.True(source.Properties.Remove("Id"));
		Assert.Throws<InvalidOperationException>(() => target.Properties.Add(id));
		source.Properties.Add(id);
		Assert.Same(id, source.Properties["Id"]);
	}

	[Fact]
	public void TemporaryDefinitionsCannotPublishSharedProperties()
	{
		var source = new DataEntity(null, "Order");
		var target = new DataEntity(null, "Order");
		var id = source.Properties.Simplex("Id", DataType.Int32, false);
		target.Properties.Add(id);
		new Mapping("First").Entities.Add(target);
		var second = new Mapping("Second");
		Assert.Throws<InvalidOperationException>(() => second.Entities.Add(source));
		Assert.Empty(second.Entities);
		Assert.Null(source.Mapping);
	}

	[Fact]
	public void GetTargetFollowsNavigationWithinEachMapping()
	{
		Assert.Throws<ArgumentNullException>("property", () => DataEntityPropertyUtility.GetTarget(null));

		var first = Create();
		var second = Create();
		Assert.Same(first.Entity.Mapping.Entities["Customer"], first.GetTarget());
		Assert.Same(second.Entity.Mapping.Entities["Customer"], second.GetTarget());
		Assert.NotSame(first.GetTarget(), second.GetTarget());

		static IDataEntityComplexProperty Create()
		{
			var mapping = new Mapping("Sales");
			var order = new DataEntity(null, "Order");
			var bridge = new DataEntity(null, "Bridge");
			var account = new DataEntity(null, "Account");
			var customer = new DataEntity(null, "Customer");
			var direct = account.Properties.Complex("Owner", "Customer");
			bridge.Properties.Complex("Target", "Account:Owner");
			var current = order.Properties.Complex("Current", "Bridge:Target");
			mapping.Entities.Add(order);
			mapping.Entities.Add(bridge);
			mapping.Entities.Add(account);
			mapping.Entities.Add(customer);
			Assert.Same(customer, direct.GetTarget());
			return current;
		}
	}

	[Fact]
	public void GetTargetRejectsManualNavigationCycles()
	{
		var mapping = new Mapping();
		var parent = new DataEntity(null, "Parent");
		var child = new DataEntity(null, "Child");
		var children = parent.Properties.Complex("Children", "Child:Parent");
		child.Properties.Complex("Parent", "Parent:Children");
		mapping.Entities.Add(parent);
		mapping.Entities.Add(child);
		Assert.Throws<DataException>(() => children.GetTarget());
	}

	[Fact]
	public void AnchorsResolveTheTerminalEntityInTheirOwnMapping()
	{
		var order = new DataEntity(null, "Order");
		var bridge = new DataEntity(null, "Bridge");
		var customer = new DataEntity(null, "Customer");
		var address = new DataEntity(null, "Address");
		var id = customer.Properties.Simplex("Id", DataType.Int32, false);
		address.Property("CustomerId", DataType.Int32);
		bridge.Properties.Complex("Target", "Customer");
		var current = order.Properties.Complex("Current", "Bridge:Target");
		var extension = new DataEntity(null, "Order");
		var location = extension.Properties.Complex("Location", "Address");
		location.Links = [new(location, "CustomerId", "Current.Id")];
		var loaders = new Mapping.LoaderCollection(new Loader(() => [
			new("Sales", "first", [order, bridge, customer, address]),
			new("Sales", "second", [extension]),
		]));
		var mapping = loaders.GetMapping("Sales");
		Assert.Same(mapping.Entities["Order"], location.Entity);
		var anchors = location.Links[0].GetAnchors();
		Assert.Same(current, anchors[0]);
		Assert.Same(id, anchors[1]);
	}

	[Theory]
	[InlineData(DataAssociationConstraintActor.Principal, "ForeignId")]
	[InlineData(DataAssociationConstraintActor.Foreign, "ParentId")]
	[InlineData(DataAssociationConstraintActor.Principal, "Children")]
	[InlineData(DataAssociationConstraintActor.Foreign, "Parent")]
	public void InvalidConstraintsPreventPublicationAndAllowRetry(DataAssociationConstraintActor actor, string name)
	{
		var loader = new Loader(Load);
		var loaders = new Mapping.LoaderCollection(loader);
		Assert.Throws<DataException>(() => loaders.GetMapping());
		name = actor == DataAssociationConstraintActor.Principal ? "ParentId" : "ForeignId";
		Assert.Equal(2, loaders.GetMapping("Sales").Entities.Count);
		Assert.Equal(2, loader.Calls);

		IEnumerable<Mapping.Loader.Result> Load()
		{
			var parent = new DataEntity(null, "Parent");
			var child = new DataEntity(null, "Child");
			parent.Property("ParentId", DataType.Int32);
			child.Property("ForeignId", DataType.Int32);
			child.Properties.Complex("Parent", "Parent");
			var children = parent.Properties.Complex("Children", "Child");
			children.Constraints = [new(name, actor, null)];
			yield return new("Sales", "orders", [parent, child]);
		}
	}

	[Fact]
	public void MergedDefinitionPreservesKeyOrder()
	{
		var first = new DataEntity("Sales", "Daily");
		first.Property("A", DataType.Int32);
		var second = new DataEntity("Sales", "Daily");
		second.Property("A", DataType.Int32).Property("B", DataType.Int32).SetKey("b", "a");
		var loaders = new Mapping.LoaderCollection(new Loader(() => [
			new("Shop", "first", [first]),
			new("Shop", "second", [second]),
		]));

		var entity = loaders.GetMapping("Shop").Entities["Sales.Daily"];

		Assert.Same(entity.Properties["B"], entity.Key[0]);
		Assert.Same(entity.Properties["A"], entity.Key[1]);
	}

	[Fact]
	public void MergedKeysKeepExistingMembersAndBindFinalInstances()
	{
		var first = new DataEntity("Sales", "Daily");
		first.Property("A", DataType.Int32).Property("C", DataType.Int32).SetKey("C", "A");
		var second = new DataEntity("Sales", "Daily");
		second.Property("a", DataType.Int32).Property("B", DataType.Int32).Property("D", DataType.Int32).SetKey("D", "A", "B");
		var loaders = new Mapping.LoaderCollection(new Loader(() => [
			new("Shop", "first", [first]),
			new("Shop", "second", [second]),
		]));

		var entity = loaders.GetMapping("Shop").Entities["Sales.Daily"];

		Assert.Same(first, entity);
		Assert.Equal(4, entity.Key.Length);
		Assert.Same(first.Properties["C"], entity.Key[0]);
		Assert.Same(first.Properties["A"], entity.Key[1]);
		Assert.NotSame(second.Properties["a"], entity.Key[1]);
		Assert.Same(second.Properties["D"], entity.Key[2]);
		Assert.Same(second.Properties["B"], entity.Key[3]);
		Assert.All(entity.Key, member =>
		{
			Assert.Same(entity, member.Entity);
			Assert.Same(entity.Properties[member.Name], member);
			Assert.True(member.IsPrimaryKey);
		});

		entity.SetKey("D");

		Assert.Same(entity.Properties["D"], Assert.Single(entity.Key));
		Assert.False(first.Properties["A"].IsPrimaryKey());
		Assert.False(first.Properties["B"].IsPrimaryKey());
	}

	[Theory]
	[InlineData("base")]
	[InlineData("jump")]
	[InlineData("foreign")]
	[InlineData("anchor")]
	[InlineData("command")]
	[InlineData("missing")]
	public void InvalidDefinitionsPreventPublication(string kind)
	{
		var parent = new DataEntity(null, "Parent");
		var child = new DataEntity(null, "Child");
		parent.Properties.Simplex("Id", DataType.Int32, false);
		child.Properties.Simplex("Id", DataType.Int32, false);

		if(kind == "base")
		{
			parent.BaseName = "Child";
			child.BaseName = "Parent";
		}
		else if(kind == "jump")
		{
			parent.Properties.Complex("Children", "Child:Parent");
			child.Properties.Complex("Parent", "Parent:Children");
		}
		else
		{
			var owner = child.Properties.Complex("Parent", kind == "missing" ? "Other" : "Parent");
			owner.Links = [new(owner, kind == "foreign" ? "Unknown" : "Id", kind == "anchor" ? "Unknown" : "Id")];
		}

		var loaders = new Mapping.LoaderCollection(new Loader(() => [
			new(null, "default", [new DataEntity(null, "Other")]),
			new("A", "one", [parent, child], [new DataCommand(null, "Read")]),
			new("A", "two", commands: kind == "command" ? [new DataCommand(null, "Read")] : []),
		]));
		Assert.Throws<DataException>(() => loaders.GetMapping());
	}

	private sealed class Loader(Func<IEnumerable<Mapping.Loader.Result>> load, int priority = 0) : Mapping.Loader(priority)
	{
		private int _calls;
		public int Calls => _calls;

		protected override IEnumerable<Result> OnLoad()
		{
			Interlocked.Increment(ref _calls);
			return load();
		}
	}
}
