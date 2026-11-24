# Measurement units and currencies

The `Zongsoft.Common` namespace provides immutable measurement units and currencies. Persist their codes and use their names or symbols for display. Both types implement `ISpanParsable<T>`. Their `Parse` and `TryParse` methods accept a string or a `ReadOnlySpan<char>` and interpret the entire code independently of culture. An invalid code makes `TryParse` return `false` with a null result and `Parse` throw `FormatException`.

## Configuration and JSON

.NET configuration binding and `TypeDescriptor` accept codes such as `CNY` and `KGM`. Typed JSON properties and dictionary keys use the same codes. For example, `{"Currency":"CNY","Unit":"KGM"}` restores `Currency.Yuan.CN` and `MeasurementUnit.Weight.Kilogram`. JSON strings are read case-insensitively and written with the canonical code. JSON `null` maps to a null reference. Invalid JSON values or keys raise `JsonException`.

## Measurement units

`MeasurementUnit.All` lists the built-in units. Each `MeasurementUnitKind` with defined units has a matching group of public fields. Parsing a known unit code returns its field instance, ignoring case. An unknown unit code fails to parse. `Name` follows the current UI culture. `Symbol` uses a single Unicode character where available.

```csharp
using Zongsoft.Common;

var kilogram = MeasurementUnit.Weight.Kilogram;
MeasurementUnit.Weight.Tonne.TryConvert(1, kilogram, out var mass); // 1000
MeasurementUnit.TryGet("KGM", out var fromCode); // Same instance as kilogram
MeasurementUnit.TryConvert(0, "CEL", "KEL", out var temperature); // 273.15
```

Conversions apply scale and offset within a measurement kind. An unknown code, incompatible kinds or a nonfinite value or result returns `false`. Unit codes follow UNECE Recommendation 20. The additional code `CN-JIN` identifies the mainland Chinese jin of 500 grams. [UNECE Recommendation 20](https://unece.org/trade/uncefact/cl-recommendations) · [BIPM SI Brochure](https://www.bipm.org/en/publications/si-brochure)

## Currencies

`Currency.All` lists the 155 currencies in the September 17, 2026 ISO 4217 snapshot, excluding fund codes, precious metals, units of account and placeholders. Use fields such as `Currency.Yuan.CN`, `Currency.Dollar.US` and `Currency.Euro`, or use `Parse` and `FromRegion`. Equality follows the normalized three-letter code. Other well-formed codes can also be parsed and use the code as their name and symbol. [ISO 4217 list](https://www.six-group.com/dam/download/financial-information/data-center/iso-currrency/lists/list-one.xml)

```csharp
using System.Globalization;
using Zongsoft.Common;

var yuan = Currency.FromRegion(new RegionInfo("CN"));
var text = yuan.Format(1234.50m, new CultureInfo("en-US")); // CNY 1,234.50
```

Formatting uses the regional currency format when the currency matches the region. Otherwise it displays the explicit currency code and preserves the amount’s decimal scale. English and Simplified Chinese names and compact symbols use CLDR data. [Unicode license](../Unicode-LICENSE.txt)
