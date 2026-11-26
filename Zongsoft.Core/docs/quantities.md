# Quantities, money and unit prices

| Input | Type | Example |
|---|---|---|
| Unit or currency identity | `Unit` / `Currency` | `kg`, `CNY` |
| Measured value | `Quantity` | `500(kg)` |
| Monetary value | `Amount` | `3200(CNY)` |
| Money for a specified quantity | `UnitPrice` | `3200(CNY)/500(kg)` |

Persist canonical codes. Resolve source labels with a unit snapshot or a source-specific `CurrencyFormat`. A pricing basis such as `CNY/500 kg` supplies no price. Given a price, `GetAmountAsync` converts the measured quantity to the pricing unit and returns money in the original currency. Applications supply exchange rates and market contract sizes.

[简体中文](quantities.zh-Hans.md)

`Zongsoft.Quantities.Unit` defines immutable built-in units. `Zongsoft.Quantities.Currency` identifies currencies. Persist their codes and use their names or symbols for display. Both types implement `ISpanParsable<T>`. Their `Parse` and `TryParse` methods accept a string or a `ReadOnlySpan<char>` and interpret the entire code independently of culture. An invalid code makes `TryParse` return `false` with a null result and `Parse` throw `FormatException`.

## Configuration and JSON

.NET configuration binding and `TypeDescriptor` accept codes such as `CNY` and `kg`. Typed JSON properties and dictionary keys use the same codes. For example, `{"Currency":"CNY","Unit":"kg"}` restores `Currency.Yuan.CN` and `Unit.Weight.Kilogram`. JSON strings are read case-insensitively and written with the canonical code. JSON `null` maps to a null reference. Invalid JSON values or keys raise `JsonException`.

## Measurement units

`Unit.All` lists the built-in units. Each `UnitKind` with defined units has a matching group of public fields. Parsing a known unit code returns its field instance, ignoring case. An unknown unit code fails to parse. `Name` follows the current UI culture. `Symbol` uses a single Unicode character where available.

```csharp
using Zongsoft.Quantities;

var kilogram = Unit.Weight.Kilogram;
Unit.Weight.Tonne.TryConvert(1, kilogram, out var mass); // 1000
Unit.TryGet("kg", out var fromCode); // Same instance as kilogram
Unit.TryConvert(0, "degC", "K", out var temperature); // 273.15
```

