# Zongsoft.Data.MySql 数据驱动插件库

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.MySql)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.MySql)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## 概述

[**Z**ongsoft.**D**ata.**M**ySql](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/mysql) 是 [_**Z**ongsoft_](https://github.com/Zongsoft/framework) 开源框架中的数据引擎的底层驱动，提供了 [_**M**y**SQL**_](https://www.mysql.com) 数据库访问的相关功能，对上层应用透明，只需将该插件库部署到应用程序的插件目录中即可。


## 脚本探查

`accessor.Explorer.Probers["MySql"].ProbeAsync(script, parameters, cancellation)`

请完整声明参数。`ProbeAsync` 保留声明和读写特性，不连接数据库或改写脚本。无论是否声明只读，`Result` 均为 `null`。实际执行查询时，在 `IDataInterceptor.OnFetchingAsync` 中调用 `await context.Reader.GetFieldsAsync(cancellation)` 获取字段。零行结果也可提供字段。

```csharp
var prober = accessor.Explorer.Probers["MySql"];
var script = "SELECT SUM(Amount) AS NetAmount FROM Sales WHERE StoreId = @id";
var store = new Zongsoft.Data.Exploring.Procedure.Parameter("Store", DataType.Int32) { Alias = "id" };
var procedure = await prober.ProbeAsync(DataCommandMutability.None, script, [store], cancellation);
var command = accessor.Mapping.Commands.Script(prober.Driver, script, procedure);
```

同一条文本命令请选择命名参数（`@name` 或 `?name`）或位置参数（裸 `?`）。位置参数按顺序声明，并设置 `Alias = "?"`。构建命令时会拒绝混用两种声明。框架不检查脚本文本，若声明与占位符不一致，参数可能绑定到错误的位置。

## 适用场景

当 Zongsoft 数据模型存储于 MySQL 时选择本包。上层应用仍面向 `IDataAccessor`/`IDataService<T>`；本包负责把表达式和数据变更翻译为对应方言，并通过 MySqlConnector 创建连接。

本方言负责 MySQL 标识符、生成值回读、分页、参数和批量导入。服务器 SQL Mode 与字符集会改变验证和比较行为，应保持环境一致。

## 安装与插件部署

```shell
dotnet add package Zongsoft.Data.MySql
```

请将 `Zongsoft.Data.MySql.plugin` 与程序集一起部署。清单在宿主环境初始化时注册 MySQL 连接设置驱动，并在工作台注册数据驱动。应用插件可声明[数据库配置源](../../../Zongsoft.Core/docs/settings.zh-Hans.md#数据库配置)，在启动时读取配置表。

## 连接配置

```xml
<options>
	<option path="/Data">
		<connectionSettings default="Application">
			<connectionSetting connectionSetting.name="Application"
			                   driver="MySql"
			                   value="Server=127.0.0.1;Port=3306;Database=docs;UserName=docs_app;Password=REPLACE_WITH_TEST_PASSWORD;Charset=utf8mb4" />
		</connectionSettings>
	</option>
</options>
```

`driver` 不区分大小写，但建议使用规范拼写 `MySql`。`value` 遵循 [Core 设置契约](../../../Zongsoft.Core/docs/settings.zh-Hans.md)，包含显式驱动参数和扩展属性。`GetOptions()` 将驱动参数映射为 MySqlConnector 使用的原生选项；扩展属性保留在框架连接设置（`ConnectionSettings`）及其完整 `Value` 中。提供程序自身能力请查阅[提供程序文档](https://mysqlconnector.net/)。

> 💡 实体映射、条件、分页、事务和 `IDataAccessor` 用法统一参阅 [Zongsoft.Data 指南](../../README.zh-Hans.md)。切换驱动不应迫使应用服务依赖提供程序连接类型。

连接字符串使用[本驱动公开的设置模型](src/Configuration/MySqlConnectionSettings.cs)，不保证支持底层 SDK 的全部关键字。示例仅指向本机测试环境；需要先准备数据库、账号及权限，并替换明确标注的测试凭据。不要把示例当作服务器初始化脚本。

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

MySQL 的 `DATE` 和日内 `TIME` 分别对应 `DateOnly` 和 `TimeOnly`。批量导入时间最多保留六位小数，实际精度取决于列定义。负值或超过一天的 `TIME` 表示时长，读取时请使用 `TimeSpan`。

数据库操作通过 `IDataAccessor` / `IDataService<T>` 的异步方法执行，查询结果使用 `await foreach` 消费；事务提交、回滚和资源释放均需要等待完成。导入支持内存集合与异步数据源，取消令牌传递给实际操作。

🚨 切勿提交生产连接字符串。请使用部署期配置或秘密提供程序、为数据库身份授予最小权限，并先在可丢弃数据库中验证破坏性变更。

### 批量导入

`ImportAsync` 需要可写的临时目录和本地文件加载权限。导入器在查找成员和验证器之前确定本次操作的 `TransactionSuppressed` 和 `ConstraintIgnored`。验证器和输入回调随后对选项的修改只影响后续调用。输入只枚举一次，准备完成并释放输入枚举器后才加载数据。导入成功、失败或取消时均关闭并删除临时文件。

加入会话事务的导入在准备输入时允许按顺序执行同一事务的命令。若事务已失效，导入不会发送 `LOAD DATA`，即使枚举器处理了引发失效的错误。无论通过数据访问器还是直接调用 MySQL 导入器，共享导入从准备输入开始至结束期间，根事务拒绝显式提交和回滚。输入回调不得等待所属事务终结。加载期间请勿在同一连接上启动其他操作。在环境事务中指定 `TransactionSuppressed` 时，导入使用独立连接，输入回调终结环境事务后仍可完成导入。

### InnoDB 死锁与事务

会话事务遇到死锁 `1213` 或锁表空间耗尽 `1206` 后，请结束当前事务，在新事务中重试完整操作。即使调用方捕获错误或 `Error` 处理器将其标记为已处理，会话也会拒绝后续事务命令和提交，保留首次导致事务失效的错误。`LOAD DATA`、返回值操作的锁定查询和结果读取遇到上述错误时也保留首次错误，后续共享导入在消费输入之前就会失败。回滚成功时事务状态为 `Aborted`。默认设置下锁等待超时 `1205` 只撤销当前语句。启用 `innodb_rollback_on_timeout` 时，调用方遇到超时也应立即回滚整个事务。

在同一事务连接上，请等待上一条命令结束并释放读取器后再发起下一次操作。命令尚在执行或传回错误时，重叠写入和原生租约请求会被拒绝。读取 `HasRows`、获取标量值和关闭未读完的结果集时也可能收到数据库错误。标量转换和后续语句都失败时，`AggregateException` 按顺序保留两项异常。分页通知和数据填充器使用其他连接产生的异常不会使本会话的事务失效。

请在 `MySqlConnection.InfoMessage` 和 `ActivityListener.ActivityStopped` 等回调内部处理异常。若异常从这些回调传入连接器，可能覆盖数据库的原始错误，或使会话把其他连接的错误归到当前事务。

导入或处理写入返回值需要借用事务连接时，会话在借出前设置保存点，在下次复用或提交前核对保存点。连续借用并归还 `N` 次后提交，保存点检查共增加 `N + 1` 次往返。仅使用引擎命令无需额外探测。保存点丢失时会话拒绝继续执行和提交，可能收到 `1305`。借用请求在保存点操作期间取消时，会话等待该操作完成后再响应取消，不交付租约。取消本身不会使事务失效。

原生租约内的 SQL 由调用方直接执行。遇到 `1213` 或 `1206` 应立即停止使用该连接并归还租约。会话无法阻止同一原生租约内的下一条 SQL。请在同一次租约内完成自定义保存点操作，避免交错使用同一连接、跨租约回退保存点、执行隐式提交的 DDL 或自行终结事务。绕过租约直接使用会话连接的操作不受此检查保护。

<a id="returning-values"></a>
## 返回写入值

请求返回值的更新或删除独占事务连接，直到读回结果并完成清理。仅允许本次操作自身的写入回调复用该连接。其他操作申请同一连接时会收到 `InvalidOperationException`。请将 `Zongsoft.Data` 与 MySQL 驱动配套部署。

自定义写入执行器应将包含返回值请求的语句交给 `base.MutateAsync` 完整分派，可在 `OnMutatingAsync` 和 `OnMutatedAsync` 中扩展处理。直接调用 MySQL 的 `IReturningFeature.ExecuteAsync` 并自行传入普通写入回调，无法取得本次操作的连接复用权限，即使串行执行也可能收到 `InvalidOperationException`。

`DataUpdateOptions.Return` 支持 `Newer` 和 `Older`，`DataDeleteOptions.Return` 返回删除前的值。映射实体必须包含主键，复合主键必须包含所有分量；请求返回值时不支持修改主键，包括触发器造成的主键变化。所有参与表必须使用 InnoDB，事务必须启用，连接身份须拥有表元数据可见性及 `CREATE TEMPORARY TABLES` 权限。不支持的主键、事务抑制、视图及非事务表会被拒绝。

返回行对应写入前选定的目标，即使更新后的值已不再满足原条件。新值在更新后读取，包含触发器造成的变化。结果遵循[通用返回值契约](../../README.zh-Hans.md#usage-returning)，受影响行数保留 MySqlConnector 配置的匹配行数/实际修改行数行为。此模拟能力不为新增、增改提供通用返回投影。

即使操作失败或取消，驱动仍会尝试释放读取器和命令，并删除临时表。多个故障通过 `AggregateException` 按发生顺序返回，原始操作故障排在清理故障之前。

## 兼容性与测试

宿主需提供 `Zongsoft.Core` 9.0.0 或更高版本，并加载 `Zongsoft.Data` 9.0.0 或更高版本。

`ReturningSafetyTest` 包含触发器场景，测试账号需要创建触发器的权限。启用二进制日志时，还需允许非管理员创建触发器；随附测试配置设置了 `log_bin_trust_function_creators=1`。

数据库行为无法完全移植。请在与生产相同的服务器/提供程序版本上验证标识符大小写、空值和比较规则、日期时间精度、生成值、事务语义与批量导入约束。数据库集成测试需要显式配置可丢弃数据库。`ConnectionSettingsTest` 和 `ConnectionSettingsPropertiesTest` 两个类可离线执行，覆盖原生选项转换、扩展属性集（Properties）和完整设置文本。没有数据库时使用测试筛选器运行这些离线测试。`DeadlockTest`、`ImportLeaseTest` 和 `ReturningLeaseTest` 使用本机回环连接，无需 MySQL 服务。

## 单元测试

按[驱动容器测试](../../README.zh-Hans.md#driver-tests)的步骤，在 [test](test) 目录使用[启动脚本](test/Zongsoft.Data.MySql-pod.start.cmd)和[停止脚本](test/Zongsoft.Data.MySql-pod.stop.cmd)。默认连接本机 `3306` 端口的 `zongsoft` 库。测试容器开启本地导入和触发器创建支持。如已设置 `ZONGSOFT_MYSQL_TEST_CONNECTION_STRING`，测试优先使用该连接。

## 延伸阅读

- [Zongsoft.Data 使用指南](../../README.zh-Hans.md)
- [驱动实现规则](../../AGENTS.md)
- [数据引擎实现技能](../../SKILL.md)
- [MySQL 提供程序文档](https://mysqlconnector.net/)

## 插件化接入

优先通过宿主组合本能力；包引用用于编译，而插件加载还需要部署清单和运行产物。完整流程见[插件化入门](../../../Zongsoft.Plugins/README.zh-Hans.md)。

清单将驱动加入 `/Workbench/Data/Drivers` 及连接设置注册表。配置前文的准确驱动键、部署应用映射，再从宿主获取 IDataAccessor。创建或迁移数据库仍是应用的显式操作。

| 运行产物 | 源码依据 |
| --- | --- |
| `Zongsoft.Data.MySql` | [Zongsoft.Data.MySql.plugin](src/Zongsoft.Data.MySql.plugin) |
| 文件复制及依赖 | [Zongsoft.Data.MySql.deploy](src/Zongsoft.Data.MySql.deploy) |

在已有宿主的 `.deploy` 中加入以下片段（保留宿主原有 Main 等基础清单，不要用片段覆盖整份文件）：

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data mysql]
nuget:Zongsoft.Data.MySql
```

按入门指南在测试部署目录执行 `dotnet deploy`，指定匹配宿主的 `framework`、`platform`、`architecture`，并按需指定 `site`。实际部署应固定兼容版本；片段没有列出的数据库、缓存、商业运行时等应用依赖仍需另外准备。

清单列出的附属产物包括：`Zongsoft.Data.MySql.plugin`。同时保留程序集、依赖与附属资源目录。部署后重启宿主，先检查插件加载与服务/驱动注册，再验证前文的使用流程；不要把“文件已复制”当作“功能已启用”。
