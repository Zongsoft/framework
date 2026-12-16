using System;
using System.Reflection;

namespace Zongsoft.Reflection.Tests;

public class ReflectorTest
{
	[Fact]
	public void TestValueType()
	{
		var today = DateTime.Today;
		var target = new MyValue(5);

		Assert.Equal(100, (int)Reflector.GetValue(ref target, nameof(MyValue.IntegerField)));
		Assert.Equal(123.05m, (decimal)Reflector.GetValue(ref target, nameof(MyValue.DecimalProperty)));
		Assert.Equal("StringField", (string)Reflector.GetValue(ref target, nameof(MyValue.StringField)));
		Assert.Equal("StringProperty", (string)Reflector.GetValue(ref target, nameof(MyValue.StringProperty)));
		Assert.Null(Reflector.GetValue(ref target, nameof(MyValue.NullableField)));
		Assert.Null(Reflector.GetValue(ref target, nameof(MyValue.NullableProperty)));

		Assert.Equal("#0", Reflector.GetValue(ref target, "Item", 0));
		Assert.Equal("#1", Reflector.GetValue(ref target, "Item", 1));
		Assert.Equal("#2", Reflector.GetValue(ref target, "Item", 2));
		Assert.Equal("#3", Reflector.GetValue(ref target, "Item", 3));
		Assert.Equal("#4", Reflector.GetValue(ref target, "Item", 4));

		Reflector.SetValue(ref target, nameof(MyValue.IntegerField), 200);
		Reflector.SetValue(ref target, nameof(MyValue.DecimalProperty), 456.78);
		Reflector.SetValue(ref target, nameof(MyValue.StringField), "NewStringField");
		Reflector.SetValue(ref target, nameof(MyValue.StringProperty), "NewStringProperty");

		Assert.Equal(200, (int)Reflector.GetValue(ref target, nameof(MyValue.IntegerField)));
		Assert.Equal(System.Convert.ToDecimal(456.78), (decimal)Reflector.GetValue(ref target, nameof(MyValue.DecimalProperty)));
		Assert.Equal("NewStringField", (string)Reflector.GetValue(ref target, nameof(MyValue.StringField)));
		Assert.Equal("NewStringProperty", (string)Reflector.GetValue(ref target, nameof(MyValue.StringProperty)));

		Reflector.SetValue(ref target, nameof(MyValue.NullableField), today);
		Assert.Equal(today, Reflector.GetValue(ref target, nameof(MyValue.NullableField)));
		Reflector.SetValue(ref target, nameof(MyValue.NullableProperty), today);
		Assert.Equal(today, Reflector.GetValue(ref target, nameof(MyValue.NullableProperty)));

		Reflector.SetValue(ref target, nameof(MyValue.NullableField), null);
		Assert.Null(Reflector.GetValue(ref target, nameof(MyValue.NullableField)));
		Reflector.SetValue(ref target, nameof(MyValue.NullableProperty), null);
		Assert.Null(Reflector.GetValue(ref target, nameof(MyValue.NullableProperty)));

		object obj = target;

		Reflector.SetValue(ref obj, nameof(MyValue.IntegerField), 300);
		Reflector.SetValue(ref obj, nameof(MyValue.DecimalProperty), 168.09);
		Reflector.SetValue(ref obj, nameof(MyValue.StringField), "MyStringField");
		Reflector.SetValue(ref obj, nameof(MyValue.StringProperty), "MyStringProperty");

		Assert.Equal(300, (int)Reflector.GetValue(ref obj, nameof(MyValue.IntegerField)));
		Assert.Equal(System.Convert.ToDecimal(168.09), (decimal)Reflector.GetValue(ref obj, nameof(MyValue.DecimalProperty)));
		Assert.Equal("MyStringField", (string)Reflector.GetValue(ref obj, nameof(MyValue.StringField)));
		Assert.Equal("MyStringProperty", (string)Reflector.GetValue(ref obj, nameof(MyValue.StringProperty)));

		Reflector.SetValue(ref obj, nameof(MyValue.NullableField), today);
		Assert.Equal(today, Reflector.GetValue(ref obj, nameof(MyValue.NullableField)));
		Reflector.SetValue(ref obj, nameof(MyValue.NullableProperty), today);
		Assert.Equal(today, Reflector.GetValue(ref obj, nameof(MyValue.NullableProperty)));

		Reflector.SetValue(ref obj, nameof(MyValue.NullableField), null);
		Assert.Null(Reflector.GetValue(ref obj, nameof(MyValue.NullableField)));
		Reflector.SetValue(ref obj, nameof(MyValue.NullableProperty), null);
		Assert.Null(Reflector.GetValue(ref obj, nameof(MyValue.NullableProperty)));
	}

