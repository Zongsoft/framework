# 计量单位与货币

`Zongsoft.Core` 在 `Zongsoft.Common` 命名空间提供只读的计量单位定义和货币类型。读取目录或换算标准单位均可脱离数据库使用。两个类型均实现 `ISpanParsable<T>`。`Parse` 和 `TryParse` 都接受字符串或 `ReadOnlySpan<char>`，按完整代号解析，与区域设置无关。解析失败时，`TryParse` 返回 `false` 并输出 `null`，`Parse` 抛出 `FormatException`。

## 配置与 JSON

.NET 配置绑定和 `TypeDescriptor` 可以直接读取 `CNY`、`KGM` 等代号。JSON 中声明为币种或计量单位的属性和字典键也使用代号。例如，`{"Currency":"CNY","Unit":"KGM"}` 可以还原为 `Currency.Yuan.CN` 和 `MeasurementUnit.Weight.Kilogram`。读入时忽略代号大小写，写出时使用规范代号。JSON 的 `null` 对应空引用。无效的值或键会引发 `JsonException`。

## 计量单位

代码中可通过类别和字段名直接取得内置单位，例如 `MeasurementUnit.Weight.Gram`。每个有单位的 `MeasurementUnitKind` 枚举项对应一个同名公共静态类。解析已收录的单位代号时返回对应字段的同一实例，未知代号解析失败。

`MeasurementUnit.All` 枚举内置定义，`GetUnits(MeasurementUnitKind)` 按物理量筛选，`TryGet(code, out unit)` 按大小写无关的代号查询。每项定义有 `Code`、`Kind`、`Name` 和 `Symbol`。Name 按当前界面语言读取。Symbol 优先采用单个 Unicode 字符，例如千克用 ㎏、毫米用 ㎜、摄氏度用 ℃。符号用于展示，持久化和查找使用稳定代号。

```csharp
using Zongsoft.Common;

var kilogram = MeasurementUnit.Weight.Kilogram;
MeasurementUnit.Weight.Tonne.TryConvert(1, kilogram, out var mass); // 1000
MeasurementUnit.TryGet("KGM", out var fromCode); // 与 kilogram 是同一个实例
MeasurementUnit.TryConvert(0, "CEL", "KEL", out var temperature); // 273.15
```

同类标准单位按基准单位的比例及偏移换算。未知代号、跨类别换算及非有限数值返回 false。质量类别保留已有的 Weight 名称和数值。常用单位代码采用 [UN/CEFACT 第 20 号建议](https://unece.org/code-list-recommendations)，物理量及符号参考 [国际计量局 SI 手册](https://www.bipm.org/en/publications/si-brochure)。为保留已有目录，中国大陆市斤使用项目代号 CN-JIN，1 市斤为 500 克；ONZ 表示常衡盎司。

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
using Zongsoft.Common;

var yuan = Currency.Yuan.CN;
var fromCode = Currency.Parse("cny"); // 与 yuan 是同一个实例
var fromRegion = Currency.FromRegion(new RegionInfo("CN")); // 同样取得人民币
var text = yuan.Format(1234.50m, new CultureInfo("en-US")); // CNY 1,234.50
```

本地默认货币采用 .NET 的区域货币格式。跨地区、无地区和固定文化的显示保留币种代码，以指定文化的数字格式和金额自身的小数位数展示。
