# Zongsoft.Data.ClickHouse 数据驱动插件库

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.ClickHouse)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.ClickHouse)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## 概述

[**Z**ongsoft.**D**ata.**C**lick**H**ouse](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/clickhouse) 是 [_**Z**ongsoft_](https://github.com/Zongsoft/framework) 开源框架中的数据引擎的底层驱动，提供了 [_**C**lick**H**ouse_](https://clickhouse.com) 数据库访问的相关功能，对上层应用透明，只需将该插件库部署到应用程序的插件目录中即可。


## 脚本探查

`accessor.Explorer.Probers["ClickHouse"].ProbeAsync(script, cancellation)`

识别 `{name:Type}` 值参数，读取 `Nullable(T)` 的可空性、`Decimal(p,s)` 的精度和标度以及 `FixedString(n)` 的长度。同名占位符必须使用一致的类型及类型参数。对于 `{code:FixedString(4)}`，如果调用方只声明 `DataType.String`，探查会补齐长度 `4`。用返回的 `Procedure` 登记脚本后，严格绑定会拒绝五字符输入。标识符参数不支持探查。仅提供参数声明，`Result` 为 `null`。

## 适用场景

当 Zongsoft 数据模型存储于 ClickHouse 时选择本包。上层应用仍面向 `IDataAccess`/`IDataService<T>`；本包负责把表达式和数据变更翻译为对应方言，并通过 ClickHouse.Driver 创建连接。

ClickHouse 是面向分析负载的列式数据库。将原本针对 OLTP 数据库设计的数据服务模式用于它之前，应确认变更操作与事务预期。

## 安装与插件部署

```shell
dotnet add package Zongsoft.Data.ClickHouse
```

请将 `Zongsoft.Data.ClickHouse.plugin` 与程序集一起部署。清单在宿主环境初始化时注册连接设置驱动，并在工作台下注册数据驱动；只有 NuGet 引用而缺少插件清单，不会在插件宿主中激活驱动。

## 连接配置

```xml
<options>
	<option path="/Data">
		<connectionSettings default="Application">
			<connectionSetting connectionSetting.name="Application"
			                   driver="ClickHouse"
			                   value="Server=127.0.0.1;Port=8123;Database=docs;UserName=docs_app;Password=REPLACE_WITH_TEST_PASSWORD;Protocol=http" />
		</connectionSettings>
	</option>
</options>
```

`driver` 不区分大小写，但建议使用规范拼写 `ClickHouse`。`value` 遵循 [Core 设置契约](../../../Zongsoft.Core/docs/settings.zh-Hans.md)，包含显式驱动参数和扩展属性。`GetOptions()` 将驱动参数映射为 ClickHouse.Driver 使用的原生选项；扩展属性保留在框架连接设置（`ConnectionSettings`）及其完整 `Value` 中。提供程序自身能力请查阅[提供程序文档](https://clickhouse.com/docs/integrations/csharp)。

> 💡 实体映射、条件、分页、事务和 `IDataAccess` 用法统一参阅 [Zongsoft.Data 指南](../../README.zh-Hans.md)。切换驱动不应迫使应用服务依赖提供程序连接类型。

连接字符串使用[本驱动公开的设置模型](src/Configuration/ClickHouseConnectionSettings.cs)，不保证支持底层 SDK 的全部关键字。示例仅指向本机测试环境；需要先准备数据库、账号及权限，并替换明确标注的测试凭据。不要把示例当作服务器初始化脚本。

## 从应用接口访问

消费模块引用 Core；宿主负责部署 Data 与本驱动。启动后通过公共提供者取得与配置同名的访问器：

```csharp
using Zongsoft.Data;
using Zongsoft.Services;

var provider = ApplicationContext.Current.Services
	.ResolveRequired<Zongsoft.Services.IServiceProvider<IDataAccess>>();
var data = provider.GetService("Application")
	?? throw new InvalidOperationException("Data accessor not found.");
Console.WriteLine(data.Name);
```

宿主装配与具名访问器的用法见 [Data 插件示例](../../README.zh-Hans.md#plugin-quickstart)。准备与所选数据库匹配的表结构和字段类型，并使用本驱动支持的操作；业务服务通过公共契约访问数据。

`Compression` 设置同时控制批量写入压缩；没有 `UseServerTimezone` 设置，日期时间行为由 ClickHouse 列类型及显式查询转换确定。

## 报表查询

开发版 `Zongsoft.Data.ClickHouse` 3.4.0 配套使用 `Zongsoft.Data` 8.5.0 和 `ClickHouse.Driver` 1.7.0。建议以 ClickHouse 26.9 为基线。使用关联筛选时，服务器需要支持相关子查询。

实体查询支持投影、可选关联、集合导航、条件筛选、排序、去重、分组、`HAVING` 和分页。未匹配的可选关联保留空值，关联计数为零。没有有效值的求和、平均值和极值返回空值。样本方差和样本标准差需要至少两个有效值。中位数按精确分位数计算，内存用量随组内数据量增加。

`Paging.Page` 分两次读取总数和当页数据。分组查询按组计数，去重查询按完整投影计数。并发写入可能让两次读取看到不同的数据。建议按包含唯一键的字段组合排序，只取一段数据时使用 `Paging.Limit`。

在 `.mapping` 的只读命令中为 `script` 指定 `driver="ClickHouse"`，使用单条原生 SQL 表达窗口函数和数组过滤。假设 `Sales` 包含 `City String` 和 `Amount Decimal(18,4)`，声明输入参数 `cities` 为 `string[]`、`minimum` 为 `decimal`，脚本可写成以下形式。

```sql
SELECT City, count() AS Quantity, sum(Amount) AS Revenue,
	row_number() OVER (ORDER BY sum(Amount) DESC, City) AS Ranking
FROM Sales
WHERE City IN {cities:Array(String)} AND Amount >= {minimum:Decimal(18,4)}
GROUP BY City
ORDER BY Ranking
```

占位符使用 `{名称:类型}`，参数名不带 `@`。通过 `ExecuteAsync<T>` 传入参数并按列别名接收结果。每条命令返回一个结果集，不支持存储过程和输出参数。默认 `UseFormDataParameters=true`，通过 HTTP 表单发送参数，适合较长的筛选列表。若代理只接受 URL 参数，可设为 `false` 并核对请求地址长度限制。

## 运行行为

`DateOnly` 和 `TimeOnly` 参数分别映射为 `Date` 和 `Time`。`Time` 的精度为秒。列允许空值时可传入 `null` 或 `DBNull.Value`。

ClickHouse 默认禁用数据库事务。在环境事务中独立导入时，驱动在读取输入前取得独立连接。输入回调可以终结环境事务，回滚环境事务不会撤销独立导入。

环境事务可执行查询、存在性判断、聚合和只读命名命令。写入和普通导入会抛出 `NotSupportedException`。需要独立写入时，在 `TransactionContext.SuppressAsync` 中执行，或为独立导入设置 `DataImportOptions.TransactionSuppressed`。外层回滚不会撤销这些写入。

数据库操作通过 `IDataAccess` / `IDataService<T>` 的异步方法执行，查询结果使用 `await foreach` 消费；事务提交、回滚和资源释放均需要等待完成。导入支持内存集合与异步数据源，取消令牌传递给实际操作。更新、删除和增改受表引擎限制，使用前需单独验证。

🚨 切勿提交生产连接字符串。请使用部署期配置或秘密提供程序、为数据库身份授予最小权限，并先在可丢弃数据库中验证破坏性变更。

开发版 ClickHouse 驱动 3.4.0 使用 `bitNot`、`bitAnd`、`bitOr`、`bitXor` 计算按位表达式。例如，`(~Flags & 7) = 3` 对取反后的低三位进行比较。

## 兼容性与测试

宿主需提供 `Zongsoft.Core` 8.10.0 或更高版本，并加载 `Zongsoft.Data` 8.5.0 或更高版本。

数据库行为无法完全移植。请在与生产相同的服务器/提供程序版本上验证标识符大小写、空值和比较规则、日期时间精度、生成值、事务语义与批量导入约束。连接设置和命令创建测试可离线运行；查询和批量导入的端到端验证需要显式配置的一次性 ClickHouse 数据库。

## 单元测试

按[驱动容器测试](../../README.zh-Hans.md#driver-tests)的步骤，在 [test](test) 目录使用[启动脚本](test/Zongsoft.Data.ClickHouse-pod.start.cmd)和[停止脚本](test/Zongsoft.Data.ClickHouse-pod.stop.cmd)。默认连接本机 `8123` 端口的 `zongsoft` 库。如已设置 `ZONGSOFT_CLICKHOUSE_TEST_CONNECTION_STRING`，测试优先使用该连接。

## 延伸阅读

- [Zongsoft.Data 使用指南](../../README.zh-Hans.md)
- [驱动实现规则](../../AGENTS.md)
- [数据引擎实现技能](../../SKILL.md)
- [ClickHouse 提供程序文档](https://clickhouse.com/docs/integrations/csharp)

## 插件化接入

优先通过宿主组合本能力；包引用用于编译，而插件加载还需要部署清单和运行产物。完整流程见[插件化入门](../../../Zongsoft.Plugins/README.zh-Hans.md)。

清单将驱动加入 `/Workbench/Data/Drivers` 及连接设置注册表。配置前文的准确驱动键、部署应用映射，再从宿主获取 IDataAccess。创建或迁移数据库仍是应用的显式操作。

| 运行产物 | 源码依据 |
| --- | --- |
| `Zongsoft.Data.ClickHouse` | [Zongsoft.Data.ClickHouse.plugin](src/Zongsoft.Data.ClickHouse.plugin) |
| 文件复制及依赖 | [Zongsoft.Data.ClickHouse.deploy](src/Zongsoft.Data.ClickHouse.deploy) |

在已有宿主的 `.deploy` 中加入以下片段（保留宿主原有 Main 等基础清单，不要用片段覆盖整份文件）：

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data clickhouse]
nuget:Zongsoft.Data.ClickHouse
```

按入门指南在测试部署目录执行 `dotnet deploy`，指定匹配宿主的 `framework`、`platform`、`architecture`，并按需指定 `site`。实际部署应固定兼容版本；片段没有列出的数据库、缓存、商业运行时等应用依赖仍需另外准备。

清单列出的附属产物包括：`Zongsoft.Data.ClickHouse.plugin`。同时保留程序集、依赖与附属资源目录。部署后重启宿主，先检查插件加载与服务/驱动注册，再验证前文的使用流程；不要把“文件已复制”当作“功能已启用”。