	[Fact]
	public void TestClassType()
	{
		var today = DateTime.Today;
		var target = new MyClass(5);

		Assert.Equal(100, (int)Reflector.GetValue(ref target, nameof(MyClass.IntegerField)));
		Assert.Equal(123.05m, (decimal)Reflector.GetValue(ref target, nameof(MyClass.DecimalProperty)));
		Assert.Equal("StringField", (string)Reflector.GetValue(ref target, nameof(MyClass.StringField)));
		Assert.Equal("StringProperty", (string)Reflector.GetValue(ref target, nameof(MyClass.StringProperty)));
		Assert.Null(Reflector.GetValue(ref target, nameof(MyClass.NullableField)));
		Assert.Null(Reflector.GetValue(ref target, nameof(MyClass.NullableProperty)));

		Assert.Equal("#0", Reflector.GetValue(ref target, "Item", 0));
		Assert.Equal("#1", Reflector.GetValue(ref target, "Item", 1));
		Assert.Equal("#2", Reflector.GetValue(ref target, "Item", 2));
		Assert.Equal("#3", Reflector.GetValue(ref target, "Item", 3));
		Assert.Equal("#4", Reflector.GetValue(ref target, "Item", 4));

		Reflector.SetValue(ref target, nameof(MyClass.IntegerField), 200);
		Reflector.SetValue(ref target, nameof(MyClass.DecimalProperty), 456.78);
		Reflector.SetValue(ref target, nameof(MyClass.StringField), "NewStringField");
		Reflector.SetValue(ref target, nameof(MyClass.StringProperty), "NewStringProperty");

		Assert.Equal(200, (int)Reflector.GetValue(ref target, nameof(MyClass.IntegerField)));
		Assert.Equal(System.Convert.ToDecimal(456.78), (decimal)Reflector.GetValue(ref target, nameof(MyClass.DecimalProperty)));
		Assert.Equal("NewStringField", (string)Reflector.GetValue(ref target, nameof(MyClass.StringField)));
		Assert.Equal("NewStringProperty", (string)Reflector.GetValue(ref target, nameof(MyClass.StringProperty)));

		Reflector.SetValue(ref target, nameof(MyClass.NullableField), today);
		Assert.Equal(today, Reflector.GetValue(ref target, nameof(MyClass.NullableField)));
		Reflector.SetValue(ref target, nameof(MyClass.NullableProperty), today);
		Assert.Equal(today, Reflector.GetValue(ref target, nameof(MyClass.NullableProperty)));

		Reflector.SetValue(ref target, nameof(MyClass.NullableField), null);
		Assert.Null(Reflector.GetValue(ref target, nameof(MyClass.NullableField)));
		Reflector.SetValue(ref target, nameof(MyClass.NullableProperty), null);
		Assert.Null(Reflector.GetValue(ref target, nameof(MyClass.NullableProperty)));

		object obj = target;

		Reflector.SetValue(ref obj, nameof(MyClass.IntegerField), 300);
		Reflector.SetValue(ref obj, nameof(MyClass.DecimalProperty), 168.09);
		Reflector.SetValue(ref obj, nameof(MyClass.StringField), "MyStringField");
		Reflector.SetValue(ref obj, nameof(MyClass.StringProperty), "MyStringProperty");

		Assert.Equal(300, (int)Reflector.GetValue(ref obj, nameof(MyClass.IntegerField)));
		Assert.Equal(System.Convert.ToDecimal(168.09), (decimal)Reflector.GetValue(ref obj, nameof(MyClass.DecimalProperty)));
		Assert.Equal("MyStringField", (string)Reflector.GetValue(ref obj, nameof(MyClass.StringField)));
		Assert.Equal("MyStringProperty", (string)Reflector.GetValue(ref obj, nameof(MyClass.StringProperty)));

		Reflector.SetValue(ref obj, nameof(MyClass.NullableField), today);
		Assert.Equal(today, Reflector.GetValue(ref obj, nameof(MyClass.NullableField)));
		Reflector.SetValue(ref obj, nameof(MyClass.NullableProperty), today);
		Assert.Equal(today, Reflector.GetValue(ref obj, nameof(MyClass.NullableProperty)));

		Reflector.SetValue(ref obj, nameof(MyClass.NullableField), null);
		Assert.Null(Reflector.GetValue(ref obj, nameof(MyClass.NullableField)));
		Reflector.SetValue(ref obj, nameof(MyClass.NullableProperty), null);
		Assert.Null(Reflector.GetValue(ref obj, nameof(MyClass.NullableProperty)));
	}

	[Fact]
	public void GeneratedAccessorsWriteBackStructs()
	{
		var field = typeof(MyValue).GetField(nameof(MyValue.IntegerField));
		var property = typeof(MyValue).GetProperty(nameof(MyValue.DecimalProperty));
		var target = new MyValue(0);

		field.GenerateSetter<MyValue>()(ref target, "12");
		property.GenerateSetter<MyValue>()(ref target, 34);
		Assert.Equal(12, field.GenerateGetter<MyValue>()(ref target));
		Assert.Equal(34m, property.GenerateGetter<MyValue>()(ref target));

		object boxed = target;
		var original = boxed;
		field.GenerateSetter()(ref boxed, "56");
		var updated = boxed;
		property.GenerateSetter()(ref boxed, 78);

		Assert.Equal(12, ((MyValue)original).IntegerField);
		Assert.Equal(56, ((MyValue)updated).IntegerField);
		Assert.Equal(34m, ((MyValue)updated).DecimalProperty);
		Assert.Equal(78m, ((MyValue)boxed).DecimalProperty);
	}

