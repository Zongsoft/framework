# Zongsoft.Data.PostgreSql 数据驱动插件库

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.PostgreSql)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.PostgreSql)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## 概述

[**Z**ongsoft.**D**ata.**P**ostgre**S**ql](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/postgres) 是 [_**Z**ongsoft_](https://github.com/Zongsoft/framework) 开源框架中的数据引擎的底层驱动，提供了 [_**P**ostgre**SQL**_](https://www.postgresql.org) 数据库访问的相关功能，对上层应用透明，只需将该插件库部署到应用程序的插件目录中即可。


## 脚本探查

`accessor.Explorer.Probers["PostgreSql"].ProbeAsync(script, parameters, cancellation)`

请为 `@name` 或 `:name` 等占位符完整声明参数。驱动使用声明向 PostgreSQL 请求结果字段。脚本、存储过程和实际查询均按原生类型描述字段，保留数组信息。存储过程读取具名输出参数，重载不明确时结果未知。

探查与执行使用相同的参数类型。数组按元素类型声明，例如 `new Procedure.Parameter("ids", DataType.Get("Int32[]"))`，执行时传入 `int[]`。`DataType.String` 和 `DataType.Json` 分别绑定为 `text` 和 `json`。`byte[]` 对应单个 `bytea` 值。

## 适用场景

当 Zongsoft 数据模型存储于 PostgreSQL 时选择本包。上层应用仍面向 `IDataAccessor`/`IDataService<T>`；本包负责把表达式和数据变更翻译为对应方言，并通过 Npgsql 创建连接。

本方言负责 PostgreSQL 标识符、RETURNING、分页、参数、受支持的数组/自定义类型以及批量导入；Schema 搜索路径与服务器扩展应显式配置。

## 安装与插件部署

```shell
dotnet add package Zongsoft.Data.PostgreSql
```

请将 `Zongsoft.Data.PostgreSql.plugin` 与程序集一起部署。清单在宿主环境初始化时注册连接设置驱动，并在工作台下注册数据驱动；只有 NuGet 引用而缺少插件清单，不会在插件宿主中激活驱动。

## 连接配置

开发版驱动使用 Npgsql 11.0.0，不支持 `Multiplexing`。使用 .NET 10 宿主时，需确保 `Microsoft.Extensions.Logging.Abstractions` 和 `Microsoft.Extensions.DependencyInjection.Abstractions` 可解析到 11.0.0 或更高兼容版本。

```xml
<options>
	<option path="/Data">
		<connectionSettings default="Application">
			<connectionSetting connectionSetting.name="Application"
			                   driver="PostgreSQL"
			                   value="Server=127.0.0.1;Port=5432;Database=docs;UserName=docs_app;Password=REPLACE_WITH_TEST_PASSWORD" />
		</connectionSettings>
	</option>
</options>
```

`driver` 不区分大小写，但建议使用规范拼写 `PostgreSQL`。`value` 遵循 [Core 设置契约](../../../Zongsoft.Core/docs/settings.zh-Hans.md)，包含显式驱动参数和扩展属性。`GetOptions()` 将驱动参数映射为 Npgsql 使用的原生选项；扩展属性保留在框架连接设置（`ConnectionSettings`）及其完整 `Value` 中。提供程序自身能力请查阅[提供程序文档](https://www.npgsql.org/doc/)。

> 💡 实体映射、条件、分页、事务和 `IDataAccessor` 用法统一参阅 [Zongsoft.Data 指南](../../README.zh-Hans.md)。切换驱动不应迫使应用服务依赖提供程序连接类型。

连接字符串使用[本驱动公开的设置模型](src/Configuration/PostgreSqlConnectionSettings.cs)，不保证支持底层 SDK 的全部关键字。示例仅指向本机测试环境；需要先准备数据库、账号及权限，并替换明确标注的测试凭据。不要把示例当作服务器初始化脚本。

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

配合开发版 Data 9.0.0 使用时，整数表达式 `Flags ^ 3` 表示按位异或，对应 PostgreSQL 的 `Flags # 3`。

`type="date"` 对应 `DateOnly`。`type="time"` 表示日内时刻，对应 `TimeOnly`。时长请使用 `type="interval"` 和 `TimeSpan`。

数据库操作通过 `IDataAccessor` / `IDataService<T>` 的异步方法执行，查询结果使用 `await foreach` 消费；事务提交、回滚和资源释放均需要等待完成。导入支持内存集合与异步数据源，取消令牌传递给实际操作。

🚨 切勿提交生产连接字符串。请使用部署期配置或秘密提供程序、为数据库身份授予最小权限，并先在可丢弃数据库中验证破坏性变更。

重复键错误返回 `DataConstraintException`（`Code = 23505`），外键冲突返回 `DataConflictException`（`Code = 23503`），字段超长返回 `DataArgumentException`；原始数据库异常保存在 `InnerException` 中。约束名、表名和字段名以数据库可提供的信息为准，字段集合可能为空；冲突值 `Value` 不提供。其他数据库错误保留原异常。

### 提交前验证

PostgreSQL 事务进入失败状态后，提交请求可能以回滚结束。请配套使用支持提交前验证的 `Zongsoft.Data` 和 PostgreSQL 驱动，并通过根事务或独立会话终结事务。直接提交原生事务会绕过检查。

每次实际提交前，驱动在原连接的事务中执行一次 `SELECT 1`，增加一次数据库往返。同一事务内多次写入只检查一次。回滚和未创建数据库事务的会话不执行检查。

捕获语句异常或由 `Error` 事件处理异常后，事务仍可能处于失败状态。此时提交会抛出 `PostgresException`（SQLSTATE `25P02`）并尝试回滚。确认回滚后会话状态为 `Aborted`，回滚失败时为 `Undetermined`。如已成功回退到出错前的保存点，可以提交保留下来的写入。

## 兼容性与测试

宿主需提供 `Zongsoft.Core` 9.0.0 或更高版本，并加载 `Zongsoft.Data` 9.0.0 或更高版本。

数据库行为无法完全移植。请在与生产相同的服务器/提供程序版本上验证标识符大小写、空值和比较规则、日期时间精度、生成值、事务语义与批量导入约束。仓库测试需要显式配置可丢弃数据库，不属于普通离线单元测试。

## 单元测试

按[驱动容器测试](../../README.zh-Hans.md#driver-tests)的步骤，在 [test](test) 目录使用[启动脚本](test/Zongsoft.Data.PostgreSql-pod.start.cmd)和[停止脚本](test/Zongsoft.Data.PostgreSql-pod.stop.cmd)。默认连接本机 `5432` 端口的 `zongsoft` 库。测试容器的时区为 `Asia/Shanghai`。如已设置 `ZONGSOFT_POSTGRES_TEST_CONNECTION_STRING`，测试优先使用该连接。

## 延伸阅读

- [Zongsoft.Data 使用指南](../../README.zh-Hans.md)
- [驱动实现规则](../../AGENTS.md)
- [数据引擎实现技能](../../SKILL.md)
- [PostgreSQL 提供程序文档](https://www.npgsql.org/doc/)

## 插件化接入

优先通过宿主组合本能力；包引用用于编译，而插件加载还需要部署清单和运行产物。完整流程见[插件化入门](../../../Zongsoft.Plugins/README.zh-Hans.md)。

清单将驱动加入 `/Workbench/Data/Drivers` 及连接设置注册表。配置前文的准确驱动键、部署应用映射，再从宿主获取 IDataAccessor。创建或迁移数据库仍是应用的显式操作。

| 运行产物 | 源码依据 |
| --- | --- |
| `Zongsoft.Data.PostgreSql` | [Zongsoft.Data.PostgreSql.plugin](src/Zongsoft.Data.PostgreSql.plugin) |
| 文件复制及依赖 | [Zongsoft.Data.PostgreSql.deploy](src/Zongsoft.Data.PostgreSql.deploy) |

在已有宿主的 `.deploy` 中加入以下片段（保留宿主原有 Main 等基础清单，不要用片段覆盖整份文件）：

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data postgresql]
nuget:Zongsoft.Data.PostgreSql
```

按入门指南在测试部署目录执行 `dotnet deploy`，指定匹配宿主的 `framework`、`platform`、`architecture`，并按需指定 `site`。实际部署应固定兼容版本；片段没有列出的数据库、缓存、商业运行时等应用依赖仍需另外准备。

清单列出的附属产物包括：`Zongsoft.Data.PostgreSql.plugin`。同时保留程序集、依赖与附属资源目录。部署后重启宿主，先检查插件加载与服务/驱动注册，再验证前文的使用流程；不要把“文件已复制”当作“功能已启用”。
