using System;
using System.Linq;
using System.Reflection;
using System.Numerics;
using System.Globalization;
using System.Collections.Generic;
using System.Collections;
using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Zongsoft.Serialization;

namespace Zongsoft.Quantities.Tests;

public class UnitTest
{
	[Theory]
	[InlineData("kg", "g", 1, 1000)]
	[InlineData("t", "kg", 1, 1000)]
	[InlineData("m3", "L", 1, 1000)]
	[InlineData("degC", "K", 0, 273.15)]
	[InlineData("degF", "degC", 32, 0)]
	[InlineData("degC", "degF", -40, -40)]
	[InlineData("kWh", "J", 1, 3600000)]
	[InlineData("kmh", "mps", 36, 10)]
	public void ConvertsCompatibleUnits(string source, string target, double value, double expected)
	{
		Assert.True(Unit.TryConvert(value, source, target, out var result));
		Assert.Equal(expected, result, 9);
		Assert.True(Unit.TryConvert(result, target, source, out var original));
		Assert.Equal(value, original, 9);
	}

	[Fact]
	public void ConvertsTypedValuesAndKeepsIntegerFractions()
	{
		var gram = Unit.Weight.Gram;
		var kilogram = Unit.Weight.Kilogram;
		Assert.Equal(0.001m, Assert.IsType<decimal>(gram.Convert(1, kilogram)));
		Assert.Equal(0.001m, Assert.IsType<decimal>(gram.Convert(1u, kilogram)));
		Assert.Equal(0.001m, Assert.IsType<decimal>(gram.Convert((byte)1, kilogram)));
		Assert.Equal(-0.001m, gram.Convert(-1L, kilogram));
		Assert.Equal(ulong.MaxValue * 0.001m, gram.Convert(ulong.MaxValue, kilogram));
		Assert.Equal(0.001m, gram.Convert(1m, kilogram));
		Assert.Equal(0.001d, Assert.IsType<double>(gram.Convert(1d, kilogram)), 12);
		Assert.Equal(0.001f, Assert.IsType<float>(gram.Convert(1f, kilogram)));
		Assert.Equal(0m, Unit.Temperature.Fahrenheit.Convert(32m, Unit.Temperature.Celsius));
	}

	[Fact]
	public void ConvertsDecimalValuesWhenOnlyAnIntermediateExceedsTheRange()
	{
		Assert.Equal(decimal.MaxValue / 24m, Unit.Time.Hour.Convert(decimal.MaxValue, Unit.Time.Day));
		Assert.Equal(44015645841257965329746639057m, Unit.Temperature.Fahrenheit.Convert(decimal.MaxValue, Unit.Temperature.Celsius));

		var minimum = Unit.Temperature.Celsius.Convert(-44015645841257965329746639092m, Unit.Temperature.Fahrenheit);
		Assert.InRange(Assert.IsType<decimal>(minimum), decimal.MinValue, decimal.MinValue + 3m);
		Assert.Throws<OverflowException>(() => Unit.Time.Day.Convert(decimal.MaxValue, Unit.Time.Hour));
	}

	[Fact]
	public void ReturnsNullOutsideTheFloatingPointRangeOrForAnIncompatibleUnit()
	{
		var gram = Unit.Weight.Gram;
		var kilogram = Unit.Weight.Kilogram;
		Assert.Null(kilogram.Convert(float.MaxValue, gram));
		Assert.Null(gram.Convert(float.Epsilon, kilogram));
		Assert.Null(kilogram.Convert(double.MaxValue, gram));
		Assert.Null(gram.Convert(double.NaN, kilogram));
		Assert.Null(gram.Convert(float.PositiveInfinity, kilogram));
		Assert.Null(gram.Convert(1f, Unit.Length.Meter));
		Assert.Null(gram.Convert(1m, Unit.Length.Meter));
		Assert.Null(gram.Convert(1d, null));
	}

