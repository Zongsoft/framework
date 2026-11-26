using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Zongsoft.Quantities.Tests;

[Collection("UnitCatalog")]
public class QuantityTest
{
	[Theory]
	[InlineData("1.00000000000000000000000000001(kg)", false)]
	[InlineData("1000e-31(kg)", true)]
	[InlineData("1001e-31(kg)", false)]
	[InlineData("0.00000000000000000000000000001e1(kg)", true)]
	public void DecimalSourcePreservesSignificantDigits(string text, bool expected)
	{
		Assert.Equal(expected, Quantity.TryParse(text, null, null, out var quantity, preferDecimal: true));
		if(expected)
			Assert.Equal(0.0000000000000000000000000001m, quantity.Value);
	}

	[Fact]
	public void EqualityUsesTheValueAndStableCode()
	{
		var first = new Quantity(1m, new Definition("KG"));
		var second = new Quantity(1.00m, new Definition("kg"));
		Assert.True(first == second);
		Assert.True(first.Equals((object)second));
		Assert.Contains(second, new HashSet<Quantity> { first });
		Assert.True(first != new Quantity(1, Unit.Weight.Kilogram));
		Assert.True(first != new Quantity(1000, Unit.Weight.Gram));
		Assert.True(default(Quantity) != new Quantity(0, Unit.Weight.Kilogram));
		Assert.Equal(default, default(Quantity));
	}

	[Fact]
	public void PreservesNumericTypesAndFloatingPointRange()
	{
		var unit = Unit.Weight.Gram;
		Assert.Equal(sbyte.MinValue, Assert.IsType<sbyte>(Quantity.Create(sbyte.MinValue, unit).Value));
		Assert.Equal(byte.MaxValue, Assert.IsType<byte>(Quantity.Create(byte.MaxValue, unit).Value));
		Assert.Equal(short.MinValue, Assert.IsType<short>(Quantity.Create(short.MinValue, unit).Value));
		Assert.Equal(ushort.MaxValue, Assert.IsType<ushort>(Quantity.Create(ushort.MaxValue, unit).Value));
		Assert.Equal(int.MinValue, Assert.IsType<int>(Quantity.Create(int.MinValue, unit).Value));
		Assert.Equal(uint.MaxValue, Assert.IsType<uint>(Quantity.Create(uint.MaxValue, unit).Value));
		Assert.Equal(long.MinValue, Assert.IsType<long>(Quantity.Create(long.MinValue, unit).Value));
		Assert.Equal(ulong.MaxValue, Assert.IsType<ulong>(Quantity.Create(ulong.MaxValue, unit).Value));
		Assert.Equal(decimal.MaxValue, Assert.IsType<decimal>(Quantity.Create(decimal.MaxValue, unit).Value));
		Assert.Equal(0.125f, Assert.IsType<float>(Quantity.Create(0.125f, unit).Value));
		Assert.Equal(1e-100, Assert.IsType<double>(Quantity.Create(1e-100, unit).Value));
		Assert.Equal(double.MaxValue, Assert.IsType<double>(Quantity.Create(double.MaxValue, unit).Value));
		Assert.Throws<OverflowException>(() => Quantity.Create(double.NaN, unit));
		Assert.Throws<OverflowException>(() => Quantity.Create(float.PositiveInfinity, unit));
		Assert.Throws<ArgumentException>(() => new Quantity("1", unit));
	}

	[Theory]
	[InlineData("1", 1)]
	[InlineData("-128SB", sbyte.MinValue)]
	[InlineData("255b", byte.MaxValue)]
	[InlineData("1s", (short)1)]
	[InlineData("1US", (ushort)1)]
	[InlineData("1u", 1u)]
	[InlineData("1L", 1L)]
	[InlineData("1UL", 1UL)]
	[InlineData("18446744073709551615UL", ulong.MaxValue)]
	[InlineData("1.0", 1d)]
	[InlineData("1.0d", 1d)]
	[InlineData("1.0f", 1f)]
	[InlineData("1e-100", 1e-100)]
	public void ReadsBothTextFormsAndPreservesType(string number, object value)
	{
		var converter = TypeDescriptor.GetConverter(typeof(Quantity));
		var fromText = Assert.IsType<Quantity>(converter.ConvertFromInvariantString(number + "(kg)"));
		Assert.Equal(fromText, Quantity.Parse(number + "(kg)"));
		Assert.Equal(value, fromText.Value);
		Assert.Same(Unit.Weight.Kilogram, fromText.Unit);
		Assert.Equal(fromText, JsonSerializer.Deserialize<Quantity>(JsonSerializer.Serialize(number + " kg")));
		Assert.Equal(fromText, JsonSerializer.Deserialize<Quantity>(JsonSerializer.Serialize(fromText)));
	}

