# Zongsoft.Data.SQLite 数据驱动插件库

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.SQLite)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.SQLite)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## 概述

[**Z**ongsoft.**D**ata.**SQL**ite](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/sqlite) 是 [_**Z**ongsoft_](https://github.com/Zongsoft/framework) 开源框架中的数据引擎的底层驱动，提供了 [_**SQL**ite_](https://sqlite.org) 数据库访问的相关功能，对上层应用透明，只需将该插件库部署到应用程序的插件目录中即可。


## 脚本探查

`accessor.Explorer.Probers["SQLite"].ProbeAsync(script, parameters, cancellation)`

仅预编译单条查询或数据操作。支持 `@name`、`:name` 和 `$name`，不支持位置参数或 `PRAGMA`。参数名区分大小写。对于 `@store`，动态探查可为逻辑名 `Store` 补上别名。命名映射应显式指定 `Alias` 为 `store` 或 `@store`。声明为 `NVARCHAR(30)` 或 `DECIMAL(18,4)` 的列会提供长度或精度与标度。无声明类型的表达式使用 `DataType.Object`。语句结束后允许空白和注释，尾部含额外分号时拒绝探查。

实际查询的 `GetFieldsAsync` 优先使用 SQLite 提供的类型名。读取器省略的长度、精度和标度保留为 `null`。仅有 `TINYINT` 类型名时无法判断是否为布尔值。无声明类型的表达式即使没有数据也可能被标为 `BLOB`。这两种情况使用 `DataType.Object`，表中声明的 `BLOB` 列仍为 `DataType.Binary`。

## 适用场景

当 Zongsoft 数据模型存储于 SQLite 时选择本包。上层应用仍面向 `IDataAccessor`/`IDataService<T>`；本包负责把表达式和数据变更翻译为对应方言，并通过 Microsoft.Data.Sqlite 创建连接。

SQLite 是嵌入式文件数据库，并发写入、锁、日志模式、内存连接生命周期、类型亲和性和路径权限与客户端/服务器数据库明显不同。

## 安装与插件部署

```shell
dotnet add package Zongsoft.Data.SQLite
```

请将 `Zongsoft.Data.SQLite.plugin` 与程序集一起部署。清单在宿主环境初始化时注册连接设置驱动，并在工作台下注册数据驱动；只有 NuGet 引用而缺少插件清单，不会在插件宿主中激活驱动。

## 连接配置

```xml
<options>
	<option path="/Data">
		<connectionSettings default="Application">
			<connectionSetting connectionSetting.name="Application"
			                   driver="SQLite"
			                   value="Database=docs.db;Mode=ReadWriteCreate;ForeignKeys=true" />
		</connectionSettings>
	</option>
</options>
```

`driver` 不区分大小写，但建议使用规范拼写 `SQLite`。`value` 遵循 [Core 设置契约](../../../Zongsoft.Core/docs/settings.zh-Hans.md)，包含显式驱动参数和扩展属性。`GetOptions()` 将驱动参数映射为 Microsoft.Data.Sqlite 使用的原生选项；扩展属性保留在框架连接设置（`ConnectionSettings`）及其完整 `Value` 中。提供程序自身能力请查阅[提供程序文档](https://learn.microsoft.com/zh-cn/dotnet/standard/data/sqlite/)。

> 💡 实体映射、条件、分页、事务和 `IDataAccessor` 用法统一参阅 [Zongsoft.Data 指南](../../README.zh-Hans.md)。切换驱动不应迫使应用服务依赖提供程序连接类型。

连接字符串使用[本驱动公开的设置模型](src/Configuration/SQLiteConnectionSettings.cs)，不保证支持底层 SDK 的全部关键字。示例创建或打开本机相对路径的文件库，不需要服务器账号；运行身份需有文件及目录权限。`ReadWriteCreate` 允许创建缺失文件，`ReadWrite` 要求文件已存在；这不会自动创建业务表。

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

配合开发版 Data 9.0.0 使用时，布尔字段上的 `&`、`|` 遵循 SQL 的三值逻辑，整数字段上的 `&`、`|` 执行按位运算。SQLite 驱动不支持 `^`，生成 SQL 时会抛出 `NotSupportedException`。

可用 `Database`、`DataSource`、`Data Source` 或 `Filename` 指定数据库。非空连接配置必须指定目标。多个名称指向不同目标时，驱动拒绝该配置。

数据库操作通过 `IDataAccessor` / `IDataService<T>` 的异步方法执行，查询结果使用 `await foreach` 消费；事务提交、回滚和资源释放均需要等待完成。导入支持内存集合与异步数据源，取消令牌传递给实际操作。 SQLite 底层仍同步执行数据库操作，异步方法不代表数据库 I/O 会让出线程。

可写的多语句命名命令在提交前读完所有结果集。`ExecuteAsync<T>` 只返回首个结果集，`ExecuteScalarAsync` 只取该结果集首行首列，首集无行时返回 `null`，SQL 空值返回 `DBNull.Value`。非泛型 `ExecuteAsync` 返回 SQLite 提供程序报告的累计受影响行数（`RecordsAffected`）。混合写入和建表、删表等语句时，该值可能与实际变更的记录数不同。后续语句执行或读取失败时，启用事务的独立会话会请求回滚。取消或读取失败后，SQLite 在释放读取器时仍可能执行后续语句。使用环境事务时，请显式回滚根事务。

🚨 限制数据库文件及其目录的访问权限；备份前核对 WAL/日志文件与连接状态。修改结构或清空数据前先在可丢弃文件库中验证。

SQL 占位符区分大小写。参数声明应按 SQL 原样填写占位符，使用别名时由别名匹配占位符。调用方仍可按逻辑名称忽略大小写传参。匿名命令已登记错误声明时，请在停止使用该命令后移除原登记，再以正确的拼写登记。

若同一条 SQL 同时使用 `@p1` 和 `:p1`，请在参数声明或别名中分别写明两个完整占位符。匿名占位符 `?` 生成的 `p1` 缺少前缀，SQLite 无法区分这两个参数。

异步导入期间，若读取或写入失败且输入枚举器释放也失败，`AggregateException.InnerExceptions` 按顺序保留操作故障和释放故障。主键、唯一键及外键冲突保留相应的结构化异常和原始 SQLite 异常。

## 兼容性与测试

宿主需提供 `Zongsoft.Core` 9.0.0 或更高版本，并加载 `Zongsoft.Data` 9.0.0 或更高版本。

数据库行为无法完全移植。请在与生产相同的服务器/提供程序版本上验证标识符大小写、空值和比较规则、日期时间精度、生成值、事务语义与批量导入约束。仓库测试需要显式配置可丢弃数据库，不属于普通离线单元测试。

## 延伸阅读

- [Zongsoft.Data 使用指南](../../README.zh-Hans.md)
- [驱动实现规则](../../AGENTS.md)
- [数据引擎实现技能](../../SKILL.md)
- [SQLite 提供程序文档](https://learn.microsoft.com/zh-cn/dotnet/standard/data/sqlite/)

## 插件化接入

优先通过宿主组合本能力；包引用用于编译，而插件加载还需要部署清单和运行产物。完整流程见[插件化入门](../../../Zongsoft.Plugins/README.zh-Hans.md)。

清单将驱动加入 `/Workbench/Data/Drivers` 及连接设置注册表。配置前文的准确驱动键、部署应用映射，再从宿主获取 IDataAccessor。创建或迁移数据库仍是应用的显式操作。

| 运行产物 | 源码依据 |
| --- | --- |
| `Zongsoft.Data.SQLite` | [Zongsoft.Data.SQLite.plugin](src/Zongsoft.Data.SQLite.plugin) |
| 文件复制及依赖 | [Zongsoft.Data.SQLite.deploy](src/Zongsoft.Data.SQLite.deploy) |

在已有宿主的 `.deploy` 中加入以下片段（保留宿主原有 Main 等基础清单，不要用片段覆盖整份文件）：

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data sqlite]
nuget:Zongsoft.Data.SQLite
```

按入门指南在测试部署目录执行 `dotnet deploy`，指定匹配宿主的 `framework`、`platform`、`architecture`，并按需指定 `site`。实际部署应固定兼容版本；片段没有列出的数据库、缓存、商业运行时等应用依赖仍需另外准备。

清单列出的附属产物包括：`Zongsoft.Data.SQLite.plugin`。同时保留程序集、依赖与附属资源目录。部署后重启宿主，先检查插件加载与服务/驱动注册，再验证前文的使用流程；不要把“文件已复制”当作“功能已启用”。

### 原生依赖排障

Windows x64 手工部署需要让匹配架构的 `e_sqlite3.dll` 可被托管组件加载，不能假设插件子目录中的 `runtimes` 会自动加入原生搜索路径。项目与部署清单使用 Microsoft.Data.Sqlite `11.0.1`、SQLitePCLRaw `3.0.5` 和 `SQLite` `3.55.0`，部署时须保留对应原生资源。
