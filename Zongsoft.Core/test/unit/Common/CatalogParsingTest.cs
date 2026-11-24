using System;
using System.Globalization;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text.Json;

using Microsoft.Extensions.Configuration;

using Zongsoft.Serialization;

namespace Zongsoft.Common.Tests;

public class CatalogParsingTest
{
	[Fact]
	public void ParsesStableCodesThroughBothInterfaces()
	{
		VerifyCode("inr", Currency.Rupee.IN, "€");
		VerifyCode("cn-jin", MeasurementUnit.Weight.ChineseJin, "斤");
		VerifyCode("c45", MeasurementUnit.Length.Nanometer, "XYZ");
	}

	[Fact]
	public void ConfigurationAndTypeDescriptorUseCodes()
	{
		var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
		{
			["Currency"] = "cny",
			["Unit"] = "kgm",
		}).Build();
		Assert.Same(Currency.Yuan.CN, config.GetValue<Currency>("Currency"));
		Assert.Same(MeasurementUnit.Weight.Kilogram, config.GetValue<MeasurementUnit>("Unit"));

		var currencies = TypeDescriptor.GetConverter(typeof(Currency));
		var units = TypeDescriptor.GetConverter(typeof(MeasurementUnit));
		Assert.Equal("CNY", currencies.ConvertToInvariantString(Currency.Yuan.CN));
		Assert.Equal("KGM", units.ConvertToInvariantString(MeasurementUnit.Weight.Kilogram));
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
		var unit = MeasurementUnit.Weight.Kilogram;
		Assert.Equal("\"KGM\"", JsonSerializer.Serialize(unit, options));
		Assert.Equal("\"USD\"", JsonSerializer.Serialize(Currency.Dollar.US, options));
		Assert.Same(unit, JsonSerializer.Deserialize<MeasurementUnit>("\"kgm\"", options));
		Assert.Same(Currency.Dollar.US, JsonSerializer.Deserialize<Currency>("\"u\\u0073d\"", options));
		Assert.Equal("XQZ", JsonSerializer.Deserialize<Currency>("\"xqz\"", options).Code);
		Assert.Null(JsonSerializer.Deserialize<Currency>("null", options));
		Assert.Equal("null", JsonSerializer.Serialize<MeasurementUnit>(null, options));

		var byCurrency = JsonSerializer.Deserialize<Dictionary<Currency, MeasurementUnit>>("{\"cny\":\"kgm\",\"xqz\":null}", options);
		Assert.Same(unit, byCurrency[Currency.Yuan.CN]);
		Assert.Null(byCurrency[Currency.Parse("XQZ")]);
		Assert.Equal("{\"CNY\":\"KGM\",\"XQZ\":null}", JsonSerializer.Serialize(byCurrency, options));

		var byUnit = JsonSerializer.Deserialize<Dictionary<MeasurementUnit, Currency>>("{\"kgm\":\"usd\"}", options);
		Assert.Same(Currency.Dollar.US, byUnit[unit]);
		Assert.Equal("{\"KGM\":\"USD\"}", JsonSerializer.Serialize(byUnit, options));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RejectsInvalidCodesAndJsonTokens(bool framework)
	{
		var options = GetOptions(framework);
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Currency>("\"C1Y\"", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MeasurementUnit>("\"XYZ\"", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Currency>("{\"Code\":\"CNY\"}", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MeasurementUnit>("42", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Currency, int>>("{\"$\":1}", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<MeasurementUnit, int>>("{\"XYZ\":1}", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<string, MeasurementUnit>>("{\"unit\":\"XYZ\"}", options));
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<string, Currency>>("{\"currency\":true}", options));
	}

	[Fact]
	public void FrameworkPreservesCodesInTypifiedAndUntypedDictionaries()
	{
		var options = new TextSerializationOptions { NamingConvention = SerializationNamingConvention.Camel, Typified = true };
		var value = new Dictionary<Currency, MeasurementUnit> { [Currency.Yuan.CN] = MeasurementUnit.Weight.Kilogram };
		var json = Serializer.Json.Serialize(value, options);
		using var document = JsonDocument.Parse(json);
		Assert.True(document.RootElement.TryGetProperty("CNY", out _));
		var copy = Serializer.Json.Deserialize<Dictionary<Currency, MeasurementUnit>>(json, options);
		Assert.Same(MeasurementUnit.Weight.Kilogram, copy[Currency.Yuan.CN]);
		Assert.Throws<JsonException>(() => Serializer.Json.Deserialize<Dictionary<Currency, MeasurementUnit>>("{\"CNY\":{\"Code\":\"KGM\"}}", options));

		var plain = new TextSerializationOptions { NamingConvention = SerializationNamingConvention.Camel };
		Assert.Equal("{\"CNY\":1}", Serializer.Json.Serialize(new Hashtable { [Currency.Yuan.CN] = 1 }, plain));
		Assert.Equal("{\"KGM\":1}", Serializer.Json.Serialize(new Dictionary<object, int> { [MeasurementUnit.Weight.Kilogram] = 1 }, plain));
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
