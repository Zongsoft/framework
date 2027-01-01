# Zongsoft.Data.Influx 数据驱动插件库

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.Influx)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.Influx)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## 概述

[**Z**ongsoft.**D**ata.**I**nflux](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/influx) 是 [_**Z**ongsoft_](https://github.com/Zongsoft/framework) 开源框架中的数据引擎的底层驱动，提供了 [_**I**nflux**DB**_](https://www.influxdata.com) 时序库访问的相关功能，对上层应用透明，只需将该插件库部署到应用程序的插件目录中即可。


## 脚本探查

`accessor.Explorer.Probers["Influx"].ProbeAsync(script, parameters, cancellation)`

请完整声明 `$name` 参数，名称区分大小写。例如，在 `WHERE store_id = $store` 中，若逻辑名为 `Store`，请设置 `Alias = "store"`。探查保留声明，`Result` 为 `null`。

## 适用场景

当 Zongsoft 数据模型存储于 InfluxDB 3 时选择本包。上层应用仍面向 `IDataAccessor`/`IDataService<T>`；本包负责把表达式和数据变更翻译为对应方言，并通过 InfluxDB3.Client 创建连接。

InfluxDB 是时序系统；Measurement、Tag、Field、时间戳、Bucket/Database 和查询语言都不等同于关系表，必须显式建模并验证。

## 安装与插件部署

```shell
dotnet add package Zongsoft.Data.Influx
```

请将 `Zongsoft.Data.Influx.plugin` 与程序集一起部署。清单在宿主环境初始化时注册连接设置驱动，并在工作台下注册数据驱动；只有 NuGet 引用而缺少插件清单，不会在插件宿主中激活驱动。

## 连接配置

开发版驱动使用 InfluxDB3.Client 1.10.0。连接设置中的 `Timeout` 同时适用于查询和写入，默认值为 15 秒。

```xml
<options>
	<option path="/Data">
		<connectionSettings default="Application">
			<connectionSetting connectionSetting.name="Application"
			                   driver="Influx"
			                   value="Server=http://127.0.0.1:8181;Database=docs;Token=REPLACE_WITH_TEST_TOKEN;Precision=ms" />
		</connectionSettings>
	</option>
</options>
```

`driver` 不区分大小写，但建议使用规范拼写 `Influx`。`value` 遵循 [Core 设置契约](../../../Zongsoft.Core/docs/settings.zh-Hans.md)，包含显式驱动参数和扩展属性。`GetOptions()` 将驱动参数映射为 InfluxDB3.Client 使用的原生选项；扩展属性保留在框架连接设置（`ConnectionSettings`）及其完整 `Value` 中。提供程序自身能力请查阅[提供程序文档](https://docs.influxdata.com/influxdb3/)。

> 💡 实体映射、条件、分页、事务和 `IDataAccessor` 用法统一参阅 [Zongsoft.Data 指南](../../README.zh-Hans.md)。切换驱动不应迫使应用服务依赖提供程序连接类型。

连接字符串使用[本驱动公开的设置模型](src/Configuration/InfluxConnectionSettings.cs)，不保证支持底层 SDK 的全部关键字。示例仅指向本机测试环境；需要先准备数据库、账号及权限，并替换明确标注的测试凭据。不要把示例当作服务器初始化脚本。

## 从应用接口访问

消费模块引用 Core；宿主负责部署 Data 与本驱动。启动后通过公共提供者取得与配置同名的访问器：

```csharp
using Zongsoft.Data;
using Zongsoft.Services;

var provider = ApplicationContext.Current.Services
	.ResolveRequired<Zongsoft.Services.IServiceProvider<IDataAccessor>>();
var data = provider.GetService("Application")
	?? throw new InvalidOperationException("Data accessor not found.");
Console.WriteLine(data.Name);
```

宿主装配与具名访问器的用法见 [Data 插件示例](../../README.zh-Hans.md#plugin-quickstart)。准备与所选数据库匹配的表结构和字段类型，并使用本驱动支持的操作；业务服务通过公共契约访问数据。

## 运行行为

普通字段、标签和查询参数使用 ISO 8601 文本表示 `DateOnly` 和 `TimeOnly`。新增和批量导入都会跳过值为 `null` 或 `DBNull.Value` 的字段和标签。每个数据点至少需要一个非空的普通字段。空值不会创建新列，也不会清除已有数据点中的字段。

标记为 `hint="timestamp"` 的属性对应 InfluxDB 的 `time` 列。`DateOnly` 表示当天 UTC 零点，包括 `1970-01-01`。单独的 `TimeOnly` 不能作为时间戳。

环境事务可执行查询、存在性判断、聚合和只读命名命令。写入和普通导入会抛出 `NotSupportedException`。需要独立写入时，在 `TransactionContext.SuppressAsync` 中执行。外层回滚不会撤销这些写入。

数据库操作通过 `IDataAccessor` / `IDataService<T>` 的异步方法执行，查询结果使用 `await foreach` 消费；事务提交、回滚和资源释放均需要等待完成。导入支持内存集合与异步数据源，取消令牌传递给实际操作。 本驱动尚未完整实现，异步 API 不表示所有查询或写入能力均可用；未支持的操作会明确失败，使用前须验证所需功能。

🚨 切勿提交生产连接字符串。请使用部署期配置或秘密提供程序、为数据库身份授予最小权限，并先在可丢弃数据库中验证破坏性变更。

开发版 Influx 驱动 1.4.0 支持逻辑非 `!`。在 InfluxDB 3 SQL 中，`~` 表示正则匹配。驱动遇到按位取反 `~Operand` 时会在生成 SQL 时抛出 `NotSupportedException`。

## 兼容性与测试

宿主需提供 `Zongsoft.Core` 9.0.0 或更高版本，并加载 `Zongsoft.Data` 9.0.0 或更高版本。

数据库行为无法完全移植。请在与生产相同的服务器/提供程序版本上验证标识符大小写、空值和比较规则、日期时间精度、生成值、事务语义与批量导入约束。仓库测试需要显式配置可丢弃数据库，不属于普通离线单元测试。

## 单元测试

按[驱动容器测试](../../README.zh-Hans.md#driver-tests)的步骤，在 [test](test) 目录使用[启动脚本](test/Zongsoft.Data.Influx-pod.start.cmd)和[停止脚本](test/Zongsoft.Data.Influx-pod.stop.cmd)。默认连接本机 `8181` 端口的 `zongsoft` 库。如已设置 `ZONGSOFT_INFLUX_TEST_CONNECTION_STRING`，测试优先使用该连接。

## 延伸阅读

- [Zongsoft.Data 使用指南](../../README.zh-Hans.md)
- [驱动实现规则](../../AGENTS.md)
- [数据引擎实现技能](../../SKILL.md)
- [InfluxDB 3 提供程序文档](https://docs.influxdata.com/influxdb3/)

## 插件化接入

优先通过宿主组合本能力；包引用用于编译，而插件加载还需要部署清单和运行产物。完整流程见[插件化入门](../../../Zongsoft.Plugins/README.zh-Hans.md)。

清单将驱动加入 `/Workbench/Data/Drivers` 及连接设置注册表。配置前文的准确驱动键、部署应用映射，再从宿主获取 IDataAccessor。创建或迁移数据库仍是应用的显式操作。

| 运行产物 | 源码依据 |
| --- | --- |
| `Zongsoft.Data.Influx` | [Zongsoft.Data.Influx.plugin](src/Zongsoft.Data.Influx.plugin) |
| 文件复制及依赖 | [Zongsoft.Data.Influx.deploy](src/Zongsoft.Data.Influx.deploy) |

在已有宿主的 `.deploy` 中加入以下片段（保留宿主原有 Main 等基础清单，不要用片段覆盖整份文件）：

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data influx]
nuget:Zongsoft.Data.Influx
```

按入门指南在测试部署目录执行 `dotnet deploy`，指定匹配宿主的 `framework`、`platform`、`architecture`，并按需指定 `site`。实际部署应固定兼容版本；片段没有列出的数据库、缓存、商业运行时等应用依赖仍需另外准备。

清单列出的附属产物包括：`Zongsoft.Data.Influx.plugin`。同时保留程序集、依赖与附属资源目录。部署后重启宿主，先检查插件加载与服务/驱动注册，再验证前文的使用流程；不要把“文件已复制”当作“功能已启用”。
