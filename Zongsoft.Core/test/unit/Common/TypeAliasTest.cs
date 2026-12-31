using System;
using System.Reflection;
using System.Runtime.Loader;
using System.Collections.Generic;

using Zongsoft.Tests;

namespace Zongsoft.Common.Tests;

public class TypeAliasTest
{
	#region 测试方法
	[Fact]
	public void TestParse()
	{
		Assert.Same(typeof(void), TypeAlias.Parse("void"));
		Assert.Same(typeof(object), TypeAlias.Parse(" object"));
		Assert.Same(typeof(object[]), TypeAlias.Parse("object []"));
		Assert.Same(typeof(object), TypeAlias.Parse("System.object"));
		Assert.Same(typeof(object[]), TypeAlias.Parse("System.object []"));

		Assert.Same(typeof(string), TypeAlias.Parse(" string "));
		Assert.Same(typeof(string[]), TypeAlias.Parse("string[ ]"));
		Assert.Same(typeof(string), TypeAlias.Parse("System.string"));
		Assert.Same(typeof(string[]), TypeAlias.Parse("System.string [ ]"));

		Assert.Same(typeof(int), TypeAlias.Parse(" int "));
		Assert.Same(typeof(int), TypeAlias.Parse("int32"));
		Assert.Same(typeof(int), TypeAlias.Parse("System.Int32"));
		Assert.Same(typeof(int?), TypeAlias.Parse("int? "));
		Assert.Same(typeof(int[]), TypeAlias.Parse("int [ ] "));
		Assert.Same(typeof(int?[]), TypeAlias.Parse(" int?[]"));

		Assert.Same(typeof(float), TypeAlias.Parse(" float "));
		Assert.Same(typeof(float), TypeAlias.Parse("Single"));
		Assert.Same(typeof(float), TypeAlias.Parse("System.Single"));
		Assert.Same(typeof(float?), TypeAlias.Parse("float? "));
		Assert.Same(typeof(float[]), TypeAlias.Parse(" float [ ] "));
		Assert.Same(typeof(float?[]), TypeAlias.Parse(" single?[]"));

		Assert.Same(typeof(Guid), TypeAlias.Parse(" GUID"));
		Assert.Same(typeof(Guid), TypeAlias.Parse(" system.guid"));
		Assert.Same(typeof(Guid?), TypeAlias.Parse("guid? "));
		Assert.Same(typeof(Guid[]), TypeAlias.Parse(" guid [] "));
		Assert.Same(typeof(Guid?[]), TypeAlias.Parse("guid?  [ ] "));

		Assert.Same(typeof(DateTime), TypeAlias.Parse("datetime"));
		Assert.Same(typeof(DateTime?), TypeAlias.Parse(" datetime?"));
		Assert.Same(typeof(DateTime[]), TypeAlias.Parse("datetime[]"));
		Assert.Same(typeof(DateTime?[]), TypeAlias.Parse("datetime? [ ]"));

		Assert.Same(typeof(DateOnly), TypeAlias.Parse("date"));
		Assert.Same(typeof(DateOnly), TypeAlias.Parse("dateOnly"));
		Assert.Same(typeof(DateOnly), TypeAlias.Parse("System.DateOnly"));
		Assert.Same(typeof(DateOnly?), TypeAlias.Parse("Date?"));
		Assert.Same(typeof(DateOnly?), TypeAlias.Parse("DateOnly?"));
		Assert.Same(typeof(DateOnly[]), TypeAlias.Parse("Date[]"));
		Assert.Same(typeof(DateOnly[]), TypeAlias.Parse("DateOnly[]"));
		Assert.Same(typeof(DateOnly?[]), TypeAlias.Parse("Date?[]"));
		Assert.Same(typeof(DateOnly?[]), TypeAlias.Parse("DateOnly?[]"));

		Assert.Same(typeof(TimeOnly), TypeAlias.Parse("time"));
		Assert.Same(typeof(TimeOnly), TypeAlias.Parse("timeOnly"));
		Assert.Same(typeof(TimeOnly), TypeAlias.Parse("System.TimeOnly"));
		Assert.Same(typeof(TimeOnly?), TypeAlias.Parse("Time?"));
		Assert.Same(typeof(TimeOnly?), TypeAlias.Parse("TimeOnly?"));
		Assert.Same(typeof(TimeOnly[]), TypeAlias.Parse("Time[]"));
		Assert.Same(typeof(TimeOnly[]), TypeAlias.Parse("TimeOnly[]"));
		Assert.Same(typeof(TimeOnly?[]), TypeAlias.Parse("Time?[]"));
		Assert.Same(typeof(TimeOnly?[]), TypeAlias.Parse("TimeOnly?[]"));

		Assert.Same(typeof(TimeSpan), TypeAlias.Parse("TimeSpan"));
		Assert.Same(typeof(TimeSpan), TypeAlias.Parse("System.TimeSpan"));
		Assert.Same(typeof(TimeSpan?), TypeAlias.Parse("timespan?"));
		Assert.Same(typeof(TimeSpan[]), TypeAlias.Parse("timeSpan[]"));
		Assert.Same(typeof(TimeSpan?[]), TypeAlias.Parse("timeSpan?[]"));

		Assert.Same(typeof(Gender), TypeAlias.Parse("Zongsoft.Tests.Gender,Zongsoft.Core.Tests"));
		Assert.Same(typeof(Gender?), TypeAlias.Parse("Zongsoft.Tests.Gender?, Zongsoft.Core.Tests"));
		Assert.Same(typeof(Gender[]), TypeAlias.Parse("Zongsoft.Tests.Gender[ ],Zongsoft.Core.Tests"));
		Assert.Same(typeof(Gender?[]), TypeAlias.Parse("Zongsoft.Tests.Gender? [ ], Zongsoft.Core.Tests"));

		Assert.Same(typeof(Gender), TypeAlias.Parse("Zongsoft.Tests.Gender@Zongsoft.Core.Tests"));
		Assert.Same(typeof(Gender?), TypeAlias.Parse("Zongsoft.Tests.Gender?@Zongsoft.Core.Tests"));
		Assert.Same(typeof(Gender[]), TypeAlias.Parse("Zongsoft.Tests.Gender[]@Zongsoft.Core.Tests"));
		Assert.Same(typeof(Gender?[]), TypeAlias.Parse("Zongsoft.Tests.Gender?[]@Zongsoft.Core.Tests"));

		Assert.Same(typeof(IEnumerable<Gender>), TypeAlias.Parse("IEnumerable<Zongsoft.Tests.Gender@Zongsoft.Core.Tests>"));
		Assert.Same(typeof(IEnumerable<Gender?>), TypeAlias.Parse("IEnumerable<Zongsoft.Tests.Gender?@Zongsoft.Core.Tests>"));
		Assert.Same(typeof(IEnumerable<Gender[]>), TypeAlias.Parse("System.Collections.Generic.IEnumerable<Zongsoft.Tests.Gender[]@Zongsoft.Core.Tests>"));
		Assert.Same(typeof(IEnumerable<Gender?[]>), TypeAlias.Parse("System.Collections.Generic.IEnumerable<Zongsoft.Tests.Gender?[]@Zongsoft.Core.Tests>"));

		Assert.Same(typeof(IDictionary<string, Gender>), TypeAlias.Parse("IDictionary<string, Zongsoft.Tests.Gender@Zongsoft.Core.Tests>"));
		Assert.Same(typeof(IDictionary<string, Gender?>), TypeAlias.Parse("IDictionary<string, Zongsoft.Tests.Gender?@Zongsoft.Core.Tests>"));
		Assert.Same(typeof(IDictionary<string, Gender[]>), TypeAlias.Parse("System.Collections.Generic.IDictionary<string, Zongsoft.Tests.Gender[]@Zongsoft.Core.Tests>"));
		Assert.Same(typeof(IDictionary<string, Gender?[]>), TypeAlias.Parse("System.Collections.Generic.IDictionary<string, Zongsoft.Tests.Gender?[]@Zongsoft.Core.Tests>"));

		var tupleType = typeof(Tuple<ValueTuple<Zongsoft.Data.Range<int>>, ValueTuple<Zongsoft.Data.Range<DateTime>?>, ValueTuple<Zongsoft.Data.Range<DateTime>[]>, ValueTuple<Zongsoft.Data.Range<DateTime>?[]>>);
		Assert.Same(tupleType, TypeAlias.Parse(tupleType.FullName));
		Assert.Same(tupleType, TypeAlias.Parse("Tuple<ValueTuple<Range<int>>, ValueTuple<Zongsoft.Data.Range<DateTime>?>, ValueTuple<Zongsoft.Data.Range<DateTime>[]>, ValueTuple<Range<DateTime>?[]>>"));

		tupleType = typeof(ValueTuple<string, DateOnly?, byte[], Guid?[], Zongsoft.Data.Range<DateTime>?[], Zongsoft.Data.ConditionOperator?[]>);
		Assert.Same(tupleType, TypeAlias.Parse(tupleType.FullName));
		Assert.Same(tupleType, TypeAlias.Parse("ValueTuple<string, date? ,binary , guid?[], RANGE<datetime>?[], Zongsoft.Data.ConditionOperator? [ ]@Zongsoft.Core >"));
	}

