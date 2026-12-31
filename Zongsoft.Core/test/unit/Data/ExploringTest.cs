using System;
using System.Data;
using System.Collections.Generic;

using Zongsoft.Data.Exploring;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Tests;

public class ExploringTest
{
	[Fact]
	public void TablatureKeepsKeyOrderAndReferences()
	{
		var fields = new Field[] { new("StoreId", DataType.Int32), new("TradeDate", DataType.Date) };
		var table = new Tablature("Sales", "Posting", fields, ["TradeDate", "StoreId"]);
		Assert.Equal("Sales.Posting", table.QualifiedName);
		Assert.Same(table.Fields[1], table.Key[0]);
		Assert.Same(table.Fields["storeId"], table.Key[1]);
		Assert.Null(table.Fields[0].Sortable);
		Assert.Throws<ArgumentException>("key", () => new Tablature(null, "Bad", fields, ["Missing"]));
		Assert.Throws<ArgumentException>("key", () => new Tablature(null, "Bad", fields, ["StoreId", "STOREID"]));
	}

	[Fact]
	public void ModelProjectionPreservesLabelsRolesAndLogicalLinks()
	{
		var model = new ModelDescriptor { Name = "Posting", Namespace = "Sales", Title = "Postings" };
		var id = new ModelPropertyDescriptor.SimplexPropertyDescriptor
		{
			Name = "StoreId",
			DataType = DataType.Int32,
			Label = "Store",
			Role = ModelPropertyRole.Name,
			Sortable = true,
		};
		model.Properties.Add(id);
		model.Key = [id];
		model.Properties.Add(new ModelPropertyDescriptor.ComplexPropertyDescriptor
		{
			Name = "Store",
			Port = "Store",
			Multiplicity = DataAssociationMultiplicity.One,
		});

		var table = model.ToTablature();
		Assert.Equal("Postings", table.Title);
		var field = Assert.Single(table.Key);
		Assert.Same(table.Fields["StoreId"], field);
		Assert.Equal("Store", field.Title);
		Assert.Equal(ModelPropertyRole.Name, field.Role);
		Assert.True(field.Sortable);
		Assert.Equal("Sales.Store", table.Associations["store"].Target);
		field.Title = "Other";
		Assert.Equal("Store", id.Label);
	}

	[Fact]
	public void EntityProjectionUsesInheritedFieldsAndFinalAssociationTarget()
	{
		var mapping = new Mapping();
		var parent = new DataEntity("Sales", "Document");
		parent.Property("Id", DataType.Int64).SetKey("Id");
		var posting = new DataEntity("Sales", "Posting", "Document");
		posting.Property("Amount", DataType.Decimal);
		posting.Properties.Complex("Owner", "Store:Owner");
		var store = new DataEntity("Sales", "Store");
		store.Properties.Complex("Owner", "User");
		mapping.Entities.Add(parent);
		mapping.Entities.Add(posting);
		mapping.Entities.Add(store);
		mapping.Entities.Add(new DataEntity("Sales", "User"));

		var table = posting.ToTablature();
		Assert.Equal(2, table.Fields.Count);
		Assert.Same(table.Fields["Id"], Assert.Single(table.Key));
		Assert.Equal("Sales.User", table.Associations["Owner"].Target);
	}

	[Fact]
	public void ProcedureSeparatesUnknownAndEmptyResults()
	{
		var command = new DataCommand("Sales", "GetDailyNet", DataCommandMutability.None);
		command.Parameters.Add("Store", DataType.Int32).Alias = "id";
		command.Parameters.Add("Price", DataType.Decimal, ParameterDirection.InputOutput).Value = DBNull.Value;
		var operation = command.ToProcedure();
		Assert.Equal(DataCommandMutability.None, operation.Mutability);
		Assert.Null(operation.Result);
		Assert.False(operation.Parameters["Store"].HasDefaultValue);
		Assert.Equal("id", operation.Parameters[0].Alias);
		Assert.True(operation.Parameters["Price"].HasDefaultValue);
		Assert.Null(operation.Parameters["Price"].DefaultValue);
		Assert.Equal(ParameterDirection.InputOutput, operation.Parameters[1].Direction);
		Assert.Empty(command.ToProcedure([]).Result);
		var column = new Field("NetAmount", DataType.Decimal);
		Assert.Same(column, command.ToProcedure([column]).Result["netamount"]);
		Assert.Throws<ArgumentException>(() => command.ToProcedure([column, new("netamount", DataType.Int32)]));
		Assert.Throws<ArgumentException>("name", () => new Field(" ", DataType.Object));
		Assert.Throws<ArgumentNullException>("name", () => new Field(null, DataType.Object));
	}

