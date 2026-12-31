using System;
using System.Data;
using System.Text.Json;
using System.Collections.Generic;

using Zongsoft.Tests;
using Zongsoft.Serialization;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.Tests;

public class ModelDescriptorTest
{
	[Fact]
	public void Test()
	{
		TestLogModel(Model.GetDescriptor<Log>());
		TestEmployeeModel(Model.GetDescriptor<EmployeeBase>());
	}

	[Fact]
	public void InterfaceDescriptorsIncludeInheritedMembersOnce()
	{
		var descriptor = Model.GetDescriptor<IDiamondRecord>();
		Assert.Equal(2, descriptor.Properties.Count);
		Assert.True(descriptor.Properties.Contains(nameof(IBaseRecord.Name)));
		Assert.True(descriptor.Properties.Contains(nameof(IDiamondRecord.Quantity)));
		Assert.Equal(typeof(IBaseRecord), descriptor.Properties[nameof(IBaseRecord.Name)].Member.DeclaringType);

		var ignored = Model.GetDescriptor<IIgnoredRecord>();
		Assert.False(ignored.Properties.Contains(nameof(IBaseRecord.Name)));
		Assert.Empty(ignored.ToEntity().Properties);
	}

	[Fact]
	public void GeneratedInterfaceModelsUseDeclaredDescriptor()
	{
		var model = Model.Build<IDiamondRecord>();
		var descriptor = Model.GetDescriptor(model.GetType());
		Assert.Same(Model.GetDescriptor<IDiamondRecord>(), descriptor);
		Assert.Equal(typeof(IDiamondRecord), descriptor.Type);
		Assert.Equal(2, descriptor.Properties.Count);
		Assert.Equal(typeof(IDiamondRecord), new ModelDescriptor(model.GetType()).Type);
	}

	[Fact]
	public void BinaryMemberSurvivesProjectionAndSerialization()
	{
		var model = Model.GetDescriptor<Messaging.Message>();
		var restored = Serializer.Json.Deserialize<ModelDescriptor>(Serializer.Json.Serialize(model));

		Assert.Equal(DataType.Binary, model.ToTablature().Fields["Data"].Type);
		Assert.Equal(DataType.Binary, restored.ToTablature().Fields["Data"].Type);
		Assert.Equal(DataType.Binary, restored.ToEntity().ToTablature().Fields["Data"].Type);
	}

	[Fact]
	public void ClosedGenericModelSurvivesSerialization()
	{
		var model = Model.GetDescriptor<GenericRecord<byte[]>>();
		var restored = Serializer.Json.Deserialize<ModelDescriptor>(Serializer.Json.Serialize(model));

		Assert.Same(typeof(GenericRecord<byte[]>), restored.Type);
		Assert.Same(typeof(byte[]), restored.Properties["Value"].Type);
		Assert.Equal(DataType.Binary, restored.ToTablature().Fields["Value"].Type);
	}

	[Theory]
	[InlineData(typeof(byte[][]))]
	[InlineData(typeof(int[,]))]
	[InlineData(typeof(List<int[,]>))]
	[InlineData(typeof(int[][,]))]
	[InlineData(typeof(int[,][]))]
	[InlineData(typeof(Guid?[][]))]
	public void ArrayTypesSurviveGenericModelSerialization(Type valueType)
	{
		var modelType = typeof(GenericRecord<>).MakeGenericType(valueType);
		var model = Model.GetDescriptor(modelType);
		var restored = Serializer.Json.Deserialize<ModelDescriptor>(Serializer.Json.Serialize(model));

		Assert.Same(modelType, restored.Type);
		Assert.Same(valueType, restored.Properties["Value"].Type);
	}

	[Fact]
	public void NonVectorArraySurvivesGenericModelSerialization()
	{
		var array = Array.CreateInstance(typeof(int), [3], [-1]);
		var modelType = typeof(GenericRecord<>).MakeGenericType(array.GetType());
		var model = Model.GetDescriptor(modelType);
		var restored = Serializer.Json.Deserialize<ModelDescriptor>(Serializer.Json.Serialize(model));

		Assert.Same(modelType, restored.Type);
		Assert.Same(array.GetType(), restored.Properties["Value"].Type);
	}

	[Fact]
	public void NestedGenericModelSurvivesSerialization()
	{
		var model = Model.GetDescriptor<GenericRecord<Guid>.Entry<byte[]>>();
		var restored = Serializer.Json.Deserialize<ModelDescriptor>(Serializer.Json.Serialize(model));

		Assert.Same(typeof(GenericRecord<Guid>.Entry<byte[]>), restored.Type);
		Assert.Same(typeof(Guid), restored.Properties["Id"].Type);
		Assert.Same(typeof(byte[]), restored.Properties["Value"].Type);
	}