Conversions apply scale and offset within a measurement kind. An unknown code, incompatible kinds or a nonfinite value or result returns `false`. Codes use familiar ASCII abbreviations. One mainland Chinese jin (jin) equals 500 grams. [BIPM SI Brochure](https://www.bipm.org/en/publications/si-brochure)

Every `IUnit` provides a nonempty code and name. The code stays fixed after the unit is exposed to consumers. Built-in `Unit` instances compare by code using `StringComparer.OrdinalIgnoreCase`. `IUnit` supports `IEquatable<IUnit>` and generic equality operators. Its default equality follows the concrete unit’s object equality. Use `is null` for an `IUnit` null check and `Equals` for an instance comparison. The inherited `==` and `!=` operators can be used through a constrained type parameter.

`Unit.Convert` returns a nullable result in the target unit. Decimal and integer inputs use decimal arithmetic, which preserves fractional results for integer inputs. The `double` and `float` overloads return `double?` and `float?` respectively. Floating-point conversions return null for nonfinite input or overflow. The `float` overload also returns null when narrowing a nonzero result would make it zero.

| Kind | Units and codes |
| --- | --- |
| Area | square metre (`m2`), square decimetre (`dm2`), square centimetre (`cm2`), square millimetre (`mm2`), square kilometre (`km2`), hectare (`ha`) |
| Length | metre (`m`), decimetre (`dm`), centimetre (`cm`), millimetre (`mm`), kilometre (`km`), micrometre (`um`), nanometre (`nm`), inch (`in`), foot (`ft`), yard (`yd`), mile (`mi`) |
| Weight | gram (`g`), kilogram (`kg`), centigram (`cg`), milligram (`mg`), tonne (`t`), Chinese jin (`jin`), pound (`lb`), avoirdupois ounce (`oz`), microgram (`ug`) |
| Volume | cubic metre (`m3`), cubic decimetre (`dm3`), cubic centimetre (`cm3`), cubic millimetre (`mm3`), litre (`L`), millilitre (`mL`), centilitre (`cL`), decilitre (`dL`) |
| Time | second (`s`), minute (`min`), hour (`h`), day (`d`), week (`wk`), millisecond (`ms`), microsecond (`us`), nanosecond (`ns`) |
| Temperature | kelvin (`K`), degree Celsius (`degC`), degree Fahrenheit (`degF`) |
| ElectricCurrent | ampere (`A`), milliampere (`mA`) |
| AmountOfSubstance | mole (`mol`) |
| LuminousIntensity | candela (`cd`) |
| Speed | metre per second (`mps`), kilometre per hour (`kmh`) |
| Acceleration | metre per second squared (`mps2`) |
| Frequency | hertz (`Hz`), kilohertz (`kHz`), megahertz (`MHz`), gigahertz (`GHz`) |
| Force | newton (`N`), kilonewton (`kN`) |
| Pressure | pascal (`Pa`), hectopascal (`hPa`), kilopascal (`kPa`), megapascal (`MPa`), bar (`bar`) |
| Energy | joule (`J`), kilojoule (`kJ`), megajoule (`MJ`), kilowatt hour (`kWh`) |
| Power | watt (`W`), kilowatt (`kW`), megawatt (`MW`) |
| Angle | radian (`rad`), degree (`deg`), arcminute (`arcmin`), arcsecond (`arcsec`) |
| SolidAngle | steradian (`sr`) |
| Voltage | volt (`V`), millivolt (`mV`), kilovolt (`kV`) |
| Resistance | ohm (`ohm`) |
| Charge | coulomb (`C`) |
| Capacitance | farad (`F`) |
| Conductance | siemens (`siemens`) |
| Inductance | henry (`henry`) |
| MagneticFlux | weber (`Wb`) |
| MagneticFluxDensity | tesla (`tesla`) |
| LuminousFlux | lumen (`lm`) |
| Illuminance | lux (`lx`) |
| Radioactivity | becquerel (`Bq`) |
| AbsorbedDose | gray (`Gy`) |
| EquivalentDose | sievert (`Sv`) |
| CatalyticActivity | katal (`kat`) |
| Density | kilogram per cubic metre (`kg-per-m3`), gram per cubic centimetre (`g-per-cm3`) |

## Currencies

`Currency.All` lists the 155 currencies in the September 17, 2026 ISO 4217 snapshot, excluding fund codes, precious metals, units of account and placeholders. Use fields such as `Currency.Yuan.CN`, `Currency.Dollar.US` and `Currency.Euro`, or use `Parse` and `FromRegion`. Equality follows the normalized three-letter code. Other well-formed codes can also be parsed and use the code as their name and symbol. [ISO 4217 list](https://www.six-group.com/dam/download/financial-information/data-center/iso-currrency/lists/list-one.xml)

```csharp
using System.Globalization;
using Zongsoft.Quantities;

var yuan = Currency.FromRegion(new RegionInfo("CN"));
var text = yuan.Format(1234.50m, new CultureInfo("en-US")); // CNY 1,234.50
```

Formatting uses the regional currency format when the currency matches the region. Otherwise it displays the explicit currency code and preserves the amount’s decimal scale. English and Simplified Chinese names and compact symbols use CLDR data. [Unicode license](../Unicode-LICENSE.txt)

## Application unit catalogue

The framework’s `Main.plugin` exposes the unit provider and converter collections as plugin extension points.

`Unit.GetAsync` returns a case-insensitive snapshot combining built-in units, host services and explicit registrations. Use `Unit.FindAsync` to look up a single code. A conflicting code identifies both providers. `Unit.Parse` continues to resolve built-in units.

`Unit.TryResolve` recognizes codes, case-sensitive symbols and aliases such as 公斤. Supply a culture to match localized names. Symbols accept Unicode compatibility forms such as ㎏. When a code is also a symbol, exact symbol case distinguishes s/S, h/H and t/T. Ambiguous names or symbols fail. A supplied catalogue limits lookup to its units.

A `Quantity` pairs a numeric value with an `IUnit`. With a target code, `Unit.ConvertAsync` looks up both unit codes in the catalogue and throws `KeyNotFoundException` for an unknown code. With a target `IUnit`, it uses the source and target instances directly. Both can be unregistered. Matching codes preserve the value and its type, and the result carries the supplied target instance.

Both overloads return null when no conversion applies. Extensions can register an `IUnitConverter` for context-independent conversions. A converter that returns a unit with a different code from the target raises `InvalidOperationException`. Use `Currency` for currency codes.

Each provider streams its definitions through `GetAsync`, which returns `IAsyncEnumerable<IUnit>` and honours cancellation. Register `IUnitProvider` and `IUnitConverter` in the host service container or mount them under `/Workbench/Unit/Providers` and `/Workbench/Unit/Converters`. An offline program can register extensions directly with `Unit.Providers.Add(...)` and `Unit.Converters.Add(...)`. Each operation takes a snapshot of the registered extensions. Repeated registration of the same instance is idempotent.

`Unit.Converters` enumerates built-in converters and extensions registered with the current host. Readonly fields such as `Area`, `Length` and `Weight` expose the shared instance for each kind. For example, `Unit.Converters.Length.Convert(1m, Unit.Length.Meter, Unit.Length.Centimeter)` returns `100m`. Built-in converters are always available. `Remove` removes explicitly registered extensions.

A unit can specify its preferred converter through `IUnit.Converter` or declare one on its implementation type with `[UnitConverter<PackConverter>]` or `[UnitConverter(typeof(PackConverter))]`. Each end uses its instance declaration first, then the nearest declaration in its type hierarchy. The catalogue tries converters declared by the source and target first. If neither gives a result, it tries the remaining registered converters. Each instance runs at most once per conversion. Multiple results in the same stage raise `InvalidOperationException`.

An attribute reuses matching registered converters or resolves the concrete type from the host. Offline callers can pass a converter instance or provide a public parameterless constructor on the declared converter. Derived converters can pass unit codes and their scale and offset parameters to the `UnitConverterBase` constructor. Rule lookup is case-insensitive. Built-in units of the same kind use their own converter’s parameters. Override `TryGetParameters` to supply parameters dynamically.

## Quantities

`Quantity.Value` retains the original numeric type. Equality compares the type, the numeric value, and the unit code. Unit codes are compared without regard to case. To compare amounts expressed in different units, convert them to a common unit first.

`Quantity.Parse`, its type converter and its JSON reader accept `value(unit)`, `value unit` and compact forms such as `500公斤` and `1ULkg`. If two complete interpretations exist, use an explicit boundary. `1(ms)` is one millisecond and `1m(s)` is one decimal second. Writing uses the canonical `value(unit)` form. Object-form JSON still accepts a decimal value and the unit code.

| Numeric form | CLR type |
|---|---|
| `1sb`, `1b` | `sbyte`, `byte` |
| `1s`, `1us` | `short`, `ushort` |
| `1`, `1u` | `int`, `uint` |
| `1L`, `1UL` | `long`, `ulong` |
| `1.0f` | `float` |
| `1.0`, `1e0`, `1.0d` | `double` |
| `1.0m` | `decimal` |

Suffixes are case-insensitive. Nonfinite values and numbers outside the declared type's range are rejected, including nonzero values that underflow to zero. To parse extension units, pass the same snapshot to `Quantity.Parse(text, units)`, `Quantity.TryParse(text, units, out var quantity)` or `Quantity.CreateJsonConverter(units)`. With a snapshot, unit lookup is limited to its contents. For type conversion, supply it through `ITypeDescriptorContext.GetService` as an `IReadOnlyDictionary<string, IUnit>`. An unknown unit makes `TryParse` return `false`, `Parse` throw `FormatException` and JSON deserialization throw `JsonException`.

```csharp
var units = await Unit.GetAsync(cancellation);
var options = new JsonSerializerOptions();
options.Converters.Add(Quantity.CreateJsonConverter(units));
var kilograms = JsonSerializer.Deserialize<Quantity>("\"1u(kg)\"", options);
var grams = await Unit.ConvertAsync(kilograms, Unit.Weight.Gram, cancellation);
```

Built-in converters use decimal arithmetic for integral and decimal inputs and double arithmetic for binary floating-point inputs. An integral result keeps its original integer type when it fits. Fractional results and out-of-range integer results remain decimal. A float result remains double when it exceeds the finite float range or would round a nonzero result to zero. Round the final quantity explicitly with `Round(digits, mode)`. The default midpoint rule is away from zero, and directional rounding is available through `MidpointRounding`.

For decimal source data, `Quantity.TryParse(..., preferDecimal: true)` rejects decimal text that would lose significant digits, including scaled values written with an exponent.

## Amounts and source currency labels

`Zongsoft.Quantities.Amount` holds a `decimal` and a `Currency`. Addition and subtraction require matching currencies. Equality checks both the value and the currency. Zero requires a currency. Arithmetic and serialization reject `default(Amount)`.

~~~csharp
var market = new CurrencyFormat((Currency.Yuan.CN, "元"));
var amount = Amount.Parse("1.00元", market);
amount.ToString();       // 1.00(CNY)
amount.ToString(market); // 1.00元
~~~

The canonical representation uses an invariant decimal point. Type conversion, JSON values and dictionary keys use `1.00(CNY)` and also accept `1.00 CNY`. Parsing rejects amounts that require discarding significant decimal places. Supply a format explicitly for source labels. The first label for each currency is used for display. A label can identify only one currency in the same format. Three-letter codes always retain their code meaning.

## Unit prices

`UnitPrice.Parse("1 USD/500 kg")` reads a complete price through `ISpanParsable<UnitPrice>`. Use `TryParse(text, out currency, out basis)` for a pricing basis without an amount. Generic parsing uses built-in units. Pass an explicit unit snapshot to parse application units.

`Zongsoft.Quantities.UnitPrice` pairs an `Amount` with a positive pricing quantity (`Basis`). For example, `CNY/500 kg` specifies the currency and quantity for a quote. A quoted price of `3200 CNY/500 kg` also supplies the amount. Both parsers try the complete denominator as a unit first, then as a quantity. An explicit unit catalog can include application units.

~~~csharp
using Zongsoft.Quantities;

var units = await Unit.GetAsync();
if(UnitPrice.TryParse("3200 CNY/500 kg", units, null, null, out var price))
{
	var total = await price.GetAmountAsync(Quantity.Create(5, Unit.Weight.Tonne));
	// Five tonnes contain ten pricing quantities. The total is CNY 32000.
}
~~~

`TryParse` returns the currency and pricing quantity. `GetAmountAsync` converts the requested quantity and returns the total in the original currency, or null when the units cannot be converted. The final amount uses decimal precision and rounds ties to even when necessary.