	[Fact]
	public void ParsesThroughTheSpanParsableContract()
	{
		const string SOURCE = "Before 1.25m(kg) after";
		var slice = SOURCE.AsSpan(7, 9);
		var expected = Quantity.Create(1.25m, Unit.Weight.Kilogram);
		Assert.Equal(expected, Parse<Quantity>(slice));
		Assert.Equal(expected, ParseString<Quantity>("1.25m kg"));
		Assert.True(Quantity.TryParse("1.25m(kg)", out var fromString));
		Assert.Equal(expected, fromString);
		Assert.False(Quantity.TryParse((string)null, out var missing));
		Assert.Equal(default, missing);

		static T ParseString<T>(string value) where T : IParsable<T> => T.Parse(value, null);
		static T Parse<T>(ReadOnlySpan<char> value) where T : ISpanParsable<T>
		{
			var provider = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
			Assert.True(T.TryParse(value, provider, out var result));
			Assert.Equal(T.Parse(value, provider), result);
			return result;
		}
	}

	[Theory]
	[InlineData("500公斤", 500, "kg")]
	[InlineData("1ulkg", 1UL, "kg")]
	[InlineData("1U公斤", 1U, "kg")]
	[InlineData("1.5fkg", 1.5f, "kg")]
	[InlineData("-1.25e-2kg", -0.0125d, "kg")]
	[InlineData("10m/s", 10, "mps")]
	[InlineData("1(ms)", 1, "ms")]
	public void ParsesCompactQuantities(string text, object value, string unit)
	{
		var quantity = Quantity.Parse(text);
		Assert.Equal(value, quantity.Value);
		Assert.Same(Unit.Parse(unit), quantity.Unit);
		Assert.Equal(quantity, JsonSerializer.Deserialize<Quantity>(JsonSerializer.Serialize(text)));
	}

	[Fact]
	public void AmbiguousSuffixRequiresAnExplicitUnitBoundary()
	{
		Assert.False(Quantity.TryParse("1ms", out _));
		Assert.Equal(new Quantity(1m, Unit.Time.Second), Quantity.Parse("1m(s)"));
		Assert.Equal(new Quantity(1, Unit.Time.Millisecond), Quantity.Parse("1 ms"));
	}

	[Fact]
	public void RoundsUsingTheOriginalNumericType()
	{
		var unit = Unit.Weight.Kilogram;
		Assert.Equal(-1.24m, Assert.IsType<decimal>(new Quantity(-1.235m, unit).Round(2).Value));
		Assert.Equal(1.2, Assert.IsType<double>(new Quantity(1.29, unit).Round(1, MidpointRounding.ToNegativeInfinity).Value));
		Assert.Equal(-1.3f, Assert.IsType<float>(new Quantity(-1.25f, unit).Round(1).Value));
		Assert.Equal(ulong.MaxValue, Assert.IsType<ulong>(new Quantity(ulong.MaxValue, unit).Round(0).Value));
	}

