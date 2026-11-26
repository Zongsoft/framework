# 数量、金额与单价

| 已知信息 | 类型 | 示例 |
|---|---|---|
| 单位或币种标识 | `Unit` / `Currency` | `kg`、`CNY` |
| 带单位的数值 | `Quantity` | `500(kg)` |
| 带币种的金额 | `Amount` | `3200(CNY)` |
| 给定数量对应的金额 | `UnitPrice` | `3200(CNY)/500(kg)` |

持久化使用规范代号。识别来源中的名称时，向解析方法提供单位目录或来源约定的 `CurrencyFormat`。单独的“元/500 公斤”只能确定报价基准。有了具体价格，`GetAmountAsync` 会把实际数量换算到计价单位，并返回原币种金额。汇率及每手合约规格由应用提供。

[English](quantities.md)

`Zongsoft.Quantities.Unit` 提供只读的内置计量单位，`Zongsoft.Quantities.Currency` 表示货币。读取目录或换算标准单位均可脱离数据库使用。两个类型均实现 `ISpanParsable<T>`。`Parse` 和 `TryParse` 都接受字符串或 `ReadOnlySpan<char>`，按完整代号解析，与区域设置无关。解析失败时，`TryParse` 返回 `false` 并输出 `null`，`Parse` 抛出 `FormatException`。

## 配置与 JSON

.NET 配置绑定和 `TypeDescriptor` 可以直接读取 `CNY`、`kg` 等代号。JSON 中声明为币种或计量单位的属性和字典键也使用代号。例如，`{"Currency":"CNY","Unit":"kg"}` 可以还原为 `Currency.Yuan.CN` 和 `Unit.Weight.Kilogram`。读入时忽略代号大小写，写出时使用规范代号。JSON 的 `null` 对应空引用。无效的值或键会引发 `JsonException`。

## 计量单位

代码中可通过类别和字段名直接取得内置单位，例如 `Unit.Weight.Gram`。每个有单位的 `UnitKind` 枚举项对应一个同名公共静态类。解析已收录的单位代号时返回对应字段的同一实例，未知代号解析失败。

`Unit.All` 枚举内置定义，`Get(UnitKind)` 按物理量筛选，`TryGet(code, out unit)` 按大小写无关的代号查询。每项定义有 `Code`、`Kind`、`Name` 和 `Symbol`。Name 按当前界面语言读取。Symbol 优先采用单个 Unicode 字符，例如千克用 ㎏、毫米用 ㎜、摄氏度用 ℃。符号用于展示，持久化和查找使用稳定代号。

```csharp
using Zongsoft.Quantities;

var kilogram = Unit.Weight.Kilogram;
Unit.Weight.Tonne.TryConvert(1, kilogram, out var mass); // 1000
Unit.TryGet("kg", out var fromCode); // 与 kilogram 是同一个实例
Unit.TryConvert(0, "degC", "K", out var temperature); // 273.15
```