	[Fact]
	public void ClosedGenericModelsHaveTypedMembers()
	{
		var descriptor = Model.GetDescriptor<GenericRecord<string>>();
		Assert.NotNull(descriptor);
		Assert.Equal(typeof(GenericRecord<string>), descriptor.Type);
		Assert.Equal(typeof(string), descriptor.Properties[nameof(GenericRecord<>.Value)].Type);
		Assert.Equal(typeof(string), new ModelDescriptor(typeof(GenericRecord<string>)).Properties[nameof(GenericRecord<>.Value)].Type);
		Assert.NotSame(descriptor, Model.GetDescriptor<GenericRecord<int>>());
		Assert.Null(Model.GetDescriptor(typeof(GenericRecord<>)));
		Assert.Null(Model.GetDescriptor<List<string>>());
		Assert.Null(Model.GetDescriptor<Dictionary<string, object>>());
	}

	[Fact]
	public void AttributeKeyOrderIsIndependentOfPropertyOrder()
	{
		var model = new ModelDescriptor(typeof(OrderedRecord));

		Assert.True(model.HasKey);
		Assert.Same(model.Properties[1], model.Key[0]);
		Assert.Same(model.Properties[0], model.Key[1]);
		Assert.Equal("Id", model.Key[1].Alias);
		Assert.All(model.Key, member =>
		{
			Assert.True(member.IsPrimaryKey);
			Assert.True(member.Sortable);
			Assert.False(member.Nullable);
		});

		var entity = model.ToEntity();
		var table = model.ToTablature();

		Assert.Same(entity.Properties["Store"], entity.Key[0]);
		Assert.Same(entity.Properties["Number"], entity.Key[1]);
		Assert.Same(table.Fields["Store"], table.Key[0]);
		Assert.Same(table.Fields["Number"], table.Key[1]);

		Assert.Throws<InvalidOperationException>(() => new ModelDescriptor(typeof(InvalidRecord)));
	}

