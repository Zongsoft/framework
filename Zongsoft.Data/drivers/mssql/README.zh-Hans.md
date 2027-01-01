# Zongsoft.Data.MsSql 数据驱动插件库

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.MsSql)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.MsSql)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## 概述

[**Z**ongsoft.**D**ata.**M**s**S**ql](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/mssql) 是 [_**Z**ongsoft_](https://github.com/Zongsoft/framework) 开源框架中的数据引擎的底层驱动，提供了 [_**M**icrosoft **SQL** **S**erver_](https://www.microsoft.com/sql-server) 数据库访问的相关功能，对上层应用透明，只需将该插件库部署到应用程序的插件目录中即可。


## 脚本探查

`accessor.Explorer.Probers["MsSql"].ProbeAsync(script, parameters, cancellation)`

通过 SQL Server 的系统描述接口获取参数和首个结果集。若参数重复使用或类型不明确导致推断失败，请向 `ProbeAsync` 传入参数声明。命名存储过程按映射别名查询对象元数据。参数已确定时，动态 SQL、临时表或递归等仍可能使 `Result` 为 `null`。语法和权限错误会抛出异常。

## 适用场景

当 Zongsoft 数据模型存储于 Microsoft SQL Server 时选择本包。上层应用仍面向 `IDataAccessor`/`IDataService<T>`；本包负责把表达式和数据变更翻译为对应方言，并通过 Microsoft.Data.SqlClient 创建连接。

SQL Server 方言负责标识符引用、标识值回读、分页、参数和批量导入；服务器权限和事务隔离级别仍由部署环境决定。

## 安装与插件部署

```shell
dotnet add package Zongsoft.Data.MsSql
```

请将 `Zongsoft.Data.MsSql.plugin` 与程序集一起部署。清单在宿主环境初始化时注册连接设置驱动，并在工作台下注册数据驱动；只有 NuGet 引用而缺少插件清单，不会在插件宿主中激活驱动。

## 连接配置

开发版驱动使用 Microsoft.Data.SqlClient 8.0.0。默认情况下，等待连接池分配连接和登录共用连接超时时间。连接池繁忙时，等待时间会减少可用于登录的时间。

```xml
<options>
	<option path="/Data">
		<connectionSettings default="Application">
			<connectionSetting connectionSetting.name="Application"
			                   driver="MsSql"
			                   value="Server=localhost;Database=docs;IntegratedSecurity=true" />
		</connectionSettings>
	</option>
</options>
```

`driver` 不区分大小写，但建议使用规范拼写 `MsSql`。`value` 遵循 [Core 设置契约](../../../Zongsoft.Core/docs/settings.zh-Hans.md)，包含显式驱动参数和扩展属性。`GetOptions()` 将驱动参数映射为 Microsoft.Data.SqlClient 使用的原生选项；扩展属性保留在框架连接设置（`ConnectionSettings`）及其完整 `Value` 中。提供程序自身能力请查阅[提供程序文档](https://learn.microsoft.com/zh-cn/sql/connect/ado-net/introduction-microsoft-data-sqlclient-namespace)。

> 💡 实体映射、条件、分页、事务和 `IDataAccessor` 用法统一参阅 [Zongsoft.Data 指南](../../README.zh-Hans.md)。切换驱动不应迫使应用服务依赖提供程序连接类型。

连接字符串使用[本驱动公开的设置模型](src/Configuration/MsSqlConnectionSettings.cs)，不保证支持底层 SDK 的全部关键字。示例仅指向本机测试环境；需要先准备数据库、账号及权限，并替换明确标注的测试凭据。不要把示例当作服务器初始化脚本。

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

环境事务外默认启用多活动结果集（MARS）。设置 `MultipleActiveResultSets=False` 后，已有活动读取器期间的新读取器使用独立连接。环境事务内统一按需缓冲剩余结果，与 MARS 设置无关。显式提交或回滚前请结束枚举。

数据库操作通过 `IDataAccessor` / `IDataService<T>` 的异步方法执行，查询结果使用 `await foreach` 消费；事务提交、回滚和资源释放均需要等待完成。导入支持内存集合与异步数据源，取消令牌传递给实际操作。

导入按最多 1024 行分批准备和写入，输入只枚举一次。默认各批次使用同一会话事务，无环境事务时由操作完成后统一提交；失败或取消会回滚操作自有事务中的批次。有环境事务时由调用方决定提交或回滚。在环境事务中，禁用数据库事务的数据源拒绝常规导入。显式设置 `TransactionSuppressed` 时，导入在枚举首批输入前取得独立连接，输入回调可以终结环境事务。已写入批次不会随调用方事务回滚，后续输入或写入失败也可能保留已完成批次。

🚨 切勿提交生产连接字符串。请使用部署期配置或秘密提供程序、为数据库身份授予最小权限，并先在可丢弃数据库中验证破坏性变更。

开发版 SQL Server 驱动 8.4.0 支持 `!Enabled`、`~Flags` 和布尔字段间的 `&`、`|`。比较或写入可空 `bit` 字段时，`false & null` 得到 `false`，`true | null` 得到 `true`，`true & null` 与 `false | null` 均得到 `null`。

## 兼容性与测试

宿主需提供 `Zongsoft.Core` 9.0.0 或更高版本，并加载 `Zongsoft.Data` 9.0.0 或更高版本。

数据库行为无法完全移植。请在与生产相同的服务器/提供程序版本上验证标识符大小写、空值和比较规则、日期时间精度、生成值、事务语义与批量导入约束。仓库测试需要显式配置可丢弃数据库，不属于普通离线单元测试。

## 单元测试

按[驱动容器测试](../../README.zh-Hans.md#driver-tests)的步骤，在 [test](test) 目录使用[启动脚本](test/Zongsoft.Data.MsSql-pod.start.cmd)和[停止脚本](test/Zongsoft.Data.MsSql-pod.stop.cmd)。默认连接本机 `1433` 端口的 `zongsoft` 库。测试容器在 `zongsoft` 库启用读已提交快照隔离。如已设置 `ZONGSOFT_MSSQL_TEST_CONNECTION_STRING`，测试优先使用该连接。

## 延伸阅读

- [Zongsoft.Data 使用指南](../../README.zh-Hans.md)
- [驱动实现规则](../../AGENTS.md)
- [数据引擎实现技能](../../SKILL.md)
- [Microsoft SQL Server 提供程序文档](https://learn.microsoft.com/zh-cn/sql/connect/ado-net/introduction-microsoft-data-sqlclient-namespace)

## 插件化接入

优先通过宿主组合本能力；包引用用于编译，而插件加载还需要部署清单和运行产物。完整流程见[插件化入门](../../../Zongsoft.Plugins/README.zh-Hans.md)。

清单将驱动加入 `/Workbench/Data/Drivers` 及连接设置注册表。配置前文的准确驱动键、部署应用映射，再从宿主获取 IDataAccessor。创建或迁移数据库仍是应用的显式操作。

| 运行产物 | 源码依据 |
| --- | --- |
| `Zongsoft.Data.MsSql` | [Zongsoft.Data.MsSql.plugin](src/Zongsoft.Data.MsSql.plugin) |
| 文件复制及依赖 | [Zongsoft.Data.MsSql.deploy](src/Zongsoft.Data.MsSql.deploy) |

在已有宿主的 `.deploy` 中加入以下片段（保留宿主原有 Main 等基础清单，不要用片段覆盖整份文件）：

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data mssql]
nuget:Zongsoft.Data.MsSql
```

按入门指南在测试部署目录执行 `dotnet deploy`，指定匹配宿主的 `framework`、`platform`、`architecture`，并按需指定 `site`。实际部署应固定兼容版本；片段没有列出的数据库、缓存、商业运行时等应用依赖仍需另外准备。

清单列出的附属产物包括：`Zongsoft.Data.MsSql.plugin`。同时保留程序集、依赖与附属资源目录。部署后重启宿主，先检查插件加载与服务/驱动注册，再验证前文的使用流程；不要把“文件已复制”当作“功能已启用”。