	[Fact]
	public void TestParseNested()
	{
		Assert.Same(typeof(NestedClass), TypeAlias.Parse("Zongsoft.Common.Tests.TypeAliasTest+NestedClass@Zongsoft.Core.Tests"));
		Assert.Same(typeof(NestedStruct), TypeAlias.Parse("Zongsoft.Common.Tests.TypeAliasTest+NestedStruct@Zongsoft.Core.Tests"));

		Assert.Same(typeof(NestedClass.DeepenedClass), TypeAlias.Parse("Zongsoft.Common.Tests.TypeAliasTest+NestedClass+DeepenedClass@Zongsoft.Core.Tests"));
		Assert.Same(typeof(NestedClass.DeepenedStruct), TypeAlias.Parse("Zongsoft.Common.Tests.TypeAliasTest+NestedClass+DeepenedStruct@Zongsoft.Core.Tests"));

		Assert.Same(typeof(NestedStruct.DeepenedClass), TypeAlias.Parse("Zongsoft.Common.Tests.TypeAliasTest+NestedStruct+DeepenedClass@Zongsoft.Core.Tests"));
		Assert.Same(typeof(NestedStruct.DeepenedStruct), TypeAlias.Parse("Zongsoft.Common.Tests.TypeAliasTest+NestedStruct+DeepenedStruct@Zongsoft.Core.Tests"));
	}