同类标准单位按基准单位的比例及偏移换算。未知代号、跨类别换算及非有限数值返回 false。质量类别保留已有的 Weight 名称和数值。代号采用常用的 ASCII 简写。大陆市斤（jin）等于 500 克。物理量和符号参考[国际计量局 SI 手册](https://www.bipm.org/en/publications/si-brochure)。

所有 `IUnit` 都必须提供非空的代号和名称。单位对象一经提供给调用方，其代号必须保持稳定。内置 `Unit` 按忽略大小写的序号规则比较代号。`IUnit` 支持 `IEquatable<IUnit>` 和泛型相等运算符，默认沿用具体单位对象的相等性规则。直接使用 `IUnit` 时，可用 `is null` 判断空引用，用 `Equals` 比较实例。继承的 `==` 和 `!=` 通过带约束的类型参数调用。

`Unit.Convert` 返回以目标单位表示的可空结果。整数和 `decimal` 输入使用十进制运算，因此整数输入也可以得到带小数的结果。`double` 和 `float` 重载分别返回 `double?` 和 `float?`。浮点输入为非有限数或换算溢出时返回空值。单精度重载在非零结果缩窄为零时也返回空值。

| 类别 | 单位及代号 |
| --- | --- |
| Area | 平方米 (`m2`)、平方分米 (`dm2`)、平方厘米 (`cm2`)、平方毫米 (`mm2`)、平方千米 (`km2`)、公顷 (`ha`) |
| Length | 米 (`m`)、分米 (`dm`)、厘米 (`cm`)、毫米 (`mm`)、千米 (`km`)、微米 (`um`)、纳米 (`nm`)、英寸 (`in`)、英尺 (`ft`)、码 (`yd`)、英里 (`mi`) |
| Weight | 克 (`g`)、千克 (`kg`)、厘克 (`cg`)、毫克 (`mg`)、吨 (`t`)、市斤 (`jin`)、磅 (`lb`)、常衡盎司 (`oz`)、微克 (`ug`) |
| Volume | 立方米 (`m3`)、立方分米 (`dm3`)、立方厘米 (`cm3`)、立方毫米 (`mm3`)、升 (`L`)、毫升 (`mL`)、厘升 (`cL`)、分升 (`dL`) |
| Time | 秒 (`s`)、分钟 (`min`)、小时 (`h`)、天 (`d`)、周 (`wk`)、毫秒 (`ms`)、微秒 (`us`)、纳秒 (`ns`) |
| Temperature | 开尔文 (`K`)、摄氏度 (`degC`)、华氏度 (`degF`) |
| ElectricCurrent | 安培 (`A`)、毫安 (`mA`) |
| AmountOfSubstance | 摩尔 (`mol`) |
| LuminousIntensity | 坎德拉 (`cd`) |
| Speed | 米每秒 (`mps`)、千米每小时 (`kmh`) |
| Acceleration | 米每二次方秒 (`mps2`) |
| Frequency | 赫兹 (`Hz`)、千赫兹 (`kHz`)、兆赫兹 (`MHz`)、吉赫兹 (`GHz`) |
| Force | 牛顿 (`N`)、千牛 (`kN`) |
| Pressure | 帕斯卡 (`Pa`)、百帕 (`hPa`)、千帕 (`kPa`)、兆帕 (`MPa`)、巴 (`bar`) |
| Energy | 焦耳 (`J`)、千焦 (`kJ`)、兆焦 (`MJ`)、千瓦时 (`kWh`) |
| Power | 瓦特 (`W`)、千瓦 (`kW`)、兆瓦 (`MW`) |
| Angle | 弧度 (`rad`)、度 (`deg`)、角分 (`arcmin`)、角秒 (`arcsec`) |
| SolidAngle | 球面度 (`sr`) |
| Voltage | 伏特 (`V`)、毫伏 (`mV`)、千伏 (`kV`) |
| Resistance | 欧姆 (`ohm`) |
| Charge | 库仑 (`C`) |
| Capacitance | 法拉 (`F`) |
| Conductance | 西门子 (`siemens`) |
| Inductance | 亨利 (`henry`) |
| MagneticFlux | 韦伯 (`Wb`) |
| MagneticFluxDensity | 特斯拉 (`tesla`) |
| LuminousFlux | 流明 (`lm`) |
| Illuminance | 勒克斯 (`lx`) |
| Radioactivity | 贝可勒尔 (`Bq`) |
| AbsorbedDose | 戈瑞 (`Gy`) |
| EquivalentDose | 希沃特 (`Sv`) |
| CatalyticActivity | 卡塔尔 (`kat`) |
| Density | 千克每立方米 (`kg-basis-m3`)、克每立方厘米 (`g-basis-cm3`) |

## 货币

`Currency` 是按三字母 `Code` 比较的只读引用类型。`Currency.All` 按代码列出内置币种。通过静态字段、`Parse` 或地区默认代码取得同一内置币种时，返回同一实例。集合键、`Equals`、`==` 和 `!=` 也都按代码比较。

内置范围以 ISO 4217 维护机构 SIX 发布于 **2026-09-17** 的 List One 为准。178 个不同代码中，内置 155 个货币代码。其余 23 个是带基金标记的代码（含阿拉伯记账第纳尔 XAD）、贵金属代码、其他专用记账单位及测试或无币种占位码。历史代码和这些特殊代码仍可作为三字母值解析，名称与符号回退到代码本身。[SIX 现行清单（XML）](https://www.six-group.com/dam/download/financial-information/data-center/iso-currrency/lists/list-one.xml) · [ISO 4217](https://www.iso.org/iso-4217-currency-codes.html)

公共字段沿用“币名.地区”结构。俄罗斯卢布和白俄罗斯卢布分别为 `Currency.Ruble.RU` 和 `Currency.Ruble.BY`，土耳其里拉为 `Currency.Lira.TR`。跨地区共用的西非法郎和东加勒比元分别为 `Currency.Franc.WestAfrica` 和 `Currency.Dollar.EastCaribbean`。欧元直接使用 `Currency.Euro`。

| 币种示例 | 代码 | 公共字段 |
|---|---|---|
| 阿联酋迪拉姆、摩洛哥迪拉姆 | AED、MAD | `Currency.Dirham.AE`、`Currency.Dirham.MA` |
| 科威特第纳尔、伊拉克第纳尔 | KWD、IQD | `Currency.Dinar.KW`、`Currency.Dinar.IQ` |
| 沙特里亚尔、卡塔尔里亚尔、阿曼里亚尔 | SAR、QAR、OMR | `Currency.Rial.SA`、`Currency.Rial.QA`、`Currency.Rial.OM` |
| 埃及镑、黎巴嫩镑、叙利亚镑 | EGP、LBP、SYP | `Currency.Pound.EG`、`Currency.Pound.LB`、`Currency.Pound.SY` |

SIX 同时列出委内瑞拉的 VES 和 VED。`Currency.Bolivar.VE` 是官方继续使用的 VES。`Currency.Bolivar.VE2021` 是为 2021 年重定值设立的 VED。比较和存储时保留各自代码。[SIX 修订 170](https://www.six-group.com/dam/download/financial-information/data-center/iso-currrency/amendments/dl_currency_iso_amendment_170.pdf)

`Name` 按当前界面语言显示英文或简体中文名称。名称和紧凑显示符号参考 Unicode CLDR 49.0.0。沙特里亚尔和阿联酋迪拉姆分别使用 Unicode 字符 U+20C1 和 U+20C3。多个币种可共用一个符号。缺少合适符号时显示代码。[CLDR 49 数据](https://github.com/unicode-org/cldr-json/tree/49.0.0/cldr-json/cldr-numbers-full) · [Unicode 货币符号表](https://www.unicode.org/charts/PDF/U20A0.pdf) · [数据许可](../Unicode-LICENSE.txt)

```csharp
using System.Globalization;
using Zongsoft.Quantities;

var yuan = Currency.Yuan.CN;
var fromCode = Currency.Parse("cny"); // 与 yuan 是同一个实例
var fromRegion = Currency.FromRegion(new RegionInfo("CN")); // 同样取得人民币
var text = yuan.Format(1234.50m, new CultureInfo("en-US")); // CNY 1,234.50
```

本地默认货币采用 .NET 的区域货币格式。跨地区、无地区和固定文化的显示保留币种代码，以指定文化的数字格式和金额自身的小数位数展示。

## 应用单位目录

框架的 `Main.plugin` 将单位提供程序和换算器集合公开为插件扩展点。

`Unit.GetAsync` 返回合并内置单位、宿主服务和显式注册扩展后的目录快照。`Unit.FindAsync` 按代号忽略大小写查找单个单位。不同来源的代号相同会报告冲突。`Unit.Parse` 仍只解析内置单位。

`Unit.TryResolve` 识别代号、区分大小写的符号及别称（例如“公斤”），指定语言时还能匹配本地化名称。`㎏` 与 `kg` 均可识别。代号本身也是符号时，符号的确切大小写区分 `s/S`、`h/H` 和 `t/T`。符号或名称有歧义时返回 `false`。传入目录时仅在该目录内查找。

`Quantity` 由保留类型的数值和 `IUnit` 组成。向 `Unit.ConvertAsync` 传入目标代号时，会在目录中查找来源和目标单位，未知代号引发 `KeyNotFoundException`。传入目标 `IUnit` 时，直接用来源和目标实例换算，两端都可以是未注册的单位。两个代号相同时保留原数值及其类型，结果携带传入的目标实例。

两种调用在缺少适用换算规则时均返回空值。插件可通过 `IUnitConverter` 提供与商品和日期无关的换算规则。换算器返回的单位代号与目标不一致时，引发 `InvalidOperationException`。币种使用 `Currency`。

每个提供方通过 `GetAsync` 返回 `IAsyncEnumerable<IUnit>`，逐项提供定义并支持取消。宿主可在服务容器注册 `IUnitProvider` 和 `IUnitConverter`，也可分别挂载到 `/Workbench/Unit/Providers` 和 `/Workbench/Unit/Converters`。离线工具可以通过 `Unit.Providers.Add(...)` 和 `Unit.Converters.Add(...)` 直接注册。每次操作先获取扩展快照，同一实例重复注册只参与一次。

`Unit.Converters` 枚举内置和当前宿主的扩展换算器。`Area`、`Length`、`Weight` 等只读字段对应各单位类别的共享实例。例如，`Unit.Converters.Length.Convert(1m, Unit.Length.Meter, Unit.Length.Centimeter)` 返回 `100m`。内置换算器始终可用，`Remove` 仅移除显式注册的扩展实例。

单位实例可通过 `IUnit.Converter` 指定首选换算器，单位实现类型也可用 `[UnitConverter<PackConverter>]` 或 `[UnitConverter(typeof(PackConverter))]` 声明。每一端优先使用实例指定的换算器，再沿类型继承链取最近的声明。门户先尝试来源和目标两端声明的换算器，再在两端都未给出结果时尝试已注册的其他换算器。每个实例在一次换算中最多调用一次。同一阶段出现多个结果时引发 `InvalidOperationException`。

类型声明复用已注册的匹配实例，也支持按具体类型从宿主服务容器解析。离线调用可传入换算器实例，或为声明的换算器提供公共无参构造函数。`UnitConverterBase` 的派生类可通过基类构造函数传入单位代号及其比例、偏移参数。换算器按代号忽略大小写查找规则，同类内置单位使用其所属转换器的参数。需要动态提供参数时，可覆盖 `TryGetParameters`。

## 数量

`Quantity.Value` 保留原始数值类型。相等比较包含数值类型、数值和单位代号。比较单位代号时忽略大小写。要比较用不同单位表示的量，先显式换算到同一单位。

`Quantity.Parse`、类型转换器和 JSON 读取器接受 `value(unit)`、`value unit` 和紧凑写法，例如 `500公斤`、`1ULkg`。有两种完整解释时须明确边界。例如 `1ms` 可写作 `1(ms)`（一毫秒）或 `1m(s)`（`decimal` 类型的一秒）。写出时统一使用 `value(unit)` 及规范代号。对象格式的 JSON 仍可读取十进制数值及单位代号。

| 数值写法 | CLR 类型 |
|---|---|
| `1sb`、`1b` | `sbyte`、`byte` |
| `1s`、`1us` | `short`、`ushort` |
| `1`、`1u` | `int`、`uint` |
| `1L`、`1UL` | `long`、`ulong` |
| `1.0f` | `float` |
| `1.0`、`1e0`、`1.0d` | `double` |
| `1.0m` | `decimal` |

尾缀忽略大小写。非有限数和超出指定类型范围的数值会被拒绝，包括下溢为零的非零数值。解析扩展单位时，可将同一份快照传给 `Quantity.Parse(text, units)`、`Quantity.TryParse(text, units, out var quantity)` 或 `Quantity.CreateJsonConverter(units)`。传入快照时只在其中查找单位。类型转换可通过 `ITypeDescriptorContext.GetService` 提供类型为 `IReadOnlyDictionary<string, IUnit>` 的快照。遇到未知单位时，`TryParse` 返回 `false`，`Parse` 引发 `FormatException`，JSON 反序列化引发 `JsonException`。

```csharp
var units = await Unit.GetAsync(cancellation);
var options = new JsonSerializerOptions();
options.Converters.Add(Quantity.CreateJsonConverter(units));
var kilograms = JsonSerializer.Deserialize<Quantity>("\"1u(kg)\"", options);
var grams = await Unit.ConvertAsync(kilograms, Unit.Weight.Gram, cancellation);
```

内置单位换算对整数和十进制数使用 `decimal`，对二进制浮点数使用 `double`。结果是整数且在原整数类型范围内时保留原类型，有小数或超出原整数类型范围时使用 `decimal`。浮点结果超出 `float` 的有限范围，或转回 `float` 会使非零结果变为零时，使用 `double`。需要取整或保留小数位数时，对最终结果调用 `Round(digits, mode)`。默认中点远离零，也可用 `MidpointRounding` 指定向上或向下舍入。

来源采用十进制时，`Quantity.TryParse(..., preferDecimal: true)` 拒绝需要舍弃有效数字的十进制文本，带指数的数值也按同一规则检查。

## 金额与来源币种格式

`Zongsoft.Quantities.Amount` 保存一个 `decimal` 数值和一个 `Currency`。同币种金额可以加减，相等性同时考虑数值和币种。零元需要明确币种，`default(Amount)` 不能参与运算或序列化。

~~~csharp
var market = new CurrencyFormat((Currency.Yuan.CN, "元"));
var amount = Amount.Parse("1.00元", market);
amount.ToString();       // 1.00(CNY)
amount.ToString(market); // 1.00元
~~~

规范文本采用固定小数点。配置转换器、JSON 值及字典键使用 `1.00(CNY)`，同样接受 `1.00 CNY`。解析拒绝需要舍弃有效小数位的金额。来源简称由调用方显式提供。每个币种的首个名称用于输出，同一简称只能对应一个币种。三字母代码始终按代码解析。

## 按数量计价

`UnitPrice.Parse("1 USD/500 kg")` 通过 `ISpanParsable<UnitPrice>` 读取完整单价。只包含币种和计价数量时，使用 `TryParse(text, out currency, out basis)`。泛型解析使用内置单位，业务扩展单位通过带目录参数的重载解析。

`Zongsoft.Quantities.UnitPrice` 由金额 `Amount` 和正的计价基数 `Basis` 组成。鸡蛋的 `元/500公斤` 说明如何报价，`3200元/500公斤` 给出具体价格。两者都先识别分母的完整单位，省略数量取 1，带数量的分母交给 `Quantity` 解析。可传入包含扩展单位的同一份目录。

~~~csharp
using System.Globalization;
using Zongsoft.Quantities;

var market = new CurrencyFormat((Currency.Yuan.CN, "元"));
var culture = CultureInfo.GetCultureInfo("zh-CN");
var units = await Unit.GetAsync();
UnitPrice.TryParse("元/500公斤", units, culture, market, out var currency, out var basis);
if(UnitPrice.TryParse("3200元/500公斤", units, culture, market, out var price))
{
	var total = await price.GetAmountAsync(Quantity.Create(5, Unit.Weight.Tonne));
	// 5 吨包含 10 个计价基数，total 为 32000 CNY。
}
~~~

`GetAmountAsync` 通过现有单位换算器取得同口径数量，使用原币种计算金额。缺少适用换算规则时返回空值。金额按 `decimal` 的可表示精度计算，最终值需要舍入时使用中点取偶；结算时保留几位小数由业务决定。