	[Fact]
	public void PublicUnitFieldsMatchTheCatalogByKindAndCode()
	{
		var groups = typeof(Unit).GetNestedTypes().Where(type => type != typeof(Unit.Initializer));
		var kinds = Enum.GetValues<UnitKind>().Where(kind => kind != UnitKind.None);
		Assert.Equal(kinds.Select(kind => kind.ToString()).Order(), groups.Select(group => group.Name).Order());

		foreach(var group in groups)
		{
			Assert.True(group.IsAbstract && group.IsSealed);
			var kind = Enum.Parse<UnitKind>(group.Name);
			var units = Unit.Get(kind).ToHashSet();
			var fields = group.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
			Assert.NotEmpty(fields);

			foreach(var field in fields)
			{
				Assert.True(field.IsInitOnly);
				Assert.Equal(typeof(Unit), field.FieldType);
				var unit = Assert.IsType<Unit>(field.GetValue(null));
				Assert.True(units.Remove(unit));
				Assert.True(Unit.TryGet(unit.Code, out var found));
				Assert.Same(unit, found);
			}

			Assert.Empty(units);
		}
	}

	[Fact]
	public void CatalogHasCanonicalIdentities()
	{
		Assert.All(Unit.All, unit =>
		{
			Assert.True(Unit.TryGet(unit.Code.ToLowerInvariant(), out var found));
			Assert.Same(unit, found);
			Assert.False(string.IsNullOrWhiteSpace(unit.Name));
			Assert.False(string.IsNullOrEmpty(unit.Symbol));
		});
		Assert.True(Unit.TryGet("kg", out var kilogram));
		Assert.Same(Unit.Weight.Kilogram, kilogram);
		Assert.Single(kilogram.Symbol);
		Assert.Contains(kilogram, Unit.Get(UnitKind.Weight));
		Assert.Equal(Unit.All.Count, Enum.GetValues<UnitKind>().Sum(kind => Unit.Get(kind).Count()));

		Assert.False(Unit.TryConvert(0, "g", "m", out _));
		Assert.False(Unit.TryConvert(0, "missing", "missing", out _));
	}

	[Fact]
	public void ResolvesCodesBeforeSymbolsAndMatchesNamesOnlyInTheRequestedCulture()
	{
		var pack = new NamedUnit("PACK", "p", "样品包");
		var box = new NamedUnit("BOX", "pack", "p");
		var units = new Dictionary<string, IUnit> { [box.Code] = box, [pack.Code] = pack };
		var culture = CultureInfo.GetCultureInfo("zh-Hans");

		Assert.True(Unit.TryResolve(" pack ", units, culture, out var unit));
		Assert.Same(pack, unit);
		Assert.True(Unit.TryResolve("p", units, out unit));
		Assert.Same(pack, unit);
		Assert.False(Unit.TryResolve("P", units, out _));
		Assert.False(Unit.TryResolve("p", units, culture, out unit));
		Assert.Null(unit);
		Assert.True(Unit.TryResolve("样品包", units, culture, out unit));
		Assert.Same(pack, unit);
		Assert.False(Unit.TryResolve("样品包", units, CultureInfo.InvariantCulture, out _));
		Assert.False(Quantity.TryParse("1(样品包)", units, out _));
		Assert.False(Unit.TryResolve("kg", units, out _));
	}

	[Theory]
	[InlineData("kg")]
	[InlineData("㎏")]
	public void ResolvesCompatibleSymbolFormsInBothBuiltinsAndSuppliedUnits(string text)
	{
		Assert.True(Unit.TryResolve(text, null, out var unit));
		Assert.Same(Unit.Weight.Kilogram, unit);

		var pack = new NamedUnit("PACK", "kg", "样品包");
		var units = new Dictionary<string, IUnit> { [pack.Code] = pack };
		Assert.True(Unit.TryResolve(text, units, out unit));
		Assert.Same(pack, unit);
		Assert.Same(pack, Quantity.Parse($"1({text})", units).Unit);
	}

	[Theory]
	[InlineData("s", "s")]
	[InlineData("S", "siemens")]
	[InlineData("h", "h")]
	[InlineData("H", "henry")]
	[InlineData("t", "t")]
	[InlineData("T", "tesla")]
	[InlineData("μm", "um")]
	[InlineData("µm", "um")]
	[InlineData("公斤", "kg")]
	[InlineData("千克", "kg")]
	[InlineData("m/s", "mps")]
	[InlineData("m/s²", "mps2")]
	public void ResolvesSymbolsAndAliases(string token, string code)
	{
		Assert.True(Unit.TryResolve(token, null, out var unit));
		Assert.Same(Unit.Parse(code), unit);
	}