	[Fact]
	public void TestGetAlias()
	{
		Assert.Equal("object", TypeAlias.GetAlias(typeof(object)), true);
		Assert.Equal("object[]", TypeAlias.GetAlias(typeof(object[])), true);
		Assert.Equal("DBNull", TypeAlias.GetAlias(typeof(DBNull)), true);
		Assert.Equal("DBNull[]", TypeAlias.GetAlias(typeof(DBNull[])), true);

		Assert.Equal("void", TypeAlias.GetAlias(typeof(void)), true);
		Assert.Equal("string", TypeAlias.GetAlias(typeof(string)), true);
		Assert.Equal("string[]", TypeAlias.GetAlias(typeof(string[])), true);

		Assert.Equal("int32", TypeAlias.GetAlias(typeof(int)), true);
		Assert.Equal("int32?", TypeAlias.GetAlias(typeof(int?)), true);
		Assert.Equal("int32[]", TypeAlias.GetAlias(typeof(int[])), true);
		Assert.Equal("int32?[]", TypeAlias.GetAlias(typeof(int?[])), true);

		Assert.Equal("Single", TypeAlias.GetAlias(typeof(float)), true);
		Assert.Equal("Single?", TypeAlias.GetAlias(typeof(float?)), true);
		Assert.Equal("Single[]", TypeAlias.GetAlias(typeof(float[])), true);
		Assert.Equal("Single?[]", TypeAlias.GetAlias(typeof(float?[])), true);

		Assert.Equal("Date", TypeAlias.GetAlias(typeof(DateOnly)), true);
		Assert.Equal("Date?", TypeAlias.GetAlias(typeof(DateOnly?)), true);
		Assert.Equal("date[]", TypeAlias.GetAlias(typeof(DateOnly[])), true);
		Assert.Equal("date?[]", TypeAlias.GetAlias(typeof(DateOnly?[])), true);

		Assert.Equal("Range<Timestamp>", TypeAlias.GetAlias(typeof(Zongsoft.Data.Range<DateTimeOffset>)), true);
		Assert.Equal("Range<Timestamp>?", TypeAlias.GetAlias(typeof(Zongsoft.Data.Range<DateTimeOffset>?)), true);
		Assert.Equal("Range<Timestamp>[]", TypeAlias.GetAlias(typeof(Zongsoft.Data.Range<DateTimeOffset>[])), true);
		Assert.Equal("Range<Timestamp>?[]", TypeAlias.GetAlias(typeof(Zongsoft.Data.Range<DateTimeOffset>?[])), true);

		Assert.Equal("Zongsoft.Tests.Gender@Zongsoft.Core.Tests", TypeAlias.GetAlias(typeof(Gender)), true);
		Assert.Equal("Zongsoft.Tests.Gender?@Zongsoft.Core.Tests", TypeAlias.GetAlias(typeof(Gender?)), true);
		Assert.Equal("Zongsoft.Tests.Gender[]@Zongsoft.Core.Tests", TypeAlias.GetAlias(typeof(Gender[])), true);
		Assert.Equal("Zongsoft.Tests.Gender?[]@Zongsoft.Core.Tests", TypeAlias.GetAlias(typeof(Gender?[])), true);

		Assert.Equal("IEnumerable<Zongsoft.Tests.Gender@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(IEnumerable<Gender>)), true);
		Assert.Equal("IEnumerable<Zongsoft.Tests.Gender?@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(IEnumerable<Gender?>)), true);
		Assert.Equal("IEnumerable<Zongsoft.Tests.Gender[]@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(IEnumerable<Gender[]>)), true);
		Assert.Equal("IEnumerable<Zongsoft.Tests.Gender?[]@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(IEnumerable<Gender?[]>)), true);

		Assert.Equal("List<Zongsoft.Tests.Gender@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(List<Gender>)), true);
		Assert.Equal("List<Zongsoft.Tests.Gender?@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(List<Gender?>)), true);
		Assert.Equal("List<Zongsoft.Tests.Gender[]@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(List<Gender[]>)), true);
		Assert.Equal("List<Zongsoft.Tests.Gender?[]@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(List<Gender?[]>)), true);

		Assert.Equal("IDictionary<String, Zongsoft.Tests.Gender@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(IDictionary<string, Gender>)), true);
		Assert.Equal("IDictionary<String, Zongsoft.Tests.Gender?@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(IDictionary<string, Gender?>)), true);
		Assert.Equal("IDictionary<String, Zongsoft.Tests.Gender[]@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(IDictionary<string, Gender[]>)), true);
		Assert.Equal("IDictionary<String, Zongsoft.Tests.Gender?[]@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(IDictionary<string, Gender?[]>)), true);

		Assert.Equal("Dictionary<Range<DateTime>, Zongsoft.Tests.Gender@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(Dictionary<Zongsoft.Data.Range<DateTime>, Gender>)), true);
		Assert.Equal("Dictionary<Range<DateTime>?, Zongsoft.Tests.Gender?@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(Dictionary<Zongsoft.Data.Range<DateTime>?, Gender?>)), true);
		Assert.Equal("Dictionary<Range<DateTime>[], Zongsoft.Tests.Gender[]@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(Dictionary<Zongsoft.Data.Range<DateTime>[], Gender[]>)), true);
		Assert.Equal("Dictionary<Range<DateTime>?[], Zongsoft.Tests.Gender?[]@Zongsoft.Core.Tests>", TypeAlias.GetAlias(typeof(Dictionary<Zongsoft.Data.Range<DateTime>?[], Gender?[]>)), true);

		var tupleType = typeof(Tuple<ValueTuple<Zongsoft.Data.Range<int>>, ValueTuple<Zongsoft.Data.Range<DateTime>?>, ValueTuple<Zongsoft.Data.Range<DateTime>[]>, ValueTuple<Zongsoft.Data.Range<DateTime>?[]>>);
		var tupleAlias = "Tuple<ValueTuple<Range<Int32>>, ValueTuple<Range<DateTime>?>, ValueTuple<Range<DateTime>[]>, ValueTuple<Range<DateTime>?[]>>";
		Assert.Equal(tupleAlias, tupleType.GetAlias());

		tupleType = typeof(ValueTuple<string, DateOnly?, byte[], Guid?[], Zongsoft.Data.Range<DateTime>?[], Zongsoft.Data.ConditionOperator?[]>);
		tupleAlias = "ValueTuple<String, Date?, Byte[], Guid?[], Range<DateTime>?[], Zongsoft.Data.ConditionOperator?[]@Zongsoft.Core>";
		Assert.Equal(tupleAlias, tupleType.GetAlias());

		tupleType = typeof(Nullable<>).MakeGenericType(tupleType);
		tupleAlias += '?';
		Assert.Equal(tupleAlias, tupleType.GetAlias());

		tupleType = tupleType.MakeArrayType();
		tupleAlias += "[]";
		Assert.Equal(tupleAlias, tupleType.GetAlias());
	}

	[Fact]
	public void TestGetAliasNested()
	{
		Assert.Equal("Zongsoft.Common.Tests.TypeAliasTest+NestedClass@Zongsoft.Core.Tests", TypeAlias.GetAlias(typeof(NestedClass)));
		Assert.Equal("Zongsoft.Common.Tests.TypeAliasTest+NestedStruct@Zongsoft.Core.Tests", TypeAlias.GetAlias(typeof(NestedStruct)));

		Assert.Equal("Zongsoft.Common.Tests.TypeAliasTest+NestedClass+DeepenedClass@Zongsoft.Core.Tests", TypeAlias.GetAlias(typeof(NestedClass.DeepenedClass)));
		Assert.Equal("Zongsoft.Common.Tests.TypeAliasTest+NestedClass+DeepenedStruct@Zongsoft.Core.Tests", TypeAlias.GetAlias(typeof(NestedClass.DeepenedStruct)));

		Assert.Equal("Zongsoft.Common.Tests.TypeAliasTest+NestedStruct+DeepenedClass@Zongsoft.Core.Tests", TypeAlias.GetAlias(typeof(NestedStruct.DeepenedClass)));
		Assert.Equal("Zongsoft.Common.Tests.TypeAliasTest+NestedStruct+DeepenedStruct@Zongsoft.Core.Tests", TypeAlias.GetAlias(typeof(NestedStruct.DeepenedStruct)));
	}

	[Fact]
	public void AssemblyQualifiedArguments()
	{
		Roundtrip(typeof(PropertyToken<string>), "Zongsoft.Tests.PropertyToken<String>@Zongsoft.Core.Tests");
		Roundtrip(typeof(Dictionary<Gender, string>), "Dictionary<Zongsoft.Tests.Gender@Zongsoft.Core.Tests, String>");
		Roundtrip(typeof(Dictionary<PropertyToken<byte[]>?[], Gender>),
			"Dictionary<Zongsoft.Tests.PropertyToken<Byte[]>?[]@Zongsoft.Core.Tests, Zongsoft.Tests.Gender@Zongsoft.Core.Tests>");
		Roundtrip(typeof(PropertyToken<PropertyToken<Gender>>[]),
			"Zongsoft.Tests.PropertyToken<Zongsoft.Tests.PropertyToken<Zongsoft.Tests.Gender@Zongsoft.Core.Tests>@Zongsoft.Core.Tests>[]@Zongsoft.Core.Tests");

		Assert.Same(typeof(Dictionary<Gender, int>), TypeAlias.Parse("Dictionary<Zongsoft.Tests.Gender@Zongsoft.Core.Tests , Int32>"));
		Assert.Same(typeof(PropertyToken<int>), TypeAlias.Parse("Zongsoft.Tests.PropertyToken<Int32>, Zongsoft.Core.Tests"));
		Assert.Same(typeof(Tuple<int>), TypeAlias.Parse("Tuple<Int32>@System.Private.CoreLib"));
	}

	[Fact]
	public void NestedGenericTypes()
	{
		Roundtrip(typeof(List<int>.Enumerator), "List<Int32>+Enumerator");
		Roundtrip(typeof(Dictionary<string, int>.KeyCollection), "Dictionary<String, Int32>+KeyCollection");
		Roundtrip(typeof(Dictionary<string, int>.KeyCollection.Enumerator?[]), "Dictionary<String, Int32>+KeyCollection+Enumerator?[]");
		Roundtrip(typeof(Dictionary<string, int>.AlternateLookup<long>), "Dictionary<String, Int32>+AlternateLookup<Int64>");
		Roundtrip(typeof(Outer<Gender>.Item<int>.Detail<string>[]),
			"Zongsoft.Common.Tests.TypeAliasTest+Outer<Zongsoft.Tests.Gender@Zongsoft.Core.Tests>+Item<Int32>+Detail<String>[]@Zongsoft.Core.Tests");
		Roundtrip(typeof(List<Outer<int>.Item<string>.Detail<Gender>>),
			"List<Zongsoft.Common.Tests.TypeAliasTest+Outer<Int32>+Item<String>+Detail<Zongsoft.Tests.Gender@Zongsoft.Core.Tests>@Zongsoft.Core.Tests>");
		Roundtrip(typeof(Data.DataServiceBase<string>.Options.Deletion),
			"Zongsoft.Data.DataServiceBase<String>+Options+Deletion@Zongsoft.Core");

		Assert.Equal("Zongsoft.Common.Tests.TypeAliasTest+Outer<Zongsoft.Tests.Gender>+Item<Int32>+Detail<String>[]",
			typeof(Outer<Gender>.Item<int>.Detail<string>[]).GetAlias(true));
		Assert.Same(typeof(List<int>.Enumerator), TypeAlias.Parse("list<int>+enumerator"));
		Assert.False(TypeAlias.TryParse("List<int>+enumerator", false, out _));
	}

	[Fact]
	public void SystemTypeNames()
	{
		Roundtrip(typeof(Uri), "Uri@System.Private.Uri");
		Roundtrip(typeof(Console), "Console@System.Console");
		Roundtrip(typeof(System.Range), "System.Range");
		Roundtrip(typeof(Data.Range<int>), "Range<Int32>");
		Roundtrip(typeof(List<Uri>), "List<Uri@System.Private.Uri>");

		Assert.Equal("Uri", typeof(Uri).GetAlias(true));
		Assert.Same(typeof(Uri), TypeAlias.Parse("Uri, System.Private.Uri"));
		Assert.Same(typeof(Version), TypeAlias.Parse("Version@System.Runtime"));
		Assert.Same(typeof(Environment.SpecialFolder), TypeAlias.Parse("Environment+SpecialFolder@System.Runtime"));
	}

	[Fact]
	public void RegisteredNestedAliases()
	{
		// 使用独立的程序集加载上下文，避免修改其他测试共享的别名表。
		var context = new AssemblyLoadContext(null, isCollectible: true);

		try
		{
			var type = context.LoadFromAssemblyPath(typeof(TypeAlias).Assembly.Location).GetType(typeof(TypeAlias).FullName);
			var aliases = type.GetProperty(nameof(TypeAlias.Aliases)).GetValue(null);
			var map = aliases.GetType().GetMethod(nameof(TypeAlias.Aliases.Map)).CreateDelegate<Func<string, Type, bool>>(aliases);
			var parse = type.GetMethod(nameof(TypeAlias.Parse), [typeof(string), typeof(bool), typeof(bool)]).CreateDelegate<Func<string, bool, bool, Type>>();
			var format = type.GetMethod(nameof(TypeAlias.GetAlias)).CreateDelegate<Func<Type, bool, string>>();

			Assert.True(map("Catalog+Gender", typeof(Gender)));
			Assert.True(map("Environment+SpecialFolder", typeof(NestedStruct)));

			Assert.Same(typeof(Gender), parse("Catalog+Gender", true, true));
			Assert.Same(typeof(Gender?[]), parse("Catalog+Gender?[]", true, true));
			Assert.Same(typeof(List<Gender>), parse("List<Catalog+Gender>", true, true));

			Assert.Same(typeof(NestedStruct), parse("Environment+SpecialFolder", true, true));
			Assert.Same(typeof(NestedStruct[,]), parse("Environment+SpecialFolder[,]", true, true));
			Assert.Same(typeof(List<NestedStruct>), parse("List<Environment+SpecialFolder>", true, true));

			Assert.Equal("Environment+SpecialFolder", format(typeof(NestedStruct), false));
			Assert.Equal("System.Environment+SpecialFolder", format(typeof(Environment.SpecialFolder), false));

			foreach(var expected in new[] { typeof(NestedStruct), typeof(NestedStruct[]), typeof(Environment.SpecialFolder), typeof(Environment.SpecialFolder[]) })
				Assert.Same(expected, parse(format(expected, false), true, true));
		}
		finally
		{
			context.Unload();
		}
	}

	[Fact]
	public void NestedNameCasing()
	{
		const string AMBIGUOUS = "Zongsoft.Common.Tests.TypeAliasTest+CaseTest+item@Zongsoft.Core.Tests";

		Roundtrip(typeof(CaseTest.Item), "Zongsoft.Common.Tests.TypeAliasTest+CaseTest+Item@Zongsoft.Core.Tests");
		Roundtrip(typeof(CaseTest.ITEM), "Zongsoft.Common.Tests.TypeAliasTest+CaseTest+ITEM@Zongsoft.Core.Tests");

		Assert.False(TypeAlias.TryParse(AMBIGUOUS, out var result));
		Assert.Null(result);
		Assert.Throws<AmbiguousMatchException>(() => TypeAlias.Parse(AMBIGUOUS));
		Assert.Throws<AmbiguousMatchException>(() => TypeAlias.Parse("Sample.Type", null, (_, _, _) => throw new AmbiguousMatchException(), false));
	}

	[Fact]
	public void ArrayTypes()
	{
		Roundtrip(typeof(int[][]), "Int32[][]");
		Roundtrip(typeof(int[,]), "Int32[,]");
		Roundtrip(typeof(int[,,]), "Int32[,,]");
		Roundtrip(typeof(int?[][]), "Int32?[][]");
		Roundtrip(typeof(int[][,]), "Int32[][,]");
		Roundtrip(typeof(int[,][]), "Int32[,][]");
		Roundtrip(typeof(List<byte[][]>), "List<Byte[][]>");
		Roundtrip(typeof(Dictionary<int[,], Gender?[,][]>), "Dictionary<Int32[,], Zongsoft.Tests.Gender?[,][]@Zongsoft.Core.Tests>");
		Roundtrip(typeof(Outer<byte[][]>.Item<Guid[,]>.Detail<int>[][,]),
			"Zongsoft.Common.Tests.TypeAliasTest+Outer<Byte[][]>+Item<Guid[,]>+Detail<Int32>[][,]@Zongsoft.Core.Tests");

		Assert.Same(typeof(int?[,][]), TypeAlias.Parse(" Int32? [ , ] [ ] "));
		Assert.Same(typeof(Gender[,]), TypeAlias.Parse("Zongsoft.Tests.Gender[,], Zongsoft.Core.Tests"));
		Assert.Same(typeof(int).MakeArrayType(32), TypeAlias.Parse($"Int32[{new string(',', 31)}]"));
		Assert.False(TypeAlias.TryParse($"Int32[{new string(',', 32)}]", out _));
	}

	[Fact]
	public void NonVectorArrays()
	{
		var vector = typeof(int[]);
		var array = typeof(int).MakeArrayType(1);

		Roundtrip(vector, "Int32[]");
		Roundtrip(array, "Int32[*]");
		Roundtrip(array.MakeArrayType(), "Int32[][*]");
		Roundtrip(vector.MakeArrayType(1), "Int32[*][]");
		Roundtrip(array.MakeArrayType(1), "Int32[*][*]");
		Roundtrip(typeof(List<>).MakeGenericType(array), "List<Int32[*]>");
		Roundtrip(typeof(Gender?).MakeArrayType(1).MakeArrayType().MakeArrayType(2),
			"Zongsoft.Tests.Gender?[,][][*]@Zongsoft.Core.Tests");

		Assert.Same(array, TypeAlias.Parse(" Int32 [ * ] "));
		Assert.Same(typeof(int[,]), TypeAlias.Parse("Int32[,]"));
	}

	[Fact]
	public void ResolveNestedDefinition()
	{
		var names = new List<string>();
		var resolved = TypeAlias.Parse("Sample.Container<Int32>+Item<String>+Detail<Guid>@Sample", name =>
		{
			names.Add(name.Name);
			return typeof(Outer<>).Assembly;
		}, (assembly, name, ignoreCase) =>
		{
			Assert.Same(typeof(Outer<>).Assembly, assembly);
			Assert.False(ignoreCase);
			names.Add(name);
			return typeof(Outer<>);
		}, ignoreCase: false);

		Assert.Equal(["Sample", "Sample.Container`1"], names);
		Assert.Same(typeof(Outer<int>.Item<string>.Detail<Guid>), resolved);

		Assert.Throws<NotSupportedException>(() => TypeAlias.Parse("List<Sample.Type@Sample>",
			_ => throw new NotSupportedException(), null, throwException: false));
	}

	[Theory]
	[InlineData("List<Missing.Type>", typeof(TypeLoadException))]
	[InlineData("List<Missing.Type<Int32>>", typeof(TypeLoadException))]
	[InlineData("List<Int32", typeof(InvalidOperationException))]
	[InlineData("List<>", typeof(InvalidOperationException))]
	[InlineData("List<Int32,>", typeof(InvalidOperationException))]
	[InlineData("List<Int32>>", typeof(InvalidOperationException))]
	[InlineData("List<Int32>@", typeof(InvalidOperationException))]
	[InlineData("List<Int32>+", typeof(InvalidOperationException))]
	[InlineData("List<Int32>+Missing", typeof(TypeLoadException))]
	[InlineData("List<Int32>+Enumerator<String>", typeof(TypeLoadException))]
	[InlineData("Dictionary<Int32>", typeof(TypeLoadException))]
	[InlineData("Dictionary<Int32>+AlternateLookup<String, Int64>", typeof(TypeLoadException))]
	[InlineData("Dictionary<Int32, String>+AlternateLookup", typeof(TypeLoadException))]
	[InlineData("Dictionary<Int32, String>+KeyCollection@A@B", typeof(InvalidOperationException))]
	[InlineData("Dictionary<Int32@, String>", typeof(InvalidOperationException))]
	[InlineData("Nullable<String>", typeof(ArgumentException))]
	[InlineData("String?", typeof(ArgumentException))]
	[InlineData("Int32[", typeof(InvalidOperationException))]
	[InlineData("List<Void>", typeof(ArgumentException))]
	[InlineData("List<Int32>+Enumerator<?>", typeof(InvalidOperationException))]
	[InlineData("Int32[**]", typeof(InvalidOperationException))]
	[InlineData("Int32[*,]", typeof(InvalidOperationException))]
	[InlineData("Int32[,*]", typeof(InvalidOperationException))]
	[InlineData("Int32[*", typeof(InvalidOperationException))]
	[InlineData("Int32[*,*]", typeof(InvalidOperationException))]
	[InlineData("Int32[*1]", typeof(InvalidOperationException))]
	[InlineData("List<Int32[*]>[*,,]", typeof(InvalidOperationException))]
	[InlineData("Int32[1]", typeof(InvalidOperationException))]
	[InlineData("Int32[,,", typeof(InvalidOperationException))]
	[InlineData("Int32[]]", typeof(InvalidOperationException))]
	[InlineData("Int32[[,]]", typeof(InvalidOperationException))]
	[InlineData("Int32[]?", typeof(InvalidOperationException))]
	[InlineData("Int32[,][", typeof(InvalidOperationException))]
	[InlineData("Int32[,].[,,]", typeof(InvalidOperationException))]
	[InlineData("Int32[,]@", typeof(InvalidOperationException))]
	[InlineData("List<Int32[,],>", typeof(InvalidOperationException))]
	[InlineData("List<Int32[],>", typeof(InvalidOperationException))]
	[InlineData("List<,Int32[,]>", typeof(InvalidOperationException))]
	[InlineData("List<Int32[,]>+", typeof(InvalidOperationException))]
	[InlineData("Int32@A.", typeof(InvalidOperationException))]
	[InlineData("Int32@A..B", typeof(InvalidOperationException))]
	[InlineData("List<Zongsoft.Tests.Gender@Zongsoft.Core.Tests,>", typeof(InvalidOperationException))]
	public void RejectInvalidTypes(string text, Type exceptionType)
	{
		Assert.False(TypeAlias.TryParse(text, out var type));
		Assert.Null(type);
		Assert.Throws(exceptionType, () => TypeAlias.Parse(text));
	}
	#endregion

	#region 辅助方法
	private static void Roundtrip(Type type, string expected)
	{
		var alias = TypeAlias.GetAlias(type);

		Assert.Equal(expected, alias);
		Assert.Same(type, TypeAlias.Parse(alias));
		Assert.True(TypeAlias.TryParse(alias, out var restored));
		Assert.Same(type, restored);
	}
	#endregion

	#region 嵌套类型
	private class CaseTest
	{
		public class Item { }
		public class ITEM { }
	}

	private class Outer<T>
	{
		public class Item<TValue>
		{
			public class Detail<TDetail> { }
		}
	}

	private class NestedClass
	{
		public class DeepenedClass() { }
		public struct DeepenedStruct { }
	}

	private struct NestedStruct
	{
		public class DeepenedClass() { }
		public struct DeepenedStruct { }
	}
	#endregion
}