	[Fact]
	public void RegisterProcedureRequiresMutability()
	{
		var commands = new Mapping().Commands;
		var script = "SELECT @id";
		var parameter = new Procedure.Parameter("Id", DataType.Int32);
		var unknown = new Procedure([parameter]);
		Assert.Null(unknown.Mutability);
		Assert.Equal("procedure", Assert.Throws<ArgumentNullException>(() => commands.Script("Sample", script, (Procedure)null)).ParamName);
		Assert.Equal("procedure", Assert.Throws<ArgumentException>(() => commands.Script("Sample", script, unknown)).ParamName);
		Assert.Empty(commands);

		var read = commands.Script("Sample", script, new Procedure([parameter]) { Mutability = DataCommandMutability.None });
		Assert.Same(read, commands.Script("Sample", DataCommandMutability.None, script, unknown.Parameters));
		var write = commands.Script("Sample", script, new Procedure([parameter]) { Mutability = DataCommandMutability.Upsert });
		Assert.NotSame(read, write);
		Assert.Equal(DataCommandMutability.Upsert, write.ToProcedure().Mutability);
		Assert.Same(write, commands.Script("Sample", script, write.ToProcedure([])));
	}

	[Fact]
	public void ProbedParametersRegisterWithoutLosingDeclarations()
	{
		var commands = new Mapping().Commands;
		var parameter = new Procedure.Parameter("NetAmount", DataType.Decimal)
		{
			Alias = "amount",
			Precision = 16,
			Scale = 2,
			Nullable = true,
			DefaultValue = null,
		};
		DataCommandParameter converted = parameter;
		Assert.Same(DBNull.Value, converted.Value);
		var operation = new Procedure([parameter]);
		var command = commands.Script("Sample", "SELECT @amount", operation.Parameters);
		Assert.True(command.IsAnonymous);
		Assert.Null(command.ToProcedure().Name);
		Assert.Same(command, commands.Script("Sample", "SELECT @amount", converted));
		var declaration = Assert.Single(command.Parameters);
		Assert.Equal(parameter.Precision, declaration.Precision);
		Assert.Equal(parameter.Scale, declaration.Scale);
		Assert.Equal(parameter.Nullable, declaration.Nullable);
		Assert.Equal("amount", declaration.Alias);
		converted.Scale = 4;
		Assert.Throws<InvalidOperationException>(() => commands.Script("Sample", "SELECT @amount", converted));
		converted.Scale = 2;
		converted.Value = null;
		Assert.Throws<InvalidOperationException>(() => commands.Script("Sample", "SELECT @amount", converted));
	}

	[Fact]
	public void EntityOwnsOrderedKey()
	{
		var entity = new DataEntity(null, "Daily");
		IDataEntity contract = entity;
		var a = entity.Properties.Simplex("A", DataType.Int32, false);
		var b = entity.Properties.Simplex("B", DataType.Int32, false);
		var c = entity.Properties.Simplex("C", DataType.Int32, false);
		entity.Properties.Complex("Owner", "User");
		var other = new DataEntitySimplexProperty(entity, "A", DataType.Int32, false);

		Assert.False(contract.HasKey);
		Assert.Empty(contract.Key);

		contract.SetKey("b", "A", "B", "", "Missing", "Owner");

		Assert.True(contract.HasKey);
		Assert.Equal([b, a], contract.Key);
		Assert.True(a.IsPrimaryKey);
		Assert.True(b.IsPrimaryKey);
		Assert.False(c.IsPrimaryKey);
		Assert.False(other.IsPrimaryKey);

		entity.SetKey("a", "B");

		Assert.Equal([a, b], contract.Key);

		IEnumerable<string> names = ["c", "a"];
		entity.SetKey(names);

		Assert.Equal([c, a], contract.Key);
		Assert.False(b.IsPrimaryKey);

		contract.SetKey();

		Assert.False(entity.HasKey);
		Assert.Empty(entity.Key);
		Assert.False(c.IsPrimaryKey);
		Assert.False(a.IsPrimaryKey);

		entity.SetKey("B");
		entity.SetKey();

		Assert.Empty(contract.Key);
		Assert.False(b.IsPrimaryKey);

		entity.SetKey("A");
		entity.SetKey("Missing", "Owner");

		Assert.False(contract.HasKey);
		Assert.False(a.IsPrimaryKey);
	}