	[Fact]
	public void AllCanonicalCodesAndSymbolsRoundTrip()
	{
		foreach(var unit in Unit.All)
		{
			Assert.True(Unit.TryResolve(unit.Symbol, null, out var bySymbol), unit.Code);
			Assert.Same(unit, bySymbol);
			Assert.Same(unit, Quantity.Parse(new Quantity(1m, unit).ToString()).Unit);
		}

		Assert.Same(Unit.Time.Second, Unit.Parse("S"));
		Assert.False(Unit.TryResolve("C45", null, out _));
		Assert.False(Unit.TryParse("4H", out _));
	}

	private sealed class NamedUnit(string code, string symbol, string name) : IUnit
	{
		public string Code => code;
		public string Symbol => symbol;
		public string Name => name;
		public string GetName(CultureInfo culture) => culture.TwoLetterISOLanguageName == "zh" ? name : code;
	}

	[Fact]
	public void GenericEqualityWorksForUnitContractsAndCurrencies()
	{
		AssertEquality<Unit>(Unit.Weight.Kilogram, Unit.Parse("kg"), Unit.Weight.Gram);
		AssertEquality<IUnit>(Unit.Weight.Kilogram, Unit.Parse("kg"), Unit.Weight.Gram);
		AssertEquality<Currency>(Currency.Parse("xqz"), Currency.Parse("XQZ"), Currency.Dollar.US);
	}

	private static void AssertEquality<T>(T first, T same, T different) where T : class, IEquatable<T>, IEqualityOperators<T, T, bool>
	{
		Assert.True(first.Equals(same));
		Assert.True(first == same);
		Assert.True(first != different);
		Assert.True(first != null);
		Assert.True(default(T) == null);
		Assert.Contains(same, new HashSet<T> { first });
	}

	[Fact]
	public void ParsesStableCodesThroughBothInterfaces()
	{
		VerifyCode("inr", Currency.Rupee.IN, "€");
		VerifyCode("jin", Unit.Weight.ChineseJin, "斤");
		VerifyCode("nm", Unit.Length.Nanometer, "XYZ");
	}

	[Fact]
	public void ConfigurationAndTypeDescriptorUseCodes()
	{
		var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
		{
			["Currency"] = "cny",
			["Unit"] = "kg",
		}).Build();
		Assert.Same(Currency.Yuan.CN, config.GetValue<Currency>("Currency"));
		Assert.Same(Unit.Weight.Kilogram, config.GetValue<Unit>("Unit"));