	[Fact]
	public void AssigningKeyNotifiesOnlyChangedMembership()
	{
		var model = new ModelDescriptor();
		var a = new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "A", Nullable = true };
		var b = new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "B" };
		model.Properties.Add(a);
		model.Properties.Add(b);

		var changes = new List<string>();
		model.PropertyChanging += (_, args) => changes.Add($"-{args.PropertyName}={model.HasKey}");
		model.PropertyChanged += (_, args) => changes.Add($"+{args.PropertyName}={model.HasKey}");
		a.PropertyChanging += (_, args) => changes.Add($"-{args.PropertyName}={a.IsPrimaryKey}");
		a.PropertyChanged += (_, args) => changes.Add($"+{args.PropertyName}={a.IsPrimaryKey}");

		model.Key = [a, b];

		Assert.Equal(["-Key=False", "-HasKey=False", "-IsPrimaryKey=False", "+IsPrimaryKey=True", "+HasKey=True", "+Key=True"], changes);
		Assert.True(a.Nullable);
		Assert.False(a.Sortable);

		changes.Clear();
		model.Key = [b, a];
		model.Key = [b, a];

		Assert.Equal(["-Key=True", "+Key=True"], changes);

		changes.Clear();
		model.Key = [b];

		Assert.Equal(["-Key=True", "-IsPrimaryKey=True", "+IsPrimaryKey=False", "+Key=True"], changes);
		Assert.False(a.IsPrimaryKey);
		Assert.True(b.IsPrimaryKey);

		changes.Clear();
		model.Key = null;

		Assert.False(model.HasKey);
		Assert.Empty(model.Key);
		Assert.False(b.IsPrimaryKey);
		Assert.Equal(["-Key=True", "-HasKey=True", "+HasKey=False", "+Key=False"], changes);
	}

	[Fact]
	public void OnlyRegisteredMembersCanBelongToTheKey()
	{
		var model = new ModelDescriptor();
		var member = new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "Id" };
		var other = new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "ID" };
		model.Properties.Add(member);
		model.Key = [member];

		Assert.Throws<ArgumentException>("value", () => model.Key = [other]);
		Assert.Throws<ArgumentException>("value", () => model.Key = [member, member]);
		Assert.Throws<ArgumentException>("value", () => model.Key = [null]);
		Assert.Throws<ArgumentException>(() => model.Properties.Add(other));
		Assert.Throws<InvalidOperationException>(() => new ModelDescriptor().Properties.Add(member));

		Assert.Same(member, Assert.Single(model.Key));
		Assert.Same(model, member.Model);
		Assert.Null(other.Model);
		Assert.False(other.IsPrimaryKey);
	}

	[Fact]
	public void RenamingPropertiesUpdatesLookupAndKeepsKeyIdentity()
	{
		var model = new ModelDescriptor(typeof(OrderedRecord));
		var store = model.Key[0];
		var number = model.Key[1];

		store.Name = "Location";

		Assert.False(model.Properties.Contains("Store"));
		Assert.Same(store, model.Properties["LOCATION"]);
		Assert.Same(store, model.Key[0]);
		Assert.True(store.IsPrimaryKey);

		Assert.Throws<ArgumentException>(() => store.Name = "number");
		Assert.Throws<ArgumentException>(() => store.Name = " ");
		Assert.Throws<ArgumentNullException>(() => store.Name = null);

		Assert.Equal("Location", store.Name);
		Assert.Same(store, model.Properties["Location"]);
		Assert.Same(number, model.Properties["Number"]);
		Assert.Same(store, model.Key[0]);

		store.Name = "LOCATION";
		model.Key = [number, store];

		var entity = model.ToEntity();
		var table = model.ToTablature();
		var restored = Serializer.Json.Deserialize<ModelDescriptor>(Serializer.Json.Serialize(model));

		Assert.Same(entity.Properties["Location"], entity.Key[1]);
		Assert.Same(table.Fields["Location"], table.Key[1]);
		Assert.Same(restored.Properties["Number"], restored.Key[0]);
		Assert.Same(restored.Properties["Location"], restored.Key[1]);
		Assert.Equal("LOCATION", restored.Key[1].Name);
	}

	[Theory]
	[InlineData("remove", true)]
	[InlineData("remove", false)]
	[InlineData("replace", true)]
	[InlineData("replace", false)]
	[InlineData("clear", true)]
	[InlineData("clear", false)]
	public void KeyNotificationsObserveConsistentCollectionChanges(string operation, bool before)
	{
		var model = new ModelDescriptor(typeof(OrderedRecord));
		var store = model.Key[0];
		var number = model.Key[1];
		var replacement = new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "Store" };

		if(before)
			model.PropertyChanging += (_, args) => Check(args.PropertyName);
		else
			model.PropertyChanged += (_, args) => Check(args.PropertyName);

		Assert.Throws<InvalidOperationException>(() =>
		{
			switch(operation)
			{
				case "remove":
					model.Properties.Remove("Store");
					break;
				case "replace":
					model.Properties[1] = replacement;
					break;
				case "clear":
					model.Properties.Clear();
					break;
			}
		});

		Verify();

		if(!before)
		{
			var other = new ModelDescriptor();
			other.Properties.Add(store);

			Assert.Same(other, store.Model);
		}

		void Check(string name)
		{
			if(name != nameof(model.Key))
				return;

			Verify();
			throw new InvalidOperationException();
		}

		void Verify()
		{
			Assert.Equal(before, store.IsPrimaryKey);
			Assert.Same(before ? model : null, store.Model);
			Assert.Same(!before && operation == "replace" ? model : null, replacement.Model);
			Assert.Equal(model.Key.Length, model.ToTablature().Key.Count);

			if(before)
			{
				Assert.Same(store, model.Properties["Store"]);
				Assert.Equal([store, number], model.Key);
			}
			else if(operation == "replace")
			{
				Assert.Same(replacement, model.Properties["Store"]);
				Assert.Equal([replacement, number], model.Key);
			}
			else if(operation == "clear")
			{
				Assert.Empty(model.Properties);
				Assert.Empty(model.Key);
				Assert.Null(number.Model);
			}
			else
			{
				Assert.False(model.Properties.Contains("Store"));
				Assert.Same(number, Assert.Single(model.Key));
			}
		}
	}

	[Fact]
	public void ReplacingAndRemovingPropertiesKeepsKeyReferencesConsistent()
	{
		var model = new ModelDescriptor(typeof(OrderedRecord));
		var original = model.Key[0];
		var number = model.Key[1];
		var store = new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "STORE" };

		model.Properties[1] = store;

		Assert.Null(original.Model);
		Assert.False(original.IsPrimaryKey);
		Assert.Same(model, store.Model);
		Assert.True(store.IsPrimaryKey);
		Assert.Equal([store, number], model.Key);

		model.Properties.Remove("store");
		model.Properties.Add(original);

		Assert.Null(store.Model);
		Assert.False(store.IsPrimaryKey);
		Assert.False(original.IsPrimaryKey);
		Assert.Same(number, Assert.Single(model.Key));

		model.Properties[0] = new ModelPropertyDescriptor.ComplexPropertyDescriptor { Name = number.Name };

		Assert.False(model.HasKey);
		Assert.Null(number.Model);
		Assert.False(number.IsPrimaryKey);

		model.Key = [original];
		model.Properties.Clear();

		Assert.False(model.HasKey);
		Assert.Null(original.Model);
		Assert.False(original.IsPrimaryKey);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void JsonBindsOrderedKeyToActualProperties(bool keyFirst)
	{
		const string KEY = """
			"key":["store","NUMBER"]
			""";
		const string PROPERTIES = """
			"properties":[{"$type":"simplex","name":"Number"},{"$type":"simplex","name":"Store"},{"$type":"complex","name":"Owner","port":"User"}]
			""";
		var json = "{" + (keyFirst ? KEY + "," + PROPERTIES : PROPERTIES + "," + KEY) + "}";
		var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

		var model = JsonSerializer.Deserialize<ModelDescriptor>(json, options);

		Assert.Same(model.Properties[1], model.Key[0]);
		Assert.Same(model.Properties[0], model.Key[1]);
		Assert.True(model.Key[1].IsPrimaryKey);
		Assert.False(model.Key[1].Sortable);
		Assert.True(model.Properties["Owner"].IsComplex());

		var text = JsonSerializer.Serialize(model, options);
		using var document = JsonDocument.Parse(text);
		var root = document.RootElement;

		Assert.Equal("""["Store","Number"]""", root.GetProperty("key").GetRawText());
		Assert.False(root.TryGetProperty("hasKey", out _));
		Assert.False(root.GetProperty("properties")[0].TryGetProperty("isPrimaryKey", out _));

		var restored = JsonSerializer.Deserialize<ModelDescriptor>(text, options);

		Assert.Same(restored.Properties["Store"], restored.Key[0]);
		Assert.Same(restored.Properties["Number"], restored.Key[1]);
		Assert.Same(restored, restored.Key[0].Model);
	}

	[Theory]
	[InlineData("""["Missing"]""")]
	[InlineData("""["Id","ID"]""")]
	[InlineData("""["Owner"]""")]
	[InlineData("""[" "]""")]
	[InlineData("""[{"Name":"Id"}]""")]
	[InlineData("""[null]""")]
	[InlineData("42")]
	public void JsonRejectsInvalidKeyMembers(string key)
	{
		var json = $$"""
			{"Key":{{key}},"Properties":[{"$type":"simplex","Name":"Id"},{"$type":"complex","Name":"Owner"}]}
			""";

		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ModelDescriptor>(json));
	}

	[Fact]
	public void JsonPreservesNumericDefaultsOnKeyMembers()
	{
		var model = new ModelDescriptor { Name = "Record" };
		var id = new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "Id", DefaultValue = long.MaxValue };
		var amount = new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "Amount", DefaultValue = 123456789.0123456789m };
		model.Properties.Add(id);
		model.Properties.Add(amount);
		model.Key = [amount, id];

		var restored = Serializer.Json.Deserialize<ModelDescriptor>(Serializer.Json.Serialize(model));

		Assert.Same(restored.Properties["Amount"], restored.Key[0]);
		Assert.Equal(amount.DefaultValue, restored.Key[0].DefaultValue);
		Assert.Same(restored.Properties["Id"], restored.Key[1]);
		Assert.Equal(id.DefaultValue, restored.Key[1].DefaultValue);
	}

	[Fact]
	public void JsonPreservesExactDecimalInScientificNotation()
	{
		var model = JsonSerializer.Deserialize<ModelDescriptor>("""
			{"Properties":[{"$type":"simplex","Name":"Value","DefaultValue":1000e-31}],"Key":["Value"]}
			""");

		Assert.Equal(1e-28m, Assert.IsType<decimal>(model.Key[0].DefaultValue));
	}

	[Theory]
	[InlineData(1e-30)]
	[InlineData(1.2345678901234567e-20)]
	public void JsonPreservesSmallFloatingPointKeyDefaults(double value)
	{
		var model = new ModelDescriptor { Name = "Record" };
		var member = new ModelPropertyDescriptor.SimplexPropertyDescriptor { Name = "Value", DataType = DataType.Double, DefaultValue = value };
		model.Properties.Add(member);
		model.Key = [member];

		var json = Serializer.Json.Serialize(model);
		var restored = Serializer.Json.Deserialize<ModelDescriptor>(json);
		var lowercase = Serializer.Json.Deserialize<ModelDescriptor>(json.Replace("E-", "e-"));

		Assert.Equal(value, Assert.IsType<double>(restored.Key[0].DefaultValue));
		Assert.Equal(value, Assert.IsType<double>(lowercase.Key[0].DefaultValue));
	}

	[Fact]
	public void FrameworkJsonPreservesCompositeKey()
	{
		var model = Model.GetDescriptor<OrderedRecord>();
		var json = Serializer.Json.Serialize(model);
		var restored = Serializer.Json.Deserialize<ModelDescriptor>(json);

		Assert.Same(restored.Properties[1], restored.Key[0]);
		Assert.Same(restored.Properties[0], restored.Key[1]);
		Assert.True(restored.Key[0].IsPrimaryKey);
		Assert.Equal("Id", restored.Key[1].Alias);

		Assert.Empty(JsonSerializer.Deserialize<ModelDescriptor>("""{"Key":null}""").Key);
		Assert.Empty(JsonSerializer.Deserialize<ModelDescriptor>("{}").Key);
	}

	[Fact]
	public void TestSerialize1()
	{
		var descriptor = Model.GetDescriptor<Log>();
		var json = Serializer.Json.Serialize(descriptor);
		Assert.NotEmpty(json);

		var result = Serializer.Json.Deserialize<ModelDescriptor>(json);
		Assert.NotNull(result);
		TestLogModel(result);
	}

	[Fact]
	public void TestSerialize2()
	{
		var descriptor = Model.GetDescriptor<EmployeeBase>();
		var json = Serializer.Json.Serialize(descriptor);
		Assert.NotEmpty(json);

		var result = Serializer.Json.Deserialize<ModelDescriptor>(json);
		Assert.NotNull(result);
		TestEmployeeModel(result);
	}

	[Fact]
	public void TestToEntityForLog()
	{
		var model = Model.GetDescriptor<Log>();
		Assert.NotNull(model);

		var entity = model.ToEntity();
		Assert.NotNull(entity);
		Assert.Equal(model.QualifiedName, entity.QualifiedName, true);
		Assert.NotNull(entity.Key);
		Assert.Single(entity.Key);
		Assert.True(entity.Key[0].IsPrimaryKey);
		Assert.True(entity.Key[0].Sortable);
		Assert.False(entity.Key[0].Nullable);
		Assert.NotNull(entity.Key[0].Sequence);
		Assert.Equal(DataType.Int64, entity.Key[0].Type);

		Assert.True(entity.Properties.TryGetValue(nameof(Log.Timestamp), out var property));
		Assert.NotNull(property);
		Assert.True(property.Immutable);
		Assert.True(property.IsSimplex);
		Assert.False(property.IsComplex);
		Assert.IsType<DataEntitySimplexProperty>(property);
		var simplex = (IDataEntitySimplexProperty)property;
		Assert.True(simplex.Sortable);
		Assert.NotNull(simplex.DefaultValue);
		Assert.IsType<DateTime>(simplex.DefaultValue);
	}

	[Fact]
	public void TestToEntityForOrder()
	{
		var model = Model.GetDescriptor<Order>();
		Assert.NotNull(model);

		var entity = model.ToEntity();
		Assert.NotNull(entity);
		Assert.Equal(model.Alias, entity.Alias);
		Assert.Equal(model.QualifiedName, entity.QualifiedName, true);
		Assert.NotNull(entity.Key);
		Assert.Single(entity.Key);
		Assert.True(entity.Key[0].IsPrimaryKey);
		Assert.True(entity.Key[0].Sortable);
		Assert.False(entity.Key[0].Nullable);
		Assert.NotNull(entity.Key[0].Sequence);
		Assert.Equal(DataType.UInt64, entity.Key[0].Type);
		Assert.Equal(nameof(Order.OrderId), entity.Key[0].Name);

		Assert.True(entity.Properties.TryGetValue(nameof(Order.CreatedTime), out var property));
		Assert.NotNull(property);
		Assert.True(property.Immutable);
		Assert.True(property.IsSimplex);
		Assert.False(property.IsComplex);
		Assert.IsType<DataEntitySimplexProperty>(property);
		var simplex = (IDataEntitySimplexProperty)property;
		Assert.True(simplex.Sortable);
		Assert.NotNull(simplex.DefaultValue);
		Assert.IsType<DateTime>(simplex.DefaultValue);

		Assert.True(entity.Properties.TryGetValue(nameof(Order.Remark), out property));
		Assert.NotNull(property);
		Assert.True(property.IsSimplex(out simplex));
		Assert.Equal(DataType.String, simplex.Type);
		Assert.Equal(500, simplex.Length);
		Assert.True(simplex.Nullable);
		Assert.False(simplex.Sortable);
		Assert.False(simplex.Immutable);

		Assert.True(entity.Properties.TryGetValue(nameof(Order.Creator), out property));
		Assert.NotNull(property);
		Assert.True(property.IsComplex(out var complex));
		Assert.Equal(nameof(Order.Creator), complex.Name);
		Assert.Equal(nameof(Employee), complex.Port);
		Assert.Equal(DataEntityComplexPropertyBehaviors.None, complex.Behaviors);
		Assert.Equal(DataAssociationMultiplicity.ZeroOrOne, complex.Multiplicity);
		Assert.Null(complex.Constraints);
		Assert.NotNull(complex.Links);
		Assert.Single(complex.Links);
		Assert.Equal(nameof(Order.CreatorId), complex.Links[0].Anchor);
		Assert.Equal(nameof(Employee.EmployeeId), complex.Links[0].Foreign);

		Assert.True(entity.Properties.TryGetValue(nameof(Order.Details), out property));
		Assert.NotNull(property);
		Assert.True(property.IsComplex(out complex));
		Assert.Equal(nameof(Order.Details), complex.Name);
		Assert.Equal(nameof(OrderDetail), complex.Port);
		Assert.Equal(DataEntityComplexPropertyBehaviors.None, complex.Behaviors);
		Assert.Equal(DataAssociationMultiplicity.Many, complex.Multiplicity);
		Assert.Null(complex.Constraints);
		Assert.NotNull(complex.Links);
		Assert.Single(complex.Links);
		Assert.Equal(nameof(Order.OrderId), complex.Links[0].Anchor);
		Assert.Equal(nameof(OrderDetail.OrderId), complex.Links[0].Foreign);
	}

	[Fact]
	public void TestToEntityForOrderDetail()
	{
		var model = Model.GetDescriptor<OrderDetail>();
		Assert.NotNull(model);

		var entity = model.ToEntity();
		Assert.NotNull(entity);
		Assert.Equal(model.QualifiedName, entity.QualifiedName, true);
		Assert.NotNull(entity.Key);
		Assert.Equal(2, entity.Key.Length);

		Assert.True(entity.Key[0].IsPrimaryKey);
		Assert.True(entity.Key[0].Sortable);
		Assert.False(entity.Key[0].Nullable);
		Assert.Null(entity.Key[0].Sequence);
		Assert.Equal(DataType.UInt64, entity.Key[0].Type);
		Assert.Equal(nameof(OrderDetail.OrderId), entity.Key[0].Name);

		Assert.True(entity.Key[1].IsPrimaryKey);
		Assert.True(entity.Key[1].Sortable);
		Assert.False(entity.Key[1].Nullable);
		Assert.Null(entity.Key[1].Sequence);
		Assert.Equal(DataType.UInt64, entity.Key[1].Type);
		Assert.Equal(nameof(OrderDetail.GoodsId), entity.Key[1].Name);

		Assert.True(entity.Properties.TryGetValue(nameof(OrderDetail.Amount), out var property));
		Assert.NotNull(property);
		Assert.True(property.IsSimplex(out var simplex));
		Assert.Equal(DataType.Decimal, simplex.Type);
		Assert.False(simplex.Nullable);
		Assert.False(simplex.Sortable);
		Assert.False(simplex.Immutable);

		Assert.True(entity.Properties.TryGetValue(nameof(OrderDetail.Quantity), out property));
		Assert.NotNull(property);
		Assert.True(property.IsSimplex(out simplex));
		Assert.Equal(DataType.Double, simplex.Type);
		Assert.Equal(12, simplex.Precision);
		Assert.Equal(4, simplex.Scale);
		Assert.False(simplex.Nullable);
		Assert.False(simplex.Sortable);
		Assert.False(simplex.Immutable);

		Assert.True(entity.Properties.TryGetValue(nameof(OrderDetail.Remark), out property));
		Assert.NotNull(property);
		Assert.True(property.IsSimplex(out simplex));
		Assert.Equal(DataType.String, simplex.Type);
		Assert.Equal(500, simplex.Length);
		Assert.True(simplex.Nullable);
		Assert.False(simplex.Sortable);
		Assert.False(simplex.Immutable);

		Assert.True(entity.Properties.TryGetValue(nameof(OrderDetail.Order), out property));
		Assert.NotNull(property);
		Assert.True(property.IsComplex(out var complex));
		Assert.Equal(nameof(OrderDetail.Order), complex.Name);
		Assert.Equal(nameof(Order), complex.Port);
		Assert.Equal(DataEntityComplexPropertyBehaviors.Principal, complex.Behaviors);
		Assert.Equal(DataAssociationMultiplicity.One, complex.Multiplicity);
		Assert.Null(complex.Constraints);
		Assert.NotNull(complex.Links);
		Assert.Single(complex.Links);
		Assert.Equal(nameof(OrderDetail.OrderId), complex.Links[0].Anchor);
		Assert.Equal(nameof(Order.OrderId), complex.Links[0].Foreign);
	}

	private static void TestEmployeeModel(ModelDescriptor descriptor)
	{
		Assert.NotNull(descriptor);
		Assert.Equal(nameof(EmployeeBase), descriptor.Name);
		Assert.Equal(typeof(EmployeeBase), descriptor.Type);
		Assert.NotNull(descriptor.Properties);
		Assert.NotEmpty(descriptor.Properties);

		Assert.True(descriptor.Properties.TryGetValue(nameof(EmployeeBase.EmployeeId), out var property));
		Assert.Equal(nameof(EmployeeBase.EmployeeId), property.Name);
		Assert.Equal(typeof(int), property.Type);
		Assert.True(property.IsSimplex(out var simplex));
		Assert.Equal(DataType.Int32, simplex.DataType);

		Assert.True(descriptor.Properties.TryGetValue(nameof(EmployeeBase.Name), out property));
		Assert.Equal(nameof(EmployeeBase.Name), property.Name);
		Assert.Equal(typeof(string), property.Type);
		Assert.True(property.IsSimplex(out simplex));
		Assert.Equal(DataType.String, simplex.DataType);

		Assert.True(descriptor.Properties.TryGetValue(nameof(EmployeeBase.Gender), out property));
		Assert.Equal(nameof(EmployeeBase.Gender), property.Name);
		Assert.Equal(typeof(Gender?), property.Type);
		Assert.True(property.IsSimplex(out simplex));
		Assert.Equal(DataType.Byte, simplex.DataType);

		Assert.True(descriptor.Properties.TryGetValue(nameof(EmployeeBase.Department), out property));
		Assert.Equal(nameof(EmployeeBase.Department), property.Name);
		Assert.Equal(typeof(Department), property.Type);
		Assert.True(property.IsComplex(out var complex));
		Assert.Equal(nameof(Department), complex.Port);
		Assert.Equal(Metadata.DataAssociationMultiplicity.ZeroOrOne, complex.Multiplicity);
	}

	private static void TestLogModel(ModelDescriptor descriptor)
	{
		Assert.NotNull(descriptor);
		Assert.Equal("Logs", descriptor.Name);
		Assert.Equal("MyLog", descriptor.Alias);
		Assert.Equal(typeof(Log), descriptor.Type);
		Assert.NotNull(descriptor.Properties);
		Assert.NotEmpty(descriptor.Properties);

		Assert.True(descriptor.Properties.TryGetValue(nameof(Log.LogId), out var property));
		Assert.Equal(nameof(Log.LogId), property.Name);
		Assert.Equal(typeof(long), property.Type);
		Assert.True(property.IsSimplex(out var simplex));
		Assert.Equal(DataType.Int64, simplex.DataType);
		Assert.True(simplex.IsPrimaryKey);
		Assert.True(simplex.Sortable);
		Assert.False(simplex.Nullable);
		Assert.Equal("Id", simplex.Alias);
		Assert.Equal("#", simplex.Sequence.Name);
		Assert.True(simplex.Sequence.IsExternal);
		Assert.False(simplex.Sequence.IsBuiltin);
		Assert.False(simplex.Sequence.HasReferences);

		Assert.True(descriptor.Properties.TryGetValue(nameof(Log.Source), out property));
		Assert.Equal(nameof(Log.Source), property.Name);
		Assert.Equal(typeof(string), property.Type);
		Assert.True(property.IsSimplex(out simplex));
		Assert.Equal(DataType.AnsiString, simplex.DataType);
		Assert.Equal(50, simplex.Length);
		Assert.False(simplex.IsPrimaryKey);
		Assert.False(simplex.Nullable);
		Assert.Null(simplex.Alias);

		Assert.True(descriptor.Properties.TryGetValue(nameof(Log.Message), out property));
		Assert.Equal(nameof(Log.Message), property.Name);
		Assert.Equal(typeof(string), property.Type);
		Assert.True(property.IsSimplex(out simplex));
		Assert.Equal(DataType.String, simplex.DataType);
		Assert.Equal(500, simplex.Length);
		Assert.False(simplex.IsPrimaryKey);
		Assert.False(simplex.Nullable);
		Assert.Null(simplex.Alias);

		Assert.True(descriptor.Properties.TryGetValue(nameof(Log.Content), out property));
		Assert.Equal(nameof(Log.Content), property.Name);
		Assert.Equal(typeof(string), property.Type);
		Assert.True(property.IsSimplex(out simplex));
		Assert.Equal(DataType.String, simplex.DataType);
		Assert.False(simplex.IsPrimaryKey);
		Assert.True(simplex.Nullable);
		Assert.Null(simplex.Alias);

		Assert.True(descriptor.Properties.TryGetValue(nameof(Log.Timestamp), out property));
		Assert.Equal(nameof(Log.Timestamp), property.Name);
		Assert.Equal(typeof(DateTime), property.Type);
		Assert.True(property.IsSimplex(out simplex));
		Assert.Equal(DataType.DateTime, simplex.DataType);
		Assert.False(simplex.IsPrimaryKey);
		Assert.False(simplex.Nullable);
		Assert.True(simplex.Immutable);
		Assert.True(simplex.Sortable);
		Assert.Null(simplex.Alias);
		Assert.NotNull(simplex.DefaultValue);
		Assert.IsType<DataPropertyFunction>(simplex.DefaultValue);
		Assert.Equal("now()", simplex.DefaultValue.ToString(), true);

		Assert.False(descriptor.Properties.Contains(nameof(Log.IgnoredField)));
	}

	public interface IBaseRecord
	{
		string Name { get; set; }
	}

	public interface ILeftRecord : IBaseRecord { }
	public interface IRightRecord : IBaseRecord { }
	public interface IDiamondRecord : ILeftRecord, IRightRecord
	{
		int Quantity { get; set; }
	}

	public interface IIgnoredRecord : IBaseRecord
	{
		[ModelProperty(Ignored = true)]
		new string Name { get; set; }
	}

	[Model(Key = ["store", nameof(Number)])]
	private sealed class OrderedRecord
	{
		[ModelProperty("Id")]
		public string Number { get; set; }
		public string Store { get; set; }
	}

	[Model(Key = ["Id"])]
	private sealed class InvalidRecord
	{
		[ModelProperty("Id")]
		public string Identifier { get; set; }
	}

	[Model("GenericRecord")]
	public class GenericRecord<T>
	{
		public T Value { get; set; }

		[Model("Entry")]
		public class Entry<TValue>
		{
			public T Id { get; set; }
			public TValue Value { get; set; }
		}
	}

	[Model("Logs", "MyLog", Key = [nameof(LogId)])]
	private struct Log
	{
		[ModelProperty("Id", Sequence = "#")]
		public long LogId { get; set; }

		[ModelProperty(DbType.AnsiString, 50, false)]
		public string Source { get; set; }
		[ModelProperty(DbType.String, 500, false)]
		public string Message { get; set; }
		[ModelProperty(DbType.String, 0, true)]
		public string Content { get; set; }

		[ModelProperty(Ignored = true)]
		public string IgnoredField { get; set; }

		[ModelProperty(DbType.DateTime, false, Sortable = true, Immutable = true, DefaultValue = "now()")]
		public DateTime Timestamp { get; set; }
	}

	[Model(Alias = "MyOrder", Key = [nameof(OrderId)])]
	internal abstract class Order
	{
		[ModelProperty(Sequence = "#")]
		public abstract ulong OrderId { get; set; }
		public abstract decimal Amount { get; set; }
		public abstract decimal Discount { get; set; }
		public abstract int CreatorId { get; set; }

		[ModelProperty(nameof(Employee), DataAssociationMultiplicity.ZeroOrOne,
			[$"{nameof(CreatorId)}->{nameof(Employee.EmployeeId)}"])]
		public abstract Employee Creator { get; set; }

		[ModelProperty(Immutable = true, Sortable = true, DefaultValue = "now()")]
		public abstract DateTime CreatedTime { get; set; }

		[ModelProperty(Length = 500)]
		public abstract string Remark { get; set; }

		[ModelProperty(nameof(OrderDetail), DataAssociationMultiplicity.Many, [nameof(OrderId)])]
		public abstract ICollection<OrderDetail> Details { get; set; }
	}

	[Model(Key = [nameof(OrderId), nameof(GoodsId)])]
	internal class OrderDetail
	{
		public ulong OrderId { get; set; }
		public ulong GoodsId { get; set; }

		public decimal Amount { get; set; }
		public decimal UnitPrice { get; set; }
		public decimal Discount { get; set; }

		[ModelProperty(Precision = 12, Scale = 4)]
		public double Quantity { get; set; }

		[ModelProperty(Length = 500)]
		public string Remark { get; set; }

		[ModelProperty(
			nameof(Order),
			DataAssociationMultiplicity.One,
			DataEntityComplexPropertyBehaviors.Principal,
			[nameof(OrderId)])]
		public Order Order { get; set; }
	}
}