	[Fact]
	public void RemovingMembersDoesNotRestoreKeysByName()
	{
		var entity = new DataEntity(null, "Daily");
		var a = entity.Properties.Simplex("A", DataType.Int32, false);
		var b = entity.Properties.Simplex("B", DataType.Int32, false);
		var c = entity.Properties.Simplex("C", DataType.Int32, false);
		ICollection<IDataEntityProperty> properties = entity.Properties;
		entity.SetKey("c", "b", "a");

		Assert.True(entity.Properties.Remove("B", out var removed));
		Assert.Same(b, removed);
		Assert.False(b.IsPrimaryKey);
		Assert.Equal([c, a], entity.Key);

		var replacement = entity.Properties.Simplex("B", DataType.Int64, false);

		Assert.False(replacement.IsPrimaryKey);
		Assert.Equal([c, a], entity.Key);
		Assert.False(properties.Remove(b));
		Assert.Same(replacement, entity.Properties["b"]);

		entity.SetKey("b", "a", "c");

		Assert.False(b.IsPrimaryKey);
		Assert.True(replacement.IsPrimaryKey);
		Assert.True(properties.Remove(a));
		Assert.False(a.IsPrimaryKey);
		Assert.Equal([replacement, c], entity.Key);

		Assert.True(entity.Properties.Remove("C"));
		Assert.False(c.IsPrimaryKey);
		Assert.Same(replacement, Assert.Single(entity.Key));

		properties.Clear();

		Assert.False(replacement.IsPrimaryKey);
		Assert.False(entity.HasKey);
		Assert.Empty(entity.Key);

		properties.Add(replacement);

		Assert.False(replacement.IsPrimaryKey);
		Assert.Empty(entity.ToTablature().Key);
	}

	[Fact]
	public void BoundMembersCannotTransferWithinTheSameMapping()
	{
		var mapping = new Mapping();
		var source = new DataEntity(null, "Source");
		var target = new DataEntity(null, "Target");
		var day = source.Properties.Simplex("Day", DataType.Date, false);
		var id = source.Properties.Simplex("Id", DataType.Int32, false);
		source.SetKey("Day", "Id");
		mapping.Entities.Add(source);
		mapping.Entities.Add(target);

		Assert.Throws<InvalidOperationException>(() => target.Properties.Add(day));
		Assert.Throws<InvalidOperationException>(() => target.Properties.GetOrAdd(day));
		Assert.Throws<InvalidOperationException>(() => target.Properties.Replace(day));

		Assert.Same(source, day.Entity);
		Assert.Same(day, source.Properties["Day"]);
		Assert.Equal([day, id], source.Key);
		Assert.True(day.IsPrimaryKey);

		Assert.Empty(target.Properties);
		Assert.Empty(target.Key);
	}

	[Fact]
	public void TransferredPropertyRequiresNewKeyDeclaration()
	{
		var source = new DataEntity(null, "Source");
		var target = new DataEntity(null, "Target");
		var a = source.Properties.Simplex("A", DataType.Int32, false);
		var b = source.Properties.Simplex("B", DataType.Int32, false);
		source.SetKey("b", "a");

		target.Properties.Add(b);

		Assert.Same(a, Assert.Single(source.Key));
		Assert.Same(target, b.Entity);
		Assert.False(target.HasKey);
		Assert.False(b.IsPrimaryKey);

		target.SetKey("B");
		source.SetKey("B");

		Assert.Empty(source.Key);
		Assert.Same(b, Assert.Single(target.Key));
		Assert.True(b.IsPrimaryKey);
	}