	[Fact]
	public void AccessorsPreserveStructSideEffectsAndExceptions()
	{
		var target = new Counter();
		var next = typeof(Counter).GetProperty(nameof(Counter.Next));
		var failed = typeof(Counter).GetProperty(nameof(Counter.Failed));

		Assert.Equal(1, next.GetGetter<Counter>()(ref target));
		Assert.Equal(1, target.Count);
		Assert.Throws<InvalidOperationException>(() => failed.GetSetter<Counter>()(ref target, 2));
		Assert.Equal(2, target.Count);

		object boxed = target;
		Assert.Equal(3, next.GetGetter()(ref boxed));
		Assert.Equal(2, ((Counter)boxed).Count);
		Assert.Throws<InvalidOperationException>(() => failed.GetSetter()(ref boxed, 4));
		Assert.False(failed.TrySetValue(ref boxed, 5));
		Assert.Equal(2, ((Counter)boxed).Count);
	}

	[Fact]
	public void IndexerArgumentsUseDeclaredTypes()
	{
		var property = typeof(Counter).GetProperty("Item");
		var target = new Counter();
		var getter = property.GenerateGetter<Counter>();
		var setter = property.GenerateSetter<Counter>();

		setter(ref target, "12", 1L, "ignored");
		Assert.Equal(12, getter(ref target, 1L, "ignored"));
		Assert.Throws<ArgumentException>(() => setter(ref target, 0));
		Assert.Throws<InvalidCastException>(() => setter(ref target, 0, 1));
		Assert.Throws<NullReferenceException>(() => getter(ref target, new object[] { null }));
		Assert.False(property.TrySetValue(ref target, 0, 1L, 2L));
		Assert.False(property.TryGetValue(ref target, [1], out _));
		Assert.Equal(12, getter(ref target, 1L));

		setter(ref target, null, 1L);
		Assert.Null(getter(ref target, 1L));
	}

	[Fact]
	public void InvalidAssignmentsKeepExistingValues()
	{
		var target = new MyValue(0);
		var field = typeof(MyValue).GetField(nameof(MyValue.StringField));
		var property = typeof(MyValue).GetProperty(nameof(MyValue.DecimalProperty));

		Assert.Throws<InvalidCastException>(() => field.GetSetter<MyValue>()(ref target, 42));
		Assert.Throws<InvalidCastException>(() => property.GetSetter<MyValue>()(ref target, null));
		Assert.Equal("StringField", target.StringField);
		Assert.Equal(123.05m, target.DecimalProperty);
	}

	private struct Counter
	{
		private int? _value;

		public int Count;
		public int Next => ++this.Count;

		public int Failed
		{
			set
			{
				this.Count = value;
				throw new InvalidOperationException();
			}
		}

		public int? this[long index]
		{
			get => index == 1 ? _value : throw new ArgumentOutOfRangeException(nameof(index));
			set => _value = index == 1 ? value : throw new ArgumentOutOfRangeException(nameof(index));
		}
	}

	private class MyClass
	{
		#region 私有变量
		private readonly string[] _items;
		#endregion

		#region 公共字段
		public int IntegerField;
		public string StringField;
		public DateTime? NullableField;
		#endregion

		#region 构造函数
		public MyClass(int count)
		{
			_items = new string[count];

			for(int i = 0; i < count; i++)
			{
				_items[i] = "#" + i.ToString();
			}

			this.IntegerField = 100;
			this.StringField = "StringField";
			this.DecimalProperty = 123.05m;
			this.StringProperty = "StringProperty";
			this.NullableField = null;
		}
		#endregion

		#region 公共属性
		public decimal DecimalProperty { get; set; }
		public string StringProperty { get; set; }
		public DateTime? NullableProperty { get; set; }

		public string this[int index]
		{
			get => _items[index];
			set => _items[index] = value;
		}
		#endregion
	}

	private struct MyValue
	{
		#region 私有变量
		private readonly string[] _items;
		#endregion

		#region 公共字段
		public int IntegerField;
		public string StringField;
		public DateTime? NullableField;
		#endregion

		#region 构造函数
		public MyValue(int count)
		{
			_items = new string[count];

			for(int i = 0; i < count; i++)
			{
				_items[i] = "#" + i.ToString();
			}

			this.IntegerField = 100;
			this.StringField = "StringField";
			this.DecimalProperty = 123.05m;
			this.StringProperty = "StringProperty";
			this.NullableField = null;
			this.NullableProperty = null;
		}
		#endregion

		#region 公共属性
		public decimal DecimalProperty { get; set; }
		public string StringProperty { get; set; }
		public DateTime? NullableProperty { get; set; }

		public string this[int index]
		{
			get => _items[index];
			set => _items[index] = value;
		}
		#endregion
	}
}