		var currencies = TypeDescriptor.GetConverter(typeof(Currency));
		var units = TypeDescriptor.GetConverter(typeof(Unit));
		Assert.Equal("CNY", currencies.ConvertToInvariantString(Currency.Yuan.CN));
		Assert.Equal("kg", units.ConvertToInvariantString(Unit.Weight.Kilogram));
		Assert.Equal("XQZ", Assert.IsType<Currency>(currencies.ConvertFromInvariantString("xqz")).Code);
		Assert.Throws<FormatException>(() => currencies.ConvertFromInvariantString("C1Y"));
		Assert.Throws<FormatException>(() => units.ConvertFromInvariantString("XYZ"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ValuesAndDictionaryKeysUseCanonicalCodes(bool framework)
	{
		var options = GetOptions(framework);
		var unit = Unit.Weight.Kilogram;
		Assert.Equal("\"kg\"", JsonSerializer.Serialize(unit, options));
		Assert.Equal("\"USD\"", JsonSerializer.Serialize(Currency.Dollar.US, options));
		Assert.Same(unit, JsonSerializer.Deserialize<Unit>("\"kg\"", options));
		Assert.Same(Currency.Dollar.US, JsonSerializer.Deserialize<Currency>("\"u\\u0073d\"", options));
		Assert.Equal("XQZ", JsonSerializer.Deserialize<Currency>("\"xqz\"", options).Code);
		Assert.Null(JsonSerializer.Deserialize<Currency>("null", options));
		Assert.Equal("null", JsonSerializer.Serialize<Unit>(null, options));

		var byCurrency = JsonSerializer.Deserialize<Dictionary<Currency, Unit>>("{\"cny\":\"kg\",\"xqz\":null}", options);
		Assert.Same(unit, byCurrency[Currency.Yuan.CN]);
		Assert.Null(byCurrency[Currency.Parse("XQZ")]);
		Assert.Equal("{\"CNY\":\"kg\",\"XQZ\":null}", JsonSerializer.Serialize(byCurrency, options));

		var byUnit = JsonSerializer.Deserialize<Dictionary<Unit, Currency>>("{\"kg\":\"usd\"}", options);
		Assert.Same(Currency.Dollar.US, byUnit[unit]);
		Assert.Equal("{\"kg\":\"USD\"}", JsonSerializer.Serialize(byUnit, options));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RejectsInvalidCodesAndJsonTokens(bool framework)
	{
		var options = GetOptions(framework);
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Currency>("\"C1Y\"", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Unit>("\"XYZ\"", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Currency>("{\"Code\":\"CNY\"}", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Unit>("42", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Currency, int>>("{\"$\":1}", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Unit, int>>("{\"XYZ\":1}", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<string, Unit>>("{\"unit\":\"XYZ\"}", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<string, Currency>>("{\"currency\":true}", options));
	}

	[Fact]
	public void FrameworkPreservesCodesInTypifiedAndUntypedDictionaries()
	{
		var options = new TextSerializationOptions { NamingConvention = SerializationNamingConvention.Camel, Typified = true };
		var value = new Dictionary<Currency, Unit> { [Currency.Yuan.CN] = Unit.Weight.Kilogram };
		var json = Serializer.Json.Serialize(value, options);
		using var document = JsonDocument.Parse(json);
		Assert.True(document.RootElement.TryGetProperty("CNY", out _));
		var copy = Serializer.Json.Deserialize<Dictionary<Currency, Unit>>(json, options);
		Assert.Same(Unit.Weight.Kilogram, copy[Currency.Yuan.CN]);
		Assert.Throws<JsonException>(() => Serializer.Json.Deserialize<Dictionary<Currency, Unit>>("{\"CNY\":{\"Code\":\"kg\"}}", options));

		var plain = new TextSerializationOptions { NamingConvention = SerializationNamingConvention.Camel };
		Assert.Equal("{\"CNY\":1}", Serializer.Json.Serialize(new Hashtable { [Currency.Yuan.CN] = 1 }, plain));
		Assert.Equal("{\"kg\":1}", Serializer.Json.Serialize(new Dictionary<object, int> { [Unit.Weight.Kilogram] = 1 }, plain));
	}

	private static JsonSerializerOptions GetOptions(bool framework) => framework ?
		new TextSerializationOptions { NamingConvention = SerializationNamingConvention.Camel }.JsonOptions :
		new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DictionaryKeyPolicy = JsonNamingPolicy.CamelCase };

	private static void VerifyCode<T>(string code, T expected, string invalid) where T : class, ISpanParsable<T>
	{
		var provider = CultureInfo.GetCultureInfo("tr-TR");
		var slice = $"[{code}]".AsSpan(1, code.Length);
		Assert.Same(expected, T.Parse(code, provider));
		Assert.True(T.TryParse(code, provider, out var value));
		Assert.Same(expected, value);
		Assert.Same(expected, T.Parse(slice, provider));
		Assert.True(T.TryParse(slice, provider, out value));
		Assert.Same(expected, value);

		foreach(var text in new[] { null, string.Empty, invalid, $" {code}", $"{code} " })
		{
			Assert.False(T.TryParse(text, provider, out value));
			Assert.Null(value);
			Assert.False(T.TryParse(text.AsSpan(), provider, out value));
			Assert.Null(value);
			Assert.Throws<FormatException>(() => T.Parse(text, provider));
			Assert.Throws<FormatException>(() => T.Parse(text.AsSpan(), provider));
		}
	}
}