	[Fact]
	public void ModelKeyIsAppliedAfterProjection()
	{
		var model = new ModelDescriptor { Name = "Daily" };
		var store = new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "Store", DataType = DataType.String };
		var id = new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "Id", DataType = DataType.Int32 };
		model.Properties.Add(store);
		model.Properties.Add(id);
		model.Key = [store, id];

		var entity = model.ToEntity();
		var table = entity.ToTablature();

		Assert.Same(entity.Properties["Store"], entity.Key[0]);
		Assert.Same(entity.Properties["Id"], entity.Key[1]);
		Assert.Same(table.Fields["Store"], table.Key[0]);
		Assert.Same(table.Fields["Id"], table.Key[1]);

		entity.SetKey("Id");

		Assert.False(entity.Properties["Store"].IsPrimaryKey());
		Assert.True(store.IsPrimaryKey);
		Assert.Same(table.Fields["Store"], table.Key[0]);
	}

	[Fact]
	public void InheritedMembersUseNearestDeclaration()
	{
		var mapping = new Mapping();
		var parent = new DataEntity("Sales", "Document");
		parent.Property("Id", DataType.Int32).Property("Tenant", DataType.Int32).SetKey("tenant", "ID");
		parent.Property("Amount", DataType.Decimal);
		parent.Properties.Complex("Status", "Missing");
		parent.Property("Owner", DataType.Int32);
		var child = new DataEntity("Sales", "Invoice", "Document");
		child.Property("id", DataType.Int64).Property("amount", DataType.Double).Property("STATUS", DataType.Byte);
		child.Properties.Complex("owner", "User");
		mapping.Entities.Add(parent);
		mapping.Entities.Add(child);
		mapping.Entities.Add(new DataEntity("Sales", "User"));

		var table = child.ToTablature();

		Assert.Equal(4, table.Fields.Count);
		Assert.Equal("id", table.Fields[0].Name);
		Assert.Equal(DataType.Int64, table.Fields["Id"].Type);
		Assert.Equal(DataType.Double, table.Fields["Amount"].Type);
		Assert.Equal(DataType.Byte, table.Fields["status"].Type);

		Assert.Equal("Sales.User", Assert.Single(table.Associations).Target);
		Assert.Same(table.Fields["Tenant"], table.Key[0]);
		Assert.Same(table.Fields["Id"], table.Key[1]);

		parent.BaseName = "Invoice";

		Assert.Throws<InvalidOperationException>(() => child.ToTablature());
	}

	[Fact]
	public void OptionalFacetsRetainKnownZeroAndFalse()
	{
		var entity = new DataEntity(null, "Daily");
		entity.Properties.Simplex("Id", DataType.Int32, false);
		entity.Properties.Simplex("Label", DataType.String, true);
		entity.Properties.Simplex("Amount", DataType.Decimal, 18, 0, false);
		entity.Properties.Simplex("Rate", DataType.Decimal, 0, 3, true);
		var fields = entity.ToTablature().Fields;

		Assert.Null(fields["Id"].Length);
		Assert.Null(fields["Id"].Precision);
		Assert.Null(fields["Id"].Scale);
		Assert.False(fields["Id"].Nullable);
		Assert.Equal(100, fields["Label"].Length);

		Assert.Equal((byte)18, fields["Amount"].Precision);
		Assert.Equal((byte)0, fields["Amount"].Scale);
		Assert.Null(fields["Rate"].Precision);
		Assert.Equal((byte)3, fields["Rate"].Scale);

		var model = new ModelDescriptor { Name = "Daily" };
		model.Properties.Add(new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "Amount", Precision = 18, Scale = 0 });
		var amount = model.ToTablature().Fields["Amount"];

		Assert.Null(amount.Length);
		Assert.Equal((byte)18, amount.Precision);
		Assert.Equal((byte)0, amount.Scale);

		var parameters = new Procedure.Parameter[]
		{
			new("X", DataType.Decimal) { Precision = 0, Scale = 0, Nullable = false },
			new("Y", DataType.String) { Length = -1 },
		};
		var command = new Mapping().Commands.Script("Sample", "SELECT @X, @Y", new Procedure(parameters).Parameters);
		var declared = command.ToProcedure().Parameters;

		Assert.Null(declared["X"].Length);
		Assert.Equal((byte)0, declared["X"].Precision);
		Assert.Equal((byte)0, declared["X"].Scale);
		Assert.False(declared["X"].Nullable);
		Assert.Equal(-1, declared["Y"].Length);
	}

	[Fact]
	public void ModelJumpRequiresKnownTarget()
	{
		var model = new ModelDescriptor { Namespace = "Sales", Name = "Posting" };
		var owner = new ModelPropertyDescriptor.ComplexPropertyDescriptor { Name = "Owner", Port = "Store:Owner" };
		model.Properties.Add(owner);

		Assert.Throws<InvalidOperationException>(() => model.ToTablature());

		model.Properties.Add(new ModelPropertyDescriptor.ComplexPropertyDescriptor { Name = "Store", Port = "Store", Type = typeof(Store) });

		Assert.Equal("Sales.Customer", model.ToTablature().Associations["Owner"].Target);

		owner.Type = typeof(Customer);

		Assert.Equal("Sales.Customer", model.ToTablature().Associations["Owner"].Target);
	}

	[Model("Sales.Store")]
	public class Store
	{
		public Customer Owner { get; set; }
	}

	[Model("Sales.Customer")]
	public class Customer
	{
		public int Id { get; set; }
	}
}