	[Theory]
	[InlineData("256b(kg)")]
	[InlineData("-1b(kg)")]
	[InlineData("-129sb(kg)")]
	[InlineData("65536us(kg)")]
	[InlineData("1.0L(kg)")]
	[InlineData("1e400d(kg)")]
	[InlineData("1e-100f(kg)")]
	[InlineData("1e-1000d(kg)")]
	[InlineData("1e-1000(kg)")]
	[InlineData("1e-29m(kg)")]
	[InlineData("1(kg")]
	[InlineData("1()")]
	[InlineData("1(kg) more")]
	[InlineData("1(MISSING)")]
	public void RejectsInvalidText(string text)
	{
		var converter = TypeDescriptor.GetConverter(typeof(Quantity));
		Assert.False(Quantity.TryParse(text.AsSpan(), out var result));
		Assert.Equal(default, result);
		Assert.Throws<FormatException>(() => Quantity.Parse(text));
		Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString(text));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Quantity>(JsonSerializer.Serialize(text)));
	}

	[Fact]
	public void AcceptsZeroAndRepresentableSmallValues()
	{
		Assert.Equal(0f, Assert.IsType<float>(Quantity.Parse("-0.00e-100f(kg)").Value));
		Assert.Equal(0d, Assert.IsType<double>(Quantity.Parse("0e-1000d(kg)").Value));
		Assert.Equal(0m, Assert.IsType<decimal>(JsonSerializer.Deserialize<Quantity>("""{"value":0e-29,"unit":"kg"}""").Value));
		Assert.Equal(float.Epsilon, Assert.IsType<float>(Quantity.Parse("1e-45f(kg)").Value));
	}

	[Fact]
	public void RoundTripsBuiltInsThroughTextAndJson()
	{
		var converter = TypeDescriptor.GetConverter(typeof(Quantity));
		var quantity = new Quantity(12.5m, Unit.Weight.Kilogram);
		Assert.Equal("12.5m(kg)", converter.ConvertToInvariantString(quantity));
		Assert.Equal(quantity, converter.ConvertFromInvariantString("12.5m kg"));
		var json = JsonSerializer.Serialize(quantity);
		Assert.Equal("\"12.5m(kg)\"", json);
		Assert.Equal(quantity, JsonSerializer.Deserialize<Quantity>(json));
		Assert.Equal(quantity, JsonSerializer.Deserialize<Quantity>("""{"Unit":{"Code":"kg","Symbol":"kg"},"Value":12.5}"""));
		Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("12.5 UNKNOWN"));
		Assert.Throws<JsonException>(() => JsonSerializer.Serialize(default(Quantity)));
	}

	[Theory]
	[InlineData("""{"value":0}""")]
	[InlineData("""{"value":0,"unit":"UNKNOWN"}""")]
	[InlineData("""{"value":1e-29,"unit":"kg"}""")]
	[InlineData("""{"value":"1","unit":"g"}""")]
	[InlineData("""{"unit":"g"}""")]
	[InlineData("""{"value":1,"value":2,"unit":"g"}""")]
	public void RejectsInvalidJson(string json) => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Quantity>(json));

	[Fact]
	public void ParsesCodesFromTheSuppliedDictionary()
	{
		var point = new Definition("POINT");
		var units = new Dictionary<string, IUnit> { [point.Code] = point };
		var quantity = Quantity.Parse("1u(point)", units);
		Assert.Same(point, quantity.Unit);
		Assert.Equal(1u, Assert.IsType<uint>(quantity.Value));
		Assert.True(Quantity.TryParse("1u POINT".AsSpan(), units, out var parsed));
		Assert.Equal(quantity, parsed);
		Assert.False(Quantity.TryParse("1(POINT)", out _));
		Assert.False(Quantity.TryParse("1(kg)", units, out var missing));
		Assert.Equal(default, missing);
		Assert.Throws<FormatException>(() => Quantity.Parse("1(kg)", units));
	}

	[Fact]
	public async Task ExtensionUnitsRoundTripThroughAnIsolatedSnapshot()
	{
		var definition = new Definition("PACK-12");
		Unit.Providers.Add(definition);

		try
		{
			var units = await Unit.GetAsync(TestContext.Current.CancellationToken);
			var quantity = new Quantity(0, definition);
			Assert.Same(definition, Quantity.Parse(quantity.ToString(), units).Unit);
			var options = new JsonSerializerOptions();
			options.Converters.Add(Quantity.CreateJsonConverter(units));
			var json = JsonSerializer.Serialize(quantity, options);
			Assert.Same(definition, JsonSerializer.Deserialize<Quantity>(json, options).Unit);
			Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Quantity>(json));

			var converter = TypeDescriptor.GetConverter(typeof(Quantity));
			var context = new Context(units);
			var text = converter.ConvertToInvariantString(context, quantity);
			Assert.Equal("0(PACK-12)", text);
			Assert.Same(definition, Assert.IsType<Quantity>(converter.ConvertFromInvariantString(context, text)).Unit);
			Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString(text));
		}
		finally
		{
			Unit.Providers.Remove(definition);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void FrameworkSerializesTypedQuantitiesInDictionaries(bool typified)
	{
		var options = new Zongsoft.Serialization.TextSerializationOptions { Typified = typified };
		var quantity = new Quantity(1u, Unit.Weight.Kilogram);
		var data = new Dictionary<string, Quantity> { ["mass"] = quantity };
		var json = Zongsoft.Serialization.Serializer.Json.Serialize(data, options);
		var copy = Zongsoft.Serialization.Serializer.Json.Deserialize<Dictionary<string, Quantity>>(json, options);
		Assert.Equal(quantity, copy["mass"]);
		Assert.Throws<JsonException>(() => Zongsoft.Serialization.Serializer.Json.Deserialize<Dictionary<string, Quantity>>("""{"mass":"1u(UNKNOWN)"}""", options));
	}

	private sealed class Definition(string code) : IUnit, IUnitProvider
	{
		public string Code => code;
		public string Name => code;
		public string Symbol => code;
		public IAsyncEnumerable<IUnit> GetAsync(CancellationToken cancellation) =>
			Collections.Enumerable.EnumerateAsync<IUnit>(new[] { this }, cancellation);
	}

	private sealed class Context(IReadOnlyDictionary<string, IUnit> units) : ITypeDescriptorContext
	{
		public IContainer Container => null;
		public object Instance => null;
		public PropertyDescriptor PropertyDescriptor => null;
		public object GetService(Type type) => type == typeof(IReadOnlyDictionary<string, IUnit>) ? units : null;
		public void OnComponentChanged() { }
		public bool OnComponentChanging() => true;
	}
}
