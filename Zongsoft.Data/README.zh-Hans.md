# Zongsoft.Data 数据引擎

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

<a name="abstract"></a>
## 概述

[Zongsoft.Data](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data) 是一个类 [GraphQL](https://graphql.cn/) 风格的 **ORM**(**O**bject/**R**elational **M**apping) 数据访问框架。

它的核心思路很简单：用声明式写法描述要访问的数据形状和实体关系，由数据引擎生成 SQL。这样，大多数查询、写入和导航访问都不需要手写 SQL 或类 SQL 字符串。

本页的实例映射 API 适用于开发版 `Zongsoft.Data` 8.5.0 和 `Zongsoft.Core` 8.10.0。宿主和插件应使用配套的程序集，直接使用映射的代码需要重新编译。

`Zongsoft.Data` 8.4.0 需要 `Zongsoft.Core` 8.9.0 或更高版本及配套的数据库驱动。宿主加载的 Core 程序集须提供 `IDataExecuteOptions.Strict`，且事务的 `CommitAsync` 和 `RollbackAsync` 须返回 `Task`。调用这些方法的应用和插件应使用配套的 Core 重新编译。

与 Data 8.4.0 配套的驱动版本如下。按实际使用的数据库选用驱动。宿主与插件应加载同一份 Core 和 Data，混用旧程序集可能在批量写入或提交时触发类型加载或方法缺失错误。

| 驱动包 | 版本 | 驱动包 | 版本 |
| --- | --- | --- | --- |
| `Zongsoft.Data.SQLite` | 4.3.0 | `Zongsoft.Data.DuckDB` | 1.3.0 |
| `Zongsoft.Data.MySql` | 8.3.0 | `Zongsoft.Data.MsSql` | 8.3.0 |
| `Zongsoft.Data.PostgreSql` | 2.3.0 | `Zongsoft.Data.ClickHouse` | 3.3.0 |
| `Zongsoft.Data.Influx` | 1.3.0 | `Zongsoft.Data.TDengine` | 3.3.0 |

<a name="feature"></a>
## 特性

- 支持严格的 POCO 对象，不依赖特性或注解；
- 支持读写分离；
- 支持继承表的数据操作；
- 支持按业务模块隔离映射，并提供扩展机制；
- 无需手写 SQL，即可完成导航、过滤、分页、分组和聚合；
- 符合面向对象开发习惯，容易理解和上手；
- 兼顾性能、可维护性和易用性；
- 依赖很少，通常只需要 ADO.NET 和对应的原生 ADO.NET 驱动。

<a name="driver"></a>
## 驱动

| **驱动程序** | **项目路径** | **状态** |
| --- | --- | :---: |
MySQL | [/drivers/mysql](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/mysql) | _**A**vailable_ |
SQL Server | [/drivers/mssql](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/mssql) | _**A**vailable_ |
PostgreSQL | [/drivers/postgres](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/postgres) | _**A**vailable_ |
SQLite | [/drivers/sqlite](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/sqlite) | _**A**vailable_ |
DuckDB | [/drivers/duckdb](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/duckdb) | _**A**vailable_ |
ClickHouse | [/drivers/clickhouse](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/clickhouse) | [分析查询和分页](drivers/clickhouse/README.zh-Hans.md#报表查询)，写入能力受限 |
InfluxDB | [/drivers/influx](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/influx) | 尚未完整实现 |
TDengine | [/drivers/tdengine](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/tdengine) | _**A**vailable_ |

> 💡 提示：如果需要未列出的驱动或商业技术支持，请联系我们（[zongsoft@qq.com](mailto:zongsoft@qq.com)）。

### 执行器扩展

驱动通过 `IDataDriver.Executor` 提供执行器。继承 `DataDriverBase` 的驱动默认使用 `DataExecutor.Instance`，可重写 `CreateExecutor()` 返回自定义 `DataExecutor` 派生类，并重写对应的 `CreateUpdateExecutor()`、`CreateDeleteExecutor()` 等工厂方法。直接实现 `IDataDriver` 的驱动也必须提供 `Executor`。

`DataProvider.Executor` 支持整体替换或装饰；默认执行器按每次操作的实际数据源选择驱动。专用执行器的布尔返回值表示是否继续执行从属语句，返回 `false` 不触发回退。执行器实例会被并发复用，不应保存单次操作的可变状态。

### 特性扩展

特性契约及默认实现位于 `Zongsoft.Data.Features`。`IReturningFeature` 按新增、更新、增改、删除及新旧值种类提供返回值能力和执行行为；`IMultitableFeature` 通过 `CanUpdate`、`CanDelete` 声明多表操作能力。

在驱动或数据源初始化时，按接口类型注册特性：

```csharp
using Zongsoft.Data.Features;

driver.Features.Set<IReturningFeature>(ReturningFeature.Instance);
driver.Features.Set<IMultitableFeature>(new MultitableFeature(deletable: true, updatable: true));

var returning = source.Features.Get<IReturningFeature>();
var canDeleteMultiple = source.Features.Get<IMultitableFeature>()?.CanDelete ?? false;
```

示例中的 `driver`、`source` 分别为已创建的 `IDataDriver`、`IDataSource`。只能注册驱动实际实现的能力。`ReturningFeature` 使用驱动的原生 SQL 返回投影，默认支持新增的新值、更新和增改的新旧值，以及删除的旧值。SQLite、DuckDB 使用 `new ReturningFeature(older: false)`；MySQL 的实现仅支持更新和删除。新增及增改的内建序号回填同样按相应操作的返回能力决定处理方式。自定义执行行为可继承 `ReturningFeature` 并重写 `OnExecuteAsync`，或实现 `IReturningFeature`。必须等待回调完成，普通写入回调至多调用一次；特性创建的读取器应在等待结果填充回调后释放。布尔返回值控制从属语句执行，`false` 不请求回退。

`Get<TFeature>()` 按注册的精确类型查找，本地未注册时查询父集合。数据源注册覆盖对应驱动的实例；`Set<TFeature>(null)` 移除本地覆盖。实例可能被并发共享，不应保存单次操作状态。集合应在操作开始前配置，且不负责释放特性实例。

提交前检查由驱动负责。`DataSession` 只使用驱动登记的 `IValidator<DbTransaction>`。数据源使用独立的特性集合或登记同类型的实例，都不会替代驱动的检查。

事务行为由 `ITransactionFeature.Suppressed` 声明，默认实现 `TransactionFeature(bool suppressed = false)` 保存不可变属性，`Instance` 是默认不抑制事务的共享实例。注册 `new TransactionFeature(suppressed: true)` 可禁用事务；未注册或 `Suppressed` 为 `false` 时保持默认事务行为。数据源可通过注册默认实例覆盖父集合中的事务抑制声明。

`IConnectionSharingFeature.CanShare(IDataSource)` 控制环境事务外的多个读取器能否共用连接。默认不共享。环境事务内始终使用同一连接，按需缓冲剩余结果。

`FeatureCollection` 的 `Count` 和枚举只包含本地注册；枚举项为契约类型与实例的键值对。注册、替换和移除统一使用 `Set<TFeature>`。

### 语句执行特性

语句通过 `IStatementBase.Features` 声明特性，继承 `StatementBase` 即可获得独立集合。执行特性实现 `IStatementExecutionFeature`，包含 `OnExecutingAsync` 与 `OnExecutedAsync`。构建器应在输出语句前完成特性注册，以及需要参与本单元检查的语句树组装。运行期间追加的从属语句由默认执行器在执行前作为独立单元应用特性；已经在当前单元中准备的语句不重复调用。自定义执行器通过协调入口执行动态语句时遵循相同规则。

多个特性使用组合实例保存；扩展已有语句时保留其原有特性：

```csharp
var existing = statement.Features.Get<IStatementExecutionFeature>();
statement.Features.Set<IStatementExecutionFeature>(existing == null ? feature :
	new StatementExecutionFeature(existing, feature));
```

其中 `statement` 是待执行语句，`feature` 是新增的执行特性。集合按契约类型注册，连续调用 `Set<IStatementExecutionFeature>` 会替换此前的实例。

一个普通语句及其计划中的从属语句组成一个执行单元；构建器也可输出 `new StatementGroup(statements)`，将多条语句组成同一单元。所有执行前回调完成后才开始执行该单元，成功回调逆序执行。同一注册实例在单元内只调用一次，接收声明它的语句列表；该列表不表示每条语句实际执行过，从属执行条件保持由执行器决定。删除构建器输出语句组，因此所有引用检查都先于第一条删除。分组也可用于从属语句，保留关联参数绑定、关联更新的目标键条件和查询导航装配。

`OnExecutedAsync` 只表示单元内执行器成功返回，不表示事务提交或延迟查询枚举结束。失败、取消及回调异常会停止后续处理；此回调不能用于保证资源释放。特性实例可能被并发共享，不得保存单次操作的可变状态。回调及执行器须等待自己调度的工作完成；后台任务应建立独立的数据访问操作。

通过数据访问接口、默认 `DataExecutor` 或 `DataMutateExecutor<TStatement>` 的公开入口执行时自动应用这些特性。手工调用自定义执行器时，使用 `DataExecutorUtility.ExecuteAsync(context, statement, executor, cancellation)` 保证应用特性。自定义执行器收到实际语句，分组本身不生成 SQL、不建立事务。直接实现 `IStatementBase` 的扩展需提供 `Features`；直接消费删除构建结果的扩展需处理 `StatementGroup`。

<a name="plugin-quickstart"></a>
## 真实插件用例：Discussions

[Discussions](../../discussions/README.zh-Hans.md) 是使用数据引擎的论坛模块。将其与引擎及数据库驱动一起部署，应用服务通过公共 `IDataAccess` 和 `IDataService<T>` 契约访问数据。

### 1. 部署模块、引擎与驱动

将以下包加入现有宿主部署清单，并保留 Main、Web/Terminal、安全等依赖。完整过程见[插件装配说明](../Zongsoft.Plugins/README.zh-Hans.md)。

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data mysql]
nuget:Zongsoft.Data.MySql

[plugins zongsoft discussions]
nuget:Zongsoft.Discussions
```

### 2. 准备真实数据与配置

按照 [Discussions 数据库说明](../../discussions/database/Zongsoft.Discussions.md)及[模块部署清单](../../discussions/src/Zongsoft.Discussions.deploy)准备数据库，完整部署映射、插件及其中的校验器和过滤器。在 `/Data/ConnectionSettings` 中配置命名为 `Discussions` 的连接，并参考[模块选项](../../discussions/src/Zongsoft.Discussions.option)配置站点和文件存储。映射描述已有结构，加载映射不会初始化数据库。

### 3. 通过服务访问数据

从已配置的宿主解析模块服务，并等待其数据操作。查询使用 `await foreach` 消费，异步方法传入取消令牌，并保留站点和身份限制。通过 `IDataAccessProvider.GetAccessor("Discussions")` 取得的访问器由提供者管理，不在每个请求结束时自行释放。

使用模块之前先初始化数据库、站点、用户及身份配置；加载映射文件不会创建表。模块配置和使用方式见 [Discussions 文档](../../discussions/README.zh-Hans.md)。

<a name="schema"></a>
## 查询条件表达式

Data 8.5.0（开发版）接受 [Core 条件表达式](../Zongsoft.Core/README.zh-Hans.md) 绑定得到的 `ICondition`。可使用 `Amount - Refund >= 100M`、`Details EXISTS (Quantity > 0)`、`CAST(Code AS Int32) = 12`、`CAST(#COUNT(Details.*) AS Int32) > 1` 和 `#SUM(Details.Amount WHERE Canceled = false) >= 100M`。普通函数和类型转换的可用性取决于目标驱动。

查询和更新中，`!Enabled` 表示逻辑非，`~Flags` 表示按位取反。例如 `(~Flags & 7) = 3` 可匹配 `Flags = 4` 的记录。配套的开发版驱动为 MsSql 8.4.0、ClickHouse 3.4.0、Influx 1.4.0 和 TDengine 3.4.0。Influx 驱动不支持按位取反。TDengine 的 `~` 和 `^` 要求服务端 3.4.5.0 或更高版本。TDengine 仅支持谓词上的 `NOT`，布尔字段可直接与 `false` 比较。

在 `WHERE`、`HAVING` 和更新赋值中，`&` 和 `|` 对布尔值执行逻辑运算，对整数执行按位运算。字段映射、常量和 `CAST` 的结果参与类型判断。布尔值和整数混用会引发 `DataException`。例如 `Enabled & Approved = false` 比较两个布尔字段的运算结果，`Flags & 7 = 3` 检查整数的低三位。字符串拼接仅使用 `+`。

普通筛选中的聚合使用独立子查询，支持本实体字段和一层关联字段。关联子查询应用关联键及映射约束。聚合所需的范围限制应写在聚合自身的 `WHERE` 中。`#COUNT(*)` 统计当前实体的全部行，`#COUNT(* WHERE Enabled = true)` 只统计满足条件的行。`#COUNT(Details.*)` 统计每条主记录的关联行数，`#COUNT(Details.* WHERE Canceled = false)` 只统计未取消的明细。明细中的空字段不影响行数。行计数忽略 `DISTINCT`，按字段去重可用 `#COUNT(DISTINCT Details.ProductId)`。分组筛选要求存在分组键。`HAVING` 中的 `#COUNT(*)` 统计当前组的行数，带字段的聚合限当前实体字段，所有聚合均不接受独立过滤条件。

使用 `await accessor.CountAsync<Sale>("Details.*", criteria)` 统计符合条件的销售记录所匹配的明细总行数。使用 `Grouping.Group("StoreId").Count("Details.*")` 按门店统计，默认列名为 `DetailsCount`。可用 `Count("Details.*", "Lines")` 指定别名。每次匹配都计数，明细字段为空也计入。没有匹配明细时返回零。多个导航同时计数不会重复计算主表行数和金额。

关联行计数只接受一层具有有效关联键的直接导航，支持单值、可选和一对多关联。主查询条件筛选主记录，关联键和映射约束决定匹配的明细。空主表在无分组键时返回零，有分组键时不返回分组。

用 `DataAggregate.Sum("Details.Amount")` 或 `Grouping.Group("StoreId").Average("Details.Price")` 聚合一层直接集合导航的字段。默认列名分别为 `DetailsAmountSum`、`DetailsPriceAverage`。`Count("Details.Price")` 只计非空价格，`Count("Details.Price", true)` 统计不同的非空价格。平均值和去重都以整个业务分组为范围。SQL Server 对整数字段求平均值时保留小数部分。无匹配或全为空时，计数为零，求和、平均值和极值为空。主表的 `Details EXISTS (...)` 只筛选主记录，聚合仍统计这些记录的全部符合映射约束的明细。

分页查询使用 `SELECT DISTINCT` 时，总数按所有返回列的不同组合计算，包含空值。仅对某个字段使用 `Count("Details.Price", true)` 时，去重只影响该字段的计数。

统计函数取决于数据库方言。当前 SQLite 驱动不提供中位数、标准差和方差。MySQL、SQL Server 不提供普通中位数聚合。PostgreSQL、TDengine 的中位数采用原生百分位数函数，不接受去重。驱动无法表达的统计函数会抛出 `NotSupportedException`。

## 数据模式

数据模式(**S**chema)是一种 DSL(**D**omain **S**pecific **L**anguage)，用来描述查询或写入 _(**D**elete/**I**nsert/**U**pdate/**U**psert)_ 时要处理哪些字段。它的写法类似 [GraphQL](https://graphql.cn/)，但不需要预先定义服务端 GraphQL 类型。它可用于选择字段、包含导航属性、控制级联范围等。

数据访问方法中的 `schema` 参数就是数据模式文本。

<a name="schema-syntax"></a>
### 语法定义

```
schema ::=
{
    * |
    ! |
    exclusion |
    inclusion
} [,...n]

identifier ::= [_A-Za-z][_A-Za-z0-9]*
number ::= [0-9]+

path ::= identifier {"." identifier}
exclusion ::= "!" path
inclusion ::= path [limit] [sorting] ["{" schema [,...n] "}"] | path ".*"

limit ::= ":"(number | "*")

sorting ::=
"("
    {
        ["~"|"-"|"+"]identifier
    } [,...n]
")"
```

💡 下文 `Department.Manager` / `Secret` 语法示例来自真实的 [SchemaParserTest](test/SchemaParserTest.cs) 夹具及 [Core SchemaTest](../Zongsoft.Core/test/unit/Data/SchemaTest.cs)，用于测试解析，不表示 Discussions 包含组织管理模块。

<a name="schema-overview"></a>
#### 说明

- 星号(`*`)：表示包含所有简单属性，不包含导航属性；如果要包含导航属性，必须显式指定。
- 叹号(`!`)：表示排除。单独的 `!` 表示清除当前层级的全部成员；`!名称` 表示排除指定名称的属性。
- 句点(`.`)用于连接嵌套成员名。`Department.Manager.Name` 等价于 `Department{Manager{Name}}`，点路径可以与花括号混用，句点两侧允许空白。
- 以映射导航属性作为终止成员时，自动包含该导航的简单属性，因此 `Department`、`Department.*` 和 `Department{*}` 会生成相同的成员树。`.*` 只能位于路径末尾，之后不能再接路径段。
- `!Department.Manager.Secret` 这类点路径排除会逐段验证成员，仅移除目标成员。`!Department` 会移除整个导航成员，等价于 `Department{!}`。`!*` 和 `!路径.*` 都是非法格式。
- 标识符由字母、数字和下划线组成，不能以数字开头，不区分大小写。
- 多个成员之间使用逗号(`,`)分隔；子模式 _（大括号内的部分）_ 沿用相同的语法，因此可以任意层级嵌套。解析器会忽略连续逗号产生的空段以及首尾逗号。
- 标识符内部不能含有空白字符；但成员之间、星号之后、标识符与子模式/排序/限量符号之间可以包含空白字符，例如 `Users {*}`、`Users :20`、`* , Users`。
- 限量数字内部以及冒号(`:`)之后不允许空白；排序括号内、字段内部不允许空白，但排序字段之间 _（逗号之后）_ 允许空白。
- 限量或排序会终止点路径。例如 `Departments:10(~Name)` 会包含该导航的简单属性，而 `Departments:10.Manager` 和 `Departments:10(~Name).Manager` 都是非法格式。

<a name="schema-paging"></a>
#### 限量与排序

限量写在成员名之后、以冒号(`:`)开头，表示一对多成员最多加载的记录数：

| 写法 | 含义 |
| --- | --- |
| 缺省 | 不限 _（默认值）_ |
| `:N` | `N > 0` 时最多加载 `N` 条 |
| `:0` | 不限 |
| `:*` | 不限 |

解析后的限量是一个整数，任何小于或等于零的值都表示不限；规范化模式文本会省略不限的限量。模式表达式的冒号后只接受无符号数字或 `*`。

排序写在可选限量之后、以一对圆括号包裹；排序字段之间使用逗号分隔。`~` 或 `-` 前缀表示倒序，`+` 前缀或无前缀表示正序：

```
Users:20(-IsModerator,+UserId){*}
```

每个排序字段都可以单独使用前缀，`+CreatedTime` 与 `CreatedTime` 完全等价。同一字段重复声明时，以最后一次声明的方向和位置为准。

<a name="schema-sample"></a>
### 示例说明

- 表示所有简单属性，但排除 `CreatorId` 和 `CreatedTime`。

	> ```graphql
	> *, !CreatorId, !CreatedTime
	> ```

- 表示所有简单属性，并包含 `Creator` 导航属性的所有简单属性。

	> ```graphql
	> *, Creator{*}
	> ```

	以下写法等价：
	> ```graphql
	> *, Creator
	> *, Creator.*
	> *, Creator{*}
	> ```

- 表示所有简单属性，并且只加载 `Creator` 导航属性的 `Name` 和 `Nickname`。

	> ```graphql
	> *, Creator{Name,Nickname}
	> ```

- 表示所有简单属性，并包含 `Users` 集合导航属性 _（一对多）_，该集合不排序也不限量。

	> ```graphql
	> *, Users{*}
	> ```

- 表示所有简单属性，并包含 `Users` 集合导航属性 _（一对多）_，该集合最多加载 1 条。

	> ```graphql
	> *, Users:1{*}
	> ```

- 表示所有简单属性，并包含 `Users` 集合导航属性 _（一对多）_，该集合最多加载 20 条。

	> ```graphql
	> *, Users:20{*}
	> ```

- 表示所有简单属性，并包含 `Users` 集合导航属性 _（一对多）_，该集合显式不限量。

	> ```graphql
	> *, Users:*{*}
	> ```

- 表示所有简单属性，并包含 `Users` 集合导航属性 _（一对多）_；该集合先按 `IsModerator` 倒序、`UserId` 正序排序，再最多加载 20 条。

	> ```graphql
	> *, Users:20(-IsModerator,+UserId){*}
	> ```

-----

💡 嵌套花括号可以改写为点路径，也可以与点路径混用。以下表达式会生成相同的成员树：

```graphql
*, User,
Department.*,
Department.Manager.Name,
Department.Manager.Gender,
Department.Manager.FullName,
!Department.Manager.Secret
```

```graphql
*, User{*}, Department{*, Manager{Name,Gender,FullName,!Secret}}
```

<a name="schema-computed"></a>
### 计算成员

如果 schema 中显式声明的成员没有映射，但对应模型中定义了同名的公共实例属性或字段，仍可将它作为计算成员使用。计算成员会参与返回的模型形状，但不会生成数据库字段；既不存在于映射、也不存在于模型中的名称是非法成员。通配符 `*` 只包含映射的简单属性，不会自动加入计算成员。

💡 提示：计算属性依赖的映射字段必须显式包含在 schema 中。


<a name="mapping"></a>
## 映射文件

数据映射文件是扩展名为 `.mapping` 的 XML 文件，用来定义实体、表、字段、主键和导航关系等元数据。**不要**把大型应用的所有元数据都写在一个映射文件里；应按业务模块分别定义映射文件，以保持模块隔离。

我们提供 [Zongsoft.Data.xsd](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Data/Zongsoft.Data.xsd) 这个 XML Schema 文件，用于给手写映射文件提供智能提示和校验。

根节点 `schema.name` 指定映射名称，省略或空白表示默认映射。`container.name` 指定实体和命令的命名空间。例如，根名称为 `Retail.Orders`、容器名为 `Shop` 时，实体 `Order` 的限定名是 `Shop.Order`。名称去除首尾空白后忽略大小写完整匹配。

数据服务按模块名获取访问器。访问器优先使用 `DataAccessOptions.Mapping` 指定的实例，否则先查找与访问器同名的映射，查无此名才使用所属集合的默认映射。选定后，实体、命令、继承和导航都在该实例中查找。操作时用 `accessor.Schema` 解析模式，已解析的模式只能用于同一根实体。

插件宿主汇集已注册的 `Mapping.Loader`，可注入 `IServiceProvider<Mapping>` 按名查找。独立程序可以按目录创建集合。首次查找会装配全部来源，失败后可重试。成功后同一名称返回同一实例。重新读取文件时请创建新集合。

不同映射应分别创建实体属性。`port` 可以指定实体（含命名空间）或 `实体:属性`。冒号后只能指定该实体直接声明的一个属性。连续跳跃时，每一级分别声明自己的 `port`。到达单值属性后不能继续展开。

导航属性的 `Foreign` 指向直接关联的实体，`GetTarget()` 返回沿跳跃关联到达的最终实体。关联锚点的后续字段、模型和字典的导航字段均按最终实体解析。普通查询为单值导航补齐最终实体的主键，分组查询不自动补键。关联约束必须引用对应主表或从表的单值属性，否则整批映射加载失败。

关联锚点相对于当前实体解析。复合关联的每个锚点各自从该实体出发，例如 `Owner.Id` 和 `Id` 可以分别关联不同的外键。锚点之间不能循环依赖。单表更新和关联集合更新不支持跨跳跃关联写入。多表更新和关联删除要求路径上的每一级导航都可写。

```csharp
var loaders = new Mapping.LoaderCollection(new MetadataFileLoader(directory));
var mapping = loaders.GetMapping("Retail.Orders") ?? throw new InvalidOperationException();
var schema = new SchemaParser(mapping).Parse("Shop.Order", "*", typeof(object));
```

示例中的 `directory` 是包含映射文件的目录，`MetadataFileLoader` 位于 `Zongsoft.Data.Metadata.Profiles`。无应用上下文时，静态 `Mapping.Loaders` 为空。局部集合中的名称只能通过该集合获取。

以下为 [Discussions 映射](../../discussions/src/Zongsoft.Discussions.mapping)的局部摘录；部署时使用完整原文件，不能以此片段替代。

```xml
<schema xmlns="http://schemas.zongsoft.com/data">
	<container name="Discussions">
		<entity name="Forum" table="Discussions_Forum">
			<key>
				<member name="SiteId" />
				<member name="ForumId" />
			</key>
			<property name="SiteId" type="uint" nullable="false" />
			<property name="ForumId" type="ushort" nullable="false" sequence="#(SiteId)" />
			<property name="GroupId" type="ushort" nullable="false" />
			<property name="Name" type="nvarchar" length="50" nullable="false" />
			<complexProperty name="Users" port="ForumUser" multiplicity="*" immutable="false">
				<link port="SiteId" />
				<link port="ForumId" />
			</complexProperty>
		</entity>
	</container>
</schema>
```

常用映射元素如下：

- `entity` 定义实体到数据表的映射。`table` 是物理表名（省略时默认使用 `命名空间_实体名`，命名空间为空则使用实体名，也支持 `alias` 作为表名的别名写法）；`inherits` 指向父实体；`driver` 将实体限定到指定数据驱动；`immutable="true"` 表示除新增外不允许变更。
- `property` 定义简单属性到字段的映射。常用属性包括 `type`、`field`、`nullable`、`length`、`precision`、`scale`、`default`、`sequence`、`sortable`、`immutable`。 `nullable` 默认是 `true`，`immutable` 默认是 `false`。设置 `immutable="true"` 后，新增和增改的插入分支可以写入该列，普通更新和增改的更新分支会忽略调用方提供的该列值。
- `sequence="*"` 表示使用数据库内置自增或序列；`sequence="#"` 表示使用 Zongsoft 默认外部序号器；`sequence="#Name"` 表示指定名称的外部序号器；`sequence="#Name@seed/interval"` 可同时指定序号器的种子值与递增量；`sequence="#(ParentId)"` 表示按指定引用属性分组的外部序号器；`sequence="Entity:Property"` 表示引用另一实体属性的序号器。
- `complexProperty` 定义导航属性。`port` 指向目标实体，也可以指向目标实体的导航属性，譬如 `ForumUser:User`。`multiplicity` 支持 `?`（一对零或一，默认）、`!`（一对一）、`*`（一对多）；`link` 定义外键属性与当前实体的关联（`anchor` 指定本体实体侧的锚点，省略时与 `port` 同名）；`constraints` 可添加固定的导航过滤条件（`actor` 省略时按多重性推断：一对多默认为 `Foreign`，其余为 `Principal`）。
- `command` 定义命名 SQL 命令或存储过程，可通过 `ExecuteAsync`、`ExecuteAsync<T>`、`ExecuteScalarAsync` 调用。`type` 支持 `text`（默认）与 `procedure`；`mutability` 用来声明命令对数据的读写特性，它不只是描述性元数据，也是配置读写分离后数据源选择器的路由依据：`none` 选择可读数据源，`delete`、`insert`、`update`、`upsert` 选择可写数据源。选择器不会通过分析 SQL 文本来推断读写特性。加载器对枚举值的解析不区分大小写，但为通过 XSD 校验，建议统一使用小写。

日期使用 `type="date"` 和 `DateOnly`，日内时刻使用 `type="time"` 和 `TimeOnly`。允许空值的属性使用 `DateOnly?` 和 `TimeOnly?`。按 `DbType.Date` 或 `DbType.Time` 读取的值（包括按映射填充的字典项）分别是 `DateOnly` 和 `TimeOnly`。时长使用 `TimeSpan`，精度和范围取决于驱动及列定义。

命名命令省略 `mutability` 时使用可写来源。只读命令应显式指定 `mutability="none"`。带偏移量的日期时间可声明为 `datetimeoffset`，具体存储语义由数据库决定。

普通绑定和严格绑定均优先使用命令声明的参数类型，包括数组和驱动专用类型。仅在未声明类型或类型为 `DataType.Object` 时，才根据非空实参推断。普通绑定按逻辑名匹配，忽略未声明的实参。传入 `new DataExecuteOptions { Strict = true }` 可启用额外的参数校验和类型转换。`IDataExecuteOptions.Strict` 独立于 `Parameters` 中的自定义参数。

严格绑定时，参数名忽略大小写。未知参数、重复名称、方向不匹配或超过声明长度的值都会导致调用失败。省略输入时使用映射声明的 `value`，没有默认值则调用失败。显式传入 `null` 或 `DBNull.Value` 会绑定数据库空值，严格绑定时 `nullable="false"` 的输入参数会拒绝空值。输出参数和返回值按声明顺序保留。传入 `Parameter[]` 时，严格绑定会复用该数组。命令执行、结果枚举和输出参数回填全部结束前，请勿替换数组元素或修改参数。

[Zongsoft.Data.xsd](Zongsoft.Data.xsd) 定义映射 XML 格式。存储过程使用 `type="procedure"`，并将 alias 指向已有过程；输出参数声明对应方向，通过传入的 `Parameter` 对象返回。完整消费查询，或结束枚举并等待枚举器释放后，再读取输出参数。


> **启用映射文件的XML智能提示：**
>
> 将 [Zongsoft.Data.xsd](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Data/Zongsoft.Data.xsd) 和 [Zongsoft.Data.catalog.xml](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Data/Zongsoft.Data.catalog.xml) 文件拷贝到 **V**isual **S**tudio 的 XML Schemas 模板目录中，譬如：
> - **V**isual **S**tudio 2026 _(Enterprise Edition)_ <br />
> 	`C:\Program Files\Microsoft Visual Studio\18\Enterprise\Xml\Schemas`


> 虽然可以用工具生成映射文件，但我们仍建议手写：
> - 数据结构和关系是系统的基础。数据库表是这种关系的物理形式，映射文件则描述上层实体如何对应到底层表。
> - 映射文件应由系统架构师或模块负责人统一维护。`inherits`、`immutable`、`sortable`、`sequence` 以及导航属性等设置，会直接影响应用层代码。


<a name="connection"></a>
## 数据对象与脚本探查

通过 `IDataAccess.Explorer` 浏览访问器当前映射。表和视图返回 `Tablature`，命名命令和存储过程返回 `Procedure`。单项查询接受限定名称，未找到返回 `null`。两类对象允许同名。匿名脚本不参与命名查询或枚举。

`GetTablaturesAsync()` 和 `GetProceduresAsync()` 只读取映射。命令列表包含参数声明，选中命令后再调用 `GetProcedureAsync(name)`，按驱动能力读取首个结果集的模式。表的 `Key` 按映射提供的顺序引用 `Fields` 中的字段。

复合主键按 `<key>` 中 `<member>` 的顺序绑定，成员名称忽略大小写。XML 中每个 `<member>` 都必须指向当前 `<entity>` 内声明的单值属性。成员名为空、指向导航属性或只在其他文件声明时，加载将失败。分文件定义同一实体时，每份文件只声明本地的主键成员。

通过 `entity.SetKey("Store", "Id")` 指定完整主键，再次调用会替换整个主键。调用 `entity.SetKey()` 清除主键。删除属性会将它从主键移除。重新登记同名属性后，如需将它加入主键，请再次声明完整主键。合并同一实体的多个映射定义时，先保留已有主键成员的顺序，再按声明顺序追加新成员。

`Model.GetDescriptor<T>()` 使用类型上的 `[Model(Key = [nameof(Store), nameof(Id)])]` 声明。`service.GetDescriptor()` 优先使用实体映射中生效的主键及其顺序。若服务模型缺少其中任一成员，`HasKey` 为 `false`，`Key` 为空数组。没有映射时沿用类型声明。

命令探查与执行优先使用默认驱动的脚本，其次按脚本登记顺序匹配已配置的驱动。选中的驱动不支持探查时，保留映射中的参数，`Result` 为 `null`。

下例使用已配置的访问器 `accessor` 和取消令牌 `cancellation`。脚本使用所选探查器对应的方言，登记命令后由调用方单独执行。

```csharp
var explorer = accessor.Explorer;
var table = await explorer.GetTablatureAsync("Sales.Posting", cancellation);
var operation = await explorer.GetProcedureAsync("Sales.GetDailyNet", cancellation);

if(explorer.Probers.TryGetValue("SQLite", out var prober))
{
	var script = "SELECT @StoreId AS StoreId";
	var store = new Zongsoft.Data.Exploring.Procedure.Parameter("StoreId", DataType.Int32);
	var probe = await prober.ProbeAsync(DataCommandMutability.None, script, [store], cancellation);
	var command = accessor.Mapping.Commands.Script(prober.Driver, script, probe);
}
```

`DataCommandMutability` 位于 `Zongsoft.Data.Metadata`。`None` 声明只读，`null` 表示未知。`Procedure.Mutability` 保留调用方或映射的声明。`Script(driver, script, procedure)` 在变化性未知时抛出 `ArgumentException`。确认读写特性后，也可调用 `Script(driver, mutability, script, procedure.Parameters)`。

`Probers` 为每个已配置驱动提供一个探查器。请完整声明动态脚本的参数，按驱动要求设置名称、别名和顺序。探查只使用声明和驱动提供的元数据，不执行脚本。类型无法推断时使用 `DataType.Object`。参数的 `Alias` 用于绑定占位符，调用方按逻辑名称传值。命名命令须完整声明参数及驱动要求的别名。动态探查可为参数补充物理名称。动态探查优先保留显式声明。驱动可以为 `DataType.Object` 补充类型，并在类型相容时补齐未指定的长度、精度、标度和可空性。显式的 `0` 和 `false` 会保留。命名命令的参数以映射为准，探查只补充结果字段。参数声明支持 `precision`、`scale` 和 `nullable`。代码中省略默认值与显式设置 `Procedure.Parameter.DefaultValue = null` 有不同含义，后者转换成命令参数的 `DBNull.Value`。

`Result` 为 `null` 表示未知，空集合表示确认没有表格结果。零行查询仍可返回字段。列名必须非空且忽略大小写后唯一，冲突时请在查询中指定别名。探查失败时应保留编辑中的脚本，避免将旧字段当成新脚本的结果。

SQL Server、SQLite 和 DuckDB 可以提供参数和字段元数据。PostgreSQL 使用调用方的参数声明探查字段。[MySQL](drivers/mysql/README.zh-Hans.md#脚本探查)、ClickHouse、TDengine 和 InfluxDB 保留参数声明和变化性，`Result` 为 `null`。具体限制见[各驱动说明](#驱动)。

## 命令拦截器

用 `accessor.Interceptors.Add(new QueryInspector())` 观察某个访问器执行的命令。全局登记使用 `DataEnvironment.Interceptors.Add(...)` 或插件挂载点 `/Workbench/Data/Interceptors`。访问器可能由多个请求共享。移除时传入登记过的实例，已开始的命令继续使用原有顺序。

数据引擎管理命令、读取器、连接和事务。请在回调内读取所需信息。需要在回调结束后使用时，请保留字段描述或已脱敏的日志内容。

下面的拦截器检查交给驱动的命令文本、参数名和查询返回的列。实际输入值可从 `parameter.Value` 取得。命令文本和参数值可能含敏感信息，写入日志前请按需脱敏。

```csharp
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

using Zongsoft.Data;

sealed class QueryInspector : IDataInterceptor
{
	public ValueTask OnExecutingAsync(DataInterceptionContext context, CancellationToken cancellation)
	{
		context.OnReady(ready =>
		{
			var command = ready.Command;
			System.Diagnostics.Debug.WriteLine(command.CommandText);

			foreach(DbParameter parameter in command.Parameters)
				System.Diagnostics.Debug.WriteLine(parameter.ParameterName);
		});

		return default;
	}

	public async ValueTask OnFetchingAsync(DataInterceptionContext context, CancellationToken cancellation)
	{
		var fields = await context.Reader.GetFieldsAsync(cancellation);

		foreach(var field in fields)
			System.Diagnostics.Debug.WriteLine(field.Name);
	}
}
```

引入 `Zongsoft.Data` 后，可在 `OnFetchingAsync` 中调用 `reader.GetFieldsAsync(cancellation)` 获取当前结果集的字段。该扩展保留列顺序和重名列，不移动或关闭读取器，也不回写 `Procedure.Result`。请为无名列指定别名。会话读取器自动使用驱动的列转换方法。请等待架构查询结束后再读取数据、切换结果集或关闭读取器。也可调用 `reader.GetFieldsAsync(converter, cancellation)` 指定转换方法，使用 `column.ToField(type)` 指定类型或返回 `null` 采用通用转换。

- `OnExecutingAsync` 在绑定后按登记顺序运行，全局先于访问器，同一实例只调用一次。需要调整命令时在此完成，并保持读写性质和结果结构。只能在 `OnExecutingAsync` 中通过 `OnReady` 登记同步回调。回调按登记顺序检查最终命令，请勿再修改它。
- `OnFetchingAsync` 在业务结果集首行之前运行，零行查询也能检查列。读完或提前结束枚举时逆序调用 `OnFetchedAsync`。同一事务中的嵌套查询可能使当前结果集转入内存缓冲，后续拦截器仍可读取原有列信息。请勿移动或关闭读取器。标量、普通增删改和内部分页计数不触发业务结果集回调。
- 读取器关闭、输出参数回填后逆序调用 `OnExecutedAsync`。延迟查询在枚举时执行，提前退出请释放枚举器。标量值从相应的 `Context` 获取。命令成功仍需等待所属事务提交。
- 前置回调失败会中断后续执行。执行、读取或回填失败时，已成功进入的拦截器逆序收到 `OnErrorAsync`。逆序通知中的异常会保留，其余拦截器继续执行。多个故障合并抛出。成功终结通知抛错不会再次触发错误通知。
- `Statistics` 提供受影响行数、已读行数、是否读到末尾和耗时。未知行数为空。通过 `DataSession.Build` 直接读取多个结果集时，`RecordsRead` 累计已读行数，`IsExhausted` 表示当前结果集是否读完。异步读行、切换结果集、读取字段或获取架构失败时，关闭读取器会触发 `OnErrorAsync`。`Duration.Elapsed` 为 `Execution` 与 `Fetching` 之和，不包含业务层处理每一行的等待时间。拦截范围限于会话创建的命令，驱动直接进行的原生批量导入等操作不在此范围内。

## 连接配置

连接设置（`ConnectionSettings`）遵循 [Core 设置契约](../Zongsoft.Core/docs/settings.zh-Hans.md)。`Value` 包含显式驱动参数和 `CircuitBreaker.Duration` 等扩展属性。数据库驱动通过 `GetOptions()` 生成提供程序选项；调用提供程序时传递原生选项或其连接字符串，完整框架设置文本（`Value`）用于保存和重建。

数据库连接设置驱动初始化时，以驱动名注册 ADO.NET 工厂。代码可通过 `DbProviderFactories.GetFactory(settings.Driver.Name)` 取得工厂，具体可用操作取决于底层提供程序。使用 `DatabaseConfigurationProvider` 读取配置表还需要同步查询和可引用标识符的命令构建器。

指定来源时，可调用 `DataAccessProvider.Instance.TryGetAccessor(name, out var accessor)`。名称匹配不区分大小写，包含以 `名称#` 开头的同组来源。未找到时返回 `false`，配置无效时抛出异常。`GetAccessor` 仍允许回退到默认连接。共享访问器由提供程序管理，配置改变后请重新获取。若需要独立的使用期，传入非空连接设置并使用 `await using var accessor = DataAccessProvider.Instance.Create(name, options);`。

环境事务固定首次选中的可写数据源。后续操作须能复用该来源和驱动。清空或复制 `TransactionContext.Parameters` 不会重置会话或将其转给其他事务。独立访问器或不兼容的操作会在执行前抛出 `DataException`。

未指定访问器名称时使用默认连接组名。请求模块名时，即使连接回退到默认组也保留模块名。只有 `Orders#A` 和 `Orders#B` 时也能选择 `Orders` 组，读写由 `Mode` 决定。分库时可用 `TryGetAccessor(name, out var accessor, mapping)` 指定映射并严格匹配连接组。共享访问器按逻辑名和映射实例区分。

连接名称由 [DataAccessProviderBase](../Zongsoft.Core/src/Data/DataAccessProviderBase.cs) 解析。Discussions 请求自身模块名，应显式配置同名连接，避免意外回退到其他模块的默认连接。

以下沿用真实模块的配置结构，`REPLACE_WITH_*` 是部署时必须提供的环境值，不代表随包提供的账号或数据库。

```xml
<options>
	<option path="/Data">
		<connectionSettings>
			<connectionSetting connectionSetting.name="Discussions" driver="MySql"
				value="Server=REPLACE_WITH_HOST;Database=REPLACE_WITH_DATABASE;UserName=REPLACE_WITH_USER;Password=REPLACE_WITH_PASSWORD" />
		</connectionSettings>
	</option>
</options>
```

读写分离使用 `访问器名#数据源名`。`DataAccessMode` 的 `Read`、`Write` 和 `All` 表示路由职责。`Read` 接受 `r`、`read`、`readonly`，`Write` 接受 `w`、`write`，`All` 接受 `*`、`all`、`both`、`read+write`、`write+read`。事务内的读取也走可写来源。参阅 [DataSourceSelector](src/Common/DataSourceSelector.cs) 与 [MySQL 驱动](drivers/mysql/README.zh-Hans.md)。

<a name="usage"></a>
## 使用

所有数据操作都通过[核心库](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Core)中的 [`Zongsoft.Data.IDataAccess`](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Core/src/Data/IDataAccess.cs) 接口完成，支持下列操作：

- 计数操作： `ValueTask<int> CountAsync(...)` 
- 聚合操作： `ValueTask<TValue?> AggregateAsync(...)`
- 存在操作： `ValueTask<bool> ExistsAsync(...)` 
- 执行操作： `IAsyncEnumerable<T> ExecuteAsync<T>(...)` `ValueTask<object> ExecuteScalarAsync(...)` 
- 导入操作： `ValueTask<int> ImportAsync(...)`
- 删除操作： `ValueTask<int> DeleteAsync(...)` 
- 新增操作： `ValueTask<int> InsertAsync(...)` `ValueTask<int> InsertManyAsync(...)` 
- 更新操作： `ValueTask<int> UpdateAsync(...)`
- 新增更新： `ValueTask<int> UpsertAsync(...)` `ValueTask<int> UpsertManyAsync(...)` 
- 查询操作： `IAsyncEnumerable<T> SelectAsync<T>(...)` 

💡 示例基于 [Discussions 模型](../../discussions/src/Models/Thread.cs)与[映射](../../discussions/src/Zongsoft.Discussions.mapping)，展示当前异步 API 的局部用法。示例运行在已装配的模块服务中，导入 Zongsoft.Collections 以使用可等待的 FirstOrDefault；siteId、userId 是经过校验的身份值。数据库和网络操作使用 await，查询序列使用 await foreach，取消令牌可作为最后一个位置参数传入。

<a name="operand"></a>
### 操作元

操作元(`Operand`)可用于条件(`Condition`)和写入字段的值，主要包括：
- 常量操作元 `ConstantOperand<T>`
- 字段操作元 `FieldOperand`
- 函数操作元 `FunctionOperand`
- 聚合操作元 `AggregateOperand`
- 一元操作元 `UnaryOperand`，包括：
> - `!` 逻辑非
> - `~` 按位取反
> - `-` 算术负号
- 二元操作元 `BinaryOperand`，包括：
> - `+` 加法
> - `-` 减法
> - `*` 乘法
> - `/` 除法
> - `%` 取模
> - `&` 逻辑与或按位与
> - `|` 逻辑或或按位或
> - `^` 异或

#### 示例

[ThreadService.OnGet](../../discussions/src/Services/ThreadService.cs) 在访问检查之后递增持久化阅读量。以下使用异步 API 表达该更新操作：

```csharp
await this.DataAccess.UpdateAsync<Thread>(new
{
	TotalViews = Operand.Field(nameof(Thread.TotalViews)) + 1,
	ViewedTime = DateTime.Now,
}, Condition.Equal(nameof(Thread.ThreadId), thread.ThreadId));
```

`Operand.Field` 引用数据库中的原值，`+ 1` 由数据库执行，而非客户端先读再写。阅读完整服务时需保留周围的授权和历史记录处理。

不依赖数据库的运算优先级用例见 [OperandTest.Test1](../Zongsoft.Core/test/unit/Data/OperandTest.cs)：它构造下列表达式并断言语法树。常量是测试输入，不是订单业务：

```csharp
Operand a = Operand.Constant(1);
Operand b = Operand.Constant(2);
Operand c = Operand.Constant(3);
Operand d = Operand.Constant(4);
Operand e = Operand.Constant(5);

var expression = (a + b) * (c - d) / e;
```

函数和聚合操作数见 [Operand](../Zongsoft.Core/src/Data/Operand.cs)，数据库支持取决于所选驱动。

<a name="condition"></a>
### 条件

`Condition` 表示查询与写入条件，通过 `&` 和 `|` 组合；授权约束必须作用于整个业务 `OR` 分组。

真实的 [ForumService.GetThreads](../../discussions/src/Services/ForumService.cs) 从以下条件开始：

```csharp
var criteria =
	Condition.Equal(nameof(Thread.ForumId), forumId) &
	Condition.Equal(nameof(Thread.Visible), true);
```

该方法会在第一页排除单独加载的顶部主题，然后调用 `SelectAsync<Thread>`；分页细节请阅读完整方法。

查询 DTO 同样采用真实模型：[Thread.cs 中的 ThreadCriteria](../../discussions/src/Models/Thread.cs) 定义可空字段与 `Range<DateTime>?` 时间范围，`Title` 使用 `[Condition(ConditionOperator.Like)]`。[ThreadService](../../discussions/src/Services/ThreadService.cs) 通过 `[DataService(typeof(ThreadCriteria))]` 指定它，不要另建一个字段不同的同名 DTO。解析与转换由 Core 的 [Criteria](../Zongsoft.Core/src/Data/Criteria.cs) 提供。

<a name="usage-query"></a>
### 查询操作

<a name="usage-query-1"></a>
#### 简单查询

- 默认返回全部简单字段，可通过 `schema` 参数显式指定返回哪些字段。
- 查询返回 IAsyncEnumerable<T>；调用时开始准备，await foreach 枚举时读取数据库。取得首条可使用 await query.FirstOrDefault(cancellation)。
- **注意：** 查询默认不分页。面对大结果集时优先流式消费，按需要设置分页，限制物化到内存的记录数。

```csharp
// 查询满足条件的实体集，默认加载全部简单字段（延迟加载）。
var threads = this.DataAccess.SelectAsync<Thread>(
	Condition.Equal("SiteId", siteId) &
	Condition.Equal("Visible", true));

// 查询单个实体，并只加载指定字段。
var forum = await this.DataAccess.SelectAsync<Forum>(
	Condition.Equal("SiteId", siteId) &
	Condition.Equal("ForumId", 100),
	"SiteId,ForumId,Name,Description,CoverPicturePath").FirstOrDefault();
```

<a name="usage-query-exists"></a>
#### 存在与聚合查询

只需要判断记录是否存在时使用 `ExistsAsync`。只需要聚合值时，可使用 `CountAsync`、`SumAsync`、`AverageAsync`、`MaximumAsync`、`MinimumAsync`、`MedianAsync`、`DeviationAsync`、`VarianceAsync` 等扩展方法。

```csharp
var exists = await this.DataAccess.ExistsAsync<Thread>(
	Condition.Equal(nameof(Thread.ThreadId), threadId) &
	Condition.Equal(nameof(Thread.Visible), true));

var totalThreads = await this.DataAccess.CountAsync<Thread>(
	Condition.Equal(nameof(Thread.ForumId), forumId));

var totalViews = await this.DataAccess.SumAsync<Thread, long>(
	nameof(Thread.TotalViews),
	Condition.Equal(nameof(Thread.ForumId), forumId));
```

<a name="usage-query-2"></a>
#### 标量查询

标量查询只返回单个字段的值，可避免读取无用字段，也避免组装完整实体的开销。

**调用说明：**

1. 泛型参数指定为字段类型，或字段可转换到的类型；
1. 通过方法的 `name` 参数显式指定实体名 _（须为映射文件中注册的限定名，即 `容器名.实体名`；容器名为空时可直接使用实体名，下例中的 `Discussions.UserProfile` 即论坛模块映射文件中的限定名）_；
1. 通过方法的 `schema` 参数显式指定一个具体属性名。

```csharp
var email = await this.DataAccess.SelectAsync<string>("Discussions.UserProfile",
	Condition.Equal("UserId", userId),
	"Email" // 只获取 Email 字段，该字段为字符串类型
).FirstOrDefault();

/* 返回标量集(IAsyncEnumerable<uint>) */
var counts = this.DataAccess.SelectAsync<uint>("Discussions.History",
	Condition.Equal("UserId", userId),
	"ViewedCount" // 只获取 ViewedCount 字段
);
```

<a name="usage-query-3"></a>
#### 多字段查询

[ThreadService.SetMostRecentThreadAsync](../../discussions/src/Services/ThreadService.cs) 只加载更新论坛最新主题摘要所需的作者字段。以下示例使用真实的 `UserProfile` 模型：

```csharp
var userId = data.GetValue(p => p.CreatorId, this.Principal.Identity.GetIdentifier<uint>());
var user = await this.DataAccess.SelectAsync<UserProfile>(
	Condition.Equal(nameof(UserProfile.UserId), userId),
	$"{nameof(UserProfile.UserId)}," +
	$"{nameof(UserProfile.Name)}," +
	$"{nameof(UserProfile.Nickname)}," +
	$"{nameof(UserProfile.Avatar)}").FirstOrDefault();
```

`data` 是该方法的 `IDataDictionary<Thread>` 参数；这只是局部用法，不能替代整个方法。标量投影也支持字典与 `ExpandoObject`，参阅 [DictionaryPopulatorProvider](src/Common/DictionaryPopulatorProvider.cs)。导航属性填充需要模型形状的目标，不能指望字典投影返回嵌套导航对象。

<a name="usage-query-4"></a>
#### 分页查询

向 [`SelectAsync`](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Core/src/Data/IDataAccess.cs) 方法传入 `paging` 参数即可进行分页查询，详情请参考 [`Paging`](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Core/src/Data/Paging.cs)。

```csharp
// 第 2 页，每页 25 条。
var paging = Paging.Page(2, 25);

var threads = this.DataAccess.SelectAsync<Thread>(
	Condition.Equal(nameof(Thread.SiteId), siteId) &
	Condition.Equal(nameof(Thread.ForumId), 100),
	paging
);

/*
 * 开始枚举并收到 Paginated 通知后，paging 对象包含分页结果摘要：
 * paging.Count 表示总页数。
 * paging.Total 表示总记录数。
 */
```

<a name="usage-query-5"></a>
#### 排序查询

向 [`SelectAsync`](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Core/src/Data/IDataAccess.cs) 方法传入 `Sorting` 即可进行排序查询，详情请参考 [Sorting](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Core/src/Data/Sorting.cs)。

```csharp
var threads = this.DataAccess.SelectAsync<Thread>(
	Condition.Equal(nameof(Thread.SiteId), siteId) &
	Condition.Equal(nameof(Thread.ForumId), 100),
	Paging.Disabled, /* 此处指定不分页；也可以传入具体的分页设置。 */
	Sorting.Descending("TotalViews"),   // 1.倒序：累计阅读数
	Sorting.Descending("TotalReplies"), // 2.倒序：累计回帖数
	Sorting.Ascending("CreatedTime")    // 3.正序：创建时间
);
```

<a name="usage-query-6"></a>
#### 导航属性

通过 `schema` 参数显式指定导航属性(复合属性)。它支持一对一、一对零或一、一对多关系，也支持多层嵌套。

<a name="usage-query-7"></a>
##### 一对一

```csharp
/*
 * 1) Thread.Post 是关联到 Post 的一对一导航属性，
 *    在映射文件(.mapping)中为 multiplicity="!"，因此生成的 SQL 使用 INNER JOIN。
 *
 * 2) Thread.MostRecentPost 是关联到 Post 的一对零或一导航属性，
 *    在映射文件(.mapping)中为 multiplicity="?"，因此生成的 SQL 使用 LEFT JOIN。
 */
var thread = await this.DataAccess.SelectAsync<Thread>(
	Condition.Equal("ThreadId", 100001),
	"*,Post{*},MostRecentPost{*}"
).FirstOrDefault();
```

<a name="usage-query-8"></a>
##### 一对多

```csharp
/*
 * 1) ForumGroup.Forums 是一对多导航属性，
 *    在映射文件(.mapping)中为 multiplicity="*"，因此它会通过单独的 SQL 查询加载。
 *
 * 2) 一对一和一对多导航属性都支持嵌套。
 * 注意：星号(*)只表示所有简单属性，不包含导航属性；导航属性必须显式指定。
 */
var groups = this.DataAccess.SelectAsync<ForumGroup>(
	Condition.Equal("SiteId", siteId),
	"*,Forums{*, Moderators{*}, MostRecentThread{*, Creator{*}}}"
);
```

<a name="usage-query-9"></a>
##### 导航约束

一对多导航属性经常需要过滤子集合，这类过滤就是导航约束。

> 论坛(`Forum`)与论坛成员(`ForumUser`)是一对多关系，版主是论坛成员的一个子集。这个子集通过映射文件中的 `complexProperty/constraints` 表达。
>
> 在下面的示例中，[Forum](https://github.com/Zongsoft/discussions/blob/main/src/Models/Forum.cs) 实体的 `Users` 导航属性表示全部论坛成员，`Moderators` 导航属性只表示 `IsModerator` 为 `true` 的成员。

```xml
<entity name="Forum" table="Discussions_Forum">
	<key>
		<member name="SiteId" />
		<member name="ForumId" />
	</key>

	<property name="SiteId" type="uint" nullable="false" />
	<property name="ForumId" type="ushort" nullable="false" sequence="#(SiteId)" />
	<property name="GroupId" type="ushort" nullable="false" />
	<property name="Name" type="nvarchar" length="50" nullable="false" />

	<complexProperty name="Users" port="ForumUser" multiplicity="*" immutable="false">
		<link port="SiteId" />
		<link port="ForumId" />
	</complexProperty>

	<complexProperty name="Moderators" port="ForumUser:User" multiplicity="*">
		<link port="SiteId" />
		<link port="ForumId" />

		<!-- 导航属性的约束集 -->
		<constraints>
			<constraint actor="Foreign" name="IsModerator" value="true" />
		</constraints>
	</complexProperty>
</entity>

<entity name="ForumUser" table="Discussions_ForumUser">
	<key>
		<member name="SiteId" />
		<member name="ForumId" />
		<member name="UserId" />
	</key>

	<property name="SiteId" type="uint" nullable="false" />
	<property name="ForumId" type="ushort" nullable="false" />
	<property name="UserId" type="uint" nullable="false" />
	<property name="Permission" type="byte" nullable="false" />
	<property name="IsModerator" type="bool" nullable="false" />

	<complexProperty name="User" port="UserProfile" multiplicity="!">
		<link port="UserId" />
	</complexProperty>
</entity>
```

<a name="usage-query-10"></a>
##### 导航跳板

导航跳板表示：当前导航属性并不直接返回关联实体，而是返回关联实体上的另一个导航属性。以上面 `Forum.Moderators` 为例：

1. 在 `port` 特性中使用冒号语法：冒号左边是关联实体名，右边是要跳转到的目标导航属性。
2. 通过 `constraint` 约束筛选要包含的关联行。

> 说明：版主列表并不需要暴露论坛成员的 `Permission` 字段，直接返回 [`UserProfile`](https://github.com/Zongsoft/discussions/blob/main/src/Models/UserProfile.cs) 会更简洁，也避免调用方再通过 `ForumUser.User` 跳转。因此 `Moderators` 设置为 `port="ForumUser:User"`。
>
> 对照上面的映射片段，可以看到 [Forum](https://github.com/Zongsoft/discussions/blob/main/src/Models/Forum.cs) 类中 `Users` 和 `Moderators` 的属性类型不同。以下成员摘录保留 `Forum.ForumUser` 的嵌套关系，省略构造函数、相等性方法和无关成员：

```csharp
public abstract class Forum
{
	public abstract uint SiteId { get; set; }
	public abstract ushort ForumId { get; set; }
	public abstract ushort GroupId { get; set; }
	public abstract string Name { get; set; }

	public abstract IEnumerable<ForumUser> Users { get; set; }
	public abstract IEnumerable<UserProfile> Moderators { get; set; }

	public struct ForumUser : IEquatable<ForumUser>
	{
		public uint SiteId;
		public ushort ForumId;
		public uint UserId;
		public Permission Permission;
		public bool IsModerator;

		public Forum Forum;
		public UserProfile User;
	}
}
```

```csharp
var forum = await this.DataAccess.SelectAsync<Forum>(
	Condition.Equal("SiteId", siteId) &
	Condition.Equal("ForumId", 100),
	"*, Users{*, User{Name,Email,Avatar}}, Moderators{Name,Email,Avatar}"
).FirstOrDefault();

// moderator 的类型是 UserProfile（导航跳板直接返回 UserProfile，因此只需列出其简单属性）。
foreach(var moderator in forum.Moderators)
{
	Console.Write(moderator.Name);
	Console.Write(moderator.Email);
	Console.Write(moderator.Avatar);
}

// member 的类型是 ForumUser，可通过其 User 导航属性再访问 UserProfile。
foreach(var member in forum.Users)
{
	Console.Write(member.Permission);

	Console.Write(member.User.Name);
	Console.Write(member.User.Email);
	Console.Write(member.User.Avatar);
}
```

<a name="usage-query-11"></a>
#### 分组查询

[Grouping](../Zongsoft.Core/src/Data/Grouping.cs) 描述分组键、聚合函数与结果别名，和行级分页、排序是不同概念。

Discussions 在 [Forum](../../discussions/src/Models/Forum.cs) 上定义论坛统计字段，但没有 `ForumStatistic` 投影类型或分组统计服务。真实流程在 [ThreadService.SetMostRecentThreadAsync](../../discussions/src/Services/ThreadService.cs) 和 [PostService](../../discussions/src/Services/PostService.cs) 中更新统计值。增加聚合查询前应先阅读该流程：持久化计数器与即时聚合的成本、一致性含义不同。

分组能力本身可沿[公共契约](../Zongsoft.Core/src/Data/IDataAccess.cs)中接受 `Grouping` 的 `SelectAsync` 重载及具体[数据库驱动](#driver)阅读。字段必须来自真实映射，结果形状需匹配分组键和别名；这里没有预装的论坛统计命令可供调用。

<a name="usage-query-12"></a>
### 导航条件

导航条件用于按关联实体的字段进行过滤。

```csharp
/*
 * 查询浏览记录：
 * 1) 关联的主题为精华主题(Thread.IsValued=true)；
 * 2) 首次或最后浏览时间位于最近 30 天内。
 */
var histories = this.DataAccess.SelectAsync<History>(
	Condition.Equal("Thread.IsValued", true) & /* 导航条件 */
	(
		Condition.Between("FirstViewedTime", DateTime.Today.AddDays(-30), DateTime.Now) |
		Condition.Between("LastViewedTime", DateTime.Today.AddDays(-30), DateTime.Now)
	)
);

/* 与上面的查询等价，只是改用 Range.Timing 构造时间范围。 */
var histories = this.DataAccess.SelectAsync<History>(
	Condition.Equal("Thread.IsValued", true) & /* 导航条件 */
	(
		Condition.Between("FirstViewedTime", Range.Timing.Last(30, 'D')) |
		Condition.Between("LastViewedTime", Range.Timing.Last(30, 'D'))
	)
);
```


<a name="usage-query-13"></a>
#### 子查询过滤

[ThreadService.GetIsModeratorCriteria](../../discussions/src/Services/ThreadService.cs) 使用真实导航子查询检查版主身份：

```csharp
return Condition.Exists("Forum.Users",
	Condition.Equal(nameof(Forum.ForumUser.UserId), this.Principal.Identity.GetIdentifier<uint>()) &
	Condition.Equal(nameof(Forum.ForumUser.IsModerator), true));
```

`Approve`、`Visible` 等受限方法将该条件与目标主题条件组合。更复杂的 `OR` 表达式可阅读 [ForumService.OnValidateAsync](../../discussions/src/Services/ForumService.cs)：先调用基类校验，再用 `criteria.And(...)` 附加整个可见性表达式。

🚨 不要改写成 `siteCondition & publicCondition | privateCondition`，否则后一分支不再受站点条件限制。借鉴这些片段时必须保留[模块校验器](../../discussions/src/Data/DataValidator.cs)与服务授权。

<a name="usage-query-14"></a>
#### 类型转换

当数据库字段类型无法直接转换为实体属性类型时，需要使用类型转换器。

譬如 `Thread` 表的 `Tags` 字段类型是 `nvarchar`，而 [Thread](https://github.com/Zongsoft/discussions/blob/main/src/Models/Thread.cs) 实体的 `Tags` 属性是字符串数组。读写这个属性时就需要自定义转换。具体实现请参考 [TagsConverter](https://github.com/Zongsoft/discussions/blob/main/src/Models/TagsConverter.cs) 以及 [Thread](https://github.com/Zongsoft/discussions/blob/main/src/Models/Thread.cs) 中的 `Tags` 属性定义。

<a name="usage-execute"></a>
### 执行操作

`ExecuteAsync` 用于执行映射文件中定义的命名 `command`。适合 SQL 语句、存储过程，以及无法自然归入某个实体 CRUD 操作的命令。声明的 `mutability` 是数据源选择器进行读写路由的依据：`mutability="none"` 选择可读数据源，`insert`、`update`、`delete`、`upsert` 选择可写数据源；选择器不会检查 SQL 脚本来判断读写特性。未声明 `mutability` 的命令会被视为可写命令 _（按 `Delete|Insert|Update` 处理）_。通过代码调用 `accessor.Mapping.Commands.Add(name)` 时默认为 `None`，写入命令须指定相应的 `DataCommandMutability`。

通过 `accessor.Mapping.Commands.Script(driver, mutability, script)` 注册匿名命令时，相同驱动和脚本按 `mutability` 分别缓存。省略该参数默认为只读，写入脚本须显式声明可变性。请使用返回命令的 `QualifiedName` 调用。

省略参数声明或传入空集合可取回已登记的命令。传入非空声明时，参数的数量、顺序、名称、类型、长度、方向、别名和默认值必须一致。SQL 占位符按原样比较。有别名时，别名区分大小写，逻辑名称忽略大小写。无别名时，声明名就是占位符，须与首次登记的拼写一致。执行时仍按逻辑名称忽略大小写匹配实参。`DateTime` 默认值的刻度和 `Kind` 必须相同，`DateTimeOffset` 还要求偏移量相同。`Single` 和 `Double` 按位比较，`Decimal` 的数值、小数位数和符号必须相同。其他默认值按 `object.Equals` 比较。如果两个相等对象转换为数据库参数后有不同表示，请通过执行参数传值。声明集合中含有 `null` 元素时抛出 `ArgumentException`。

输入绑定和输出回填都使用声明的逻辑名称。声明名或别名为 `?` 时，框架按匿名占位符的出现顺序生成 `p1`、`p2` 等参数名。例如，声明名为 `Amount`、别名为 `?` 的首个匿名参数，在 SQLite 脚本中写作 `@p1`，调用时使用 `Amount`。同一命令内的实际参数名必须在忽略大小写后仍唯一，包括自动生成的名称。即使数据库区分大小写，也不能同时使用 `@A` 和 `@a`。自定义语句构建器预置的参数由构建器提供值，未声明的实参不能覆盖这些参数。

如果声明冲突、命令类型不再是 `Text`、脚本或可变性发生变化，`Script` 会抛出 `InvalidOperationException`。遍历参数和释放枚举器同时失败时，`AggregateException` 按发生顺序保留两项不同的异常。两处抛出同一异常实例时只传播一次。登记或执行期间请勿修改共享命令的元数据。每次调用所需的不同值请通过执行参数传入。

`ExecuteAsync<T>` 在开始枚举时执行命令。每次重新枚举都会重新执行。可写命令只缓存并返回首个结果集，提交前会读完后续结果集、回填输出参数并释放命令。后置回调和调用方共享首个结果集的缓存。`T` 为 `object` 或 `dynamic` 时，默认返回每行首列的原值，数据库空值为 `DBNull.Value`。大结果集的只读命令应声明 `mutability="none"`，以便流式读取。

后续语句执行或读取失败会使整个可写命令失败。在启用数据库事务的独立会话中，框架会请求回滚。使用环境事务时，调用方应在失败或取消后显式回滚根事务。独立会话提交后，停止枚举或取消读取缓存不会撤销写入。

如果前置或后置回调提供自定义异步结果，`ExecuteAsync<T>` 会在枚举结束或提前退出时等待枚举器释放。读取与释放分别失败时，`AggregateException` 依次保留读取异常和释放异常，读取被取消时也遵循此规则。

直接构造 `DataExecuteContext` 时，非查询使用 `isScalar: false` 和 `resultType: null`。非标量命令指定 `typeof(object)` 表示返回结果集。

Discussions 当前采用实体操作，并未部署论坛统计命令；映射中不存在 `Forum.GetStatistics` 或 `Forum.RefreshStatistics`，不能直接调用这些名称。

[Zongsoft.Data.xsd](Zongsoft.Data.xsd) 定义映射 XML 格式。存储过程使用 `type="procedure"`，并将 alias 指向已有过程；输出参数声明对应方向，通过传入的 `Parameter` 对象返回。完整消费查询，或结束枚举并等待枚举器释放后，再读取输出参数。

<a name="usage-delete"></a>
### 删除操作

此片段使用真实的 [Post 模型](../../discussions/src/Models/Post.cs)，`postId` 由调用方提供，`userId` 必须经过权限校验；它不是 Discussions 删除服务的源码摘录。应用中应调用对应服务，以保留授权和附件清理流程。

```csharp
await this.DataAccess.DeleteAsync<Post>(
	Condition.Equal("Visible", false) &
	Condition.Equal("CreatorId", userId) &
	Condition.Equal("PostId", postId)
);
```


<a name="usage-delete-cascade"></a>
#### 级联删除

级联删除可删除通过一对零或一、一对一、一对多导航属性关联的子表记录。
```csharp
await this.DataAccess.DeleteAsync<Post>(
	Condition.Equal("PostId", 100023),
	"Votes"
);
```


#### 引用限制

在引用方实体指向目标的导航上声明 `behaviors="restricts"`：

```xml
<entity name="QuoteRecord" table="Futures_Quote">
	<property name="ContractId" type="uint" nullable="false" />
	<complexProperty name="Contract" port="Contract" immutable="true" behaviors="restricts">
		<link port="ContractId" />
	</complexProperty>
</entity>
```

此声明放在与 Contract 相同的映射容器中。只要存在引用该合约的行情记录，直接删除合约或经其他导航级联删除合约都会抛出 `DataConstraintException`，其 `Kind` 为 `ForeignKey`。错误包含目标表、引用表及关联字段或多级锚点路径；批量删除不提供单个冲突键值。整次删除中只要有一个目标被引用，就拒绝执行。即使 schema 同时包含这些引用记录，也不能绕过限制；可以先完成删除引用记录的独立操作，再删除目标。

`behaviors` 支持逗号分隔的组合，例如 `principal,restricts`。`principal` 保持主控端标记的含义，不自动开启级联更新或删除。级联删除仍由 schema 显式指定，并删除符合关联条件的全部子记录；省略导航不会自动级联。

导航的 `immutable` 默认是 `false`。设置为 `true` 后只能经此导航读取关联记录，不能新增、更新、增改或删除；它不妨碍该导航声明 `restricts`。不可变实体本身仍允许读取和新增，禁止更新、增改及删除。检查以实际语句操作及目标表为准，包括级联目标和序号关联回写；外层调用为新增，也不能更新或增改不可变目标。

引用检查使用当前删除的写入数据源，关系两端须能在同一数据源中查询。此能力复用删除规则，不替代数据库外键与事务，不为新增、更新或导入执行引用存在性验证，也不拦截命名 SQL。并发一致性与原子性由数据库负责，执行失败通过现有异常机制返回调用方。

<a name="usage-insert"></a>
### 新增操作

```csharp
await this.DataAccess.InsertAsync("Discussions.Forum", new {
	SiteId = siteId,
	GroupId = 100,
	Name = forumName
});
```

<a name="usage-insert-options"></a>
#### 新增选项

`DataInsertOptions` 用来控制新增操作的专用行为：

- `IgnoreConstraint()` 忽略数据库约束冲突，譬如主键或唯一键重复。发生冲突的记录会被跳过，而不是抛出冲突异常。
- `Sequence(...)` 控制序号字段如何生成。如果序号值由调用方提供，不希望数据引擎生成，请使用 `DataSequenceBehavior.Never`。
- `Return(...)` 在当前驱动支持返回值时，请求数据库返回生成值。
- `SuppressValidator()` 禁用本次新增操作注册的数据验证器。

```csharp
var count = await this.DataAccess.InsertAsync<Forum.ForumUser>(
	new {
		SiteId = siteId,
		ForumId = 100,
		UserId = 100,
		Permission = Permission.Read,
	},
	DataInsertOptions.IgnoreConstraint());
```


如果同时显式提供了序号字段的值，可链式设置序号选项：

```csharp
var options = DataInsertOptions
	.Sequence(DataSequenceBehavior.Never)
	.IgnoreConstraint();

await this.DataAccess.InsertAsync<Forum>(new {
	SiteId = siteId,
	ForumId = 100,
	GroupId = 10,
	Name = "General",
}, options);
```

<a name="usage-insert-complex"></a>
#### 关联新增

一对一和一对多导航属性可以随主实体一起插入。

```csharp
var forum = Model.Build<Forum>();

forum.SiteId = siteId;
forum.GroupId = 100;
forum.Name = forumName;

forum.Users = new Forum.ForumUser[]
{
	new Forum.ForumUser { UserId = 100, IsModerator = true },
	new Forum.ForumUser { UserId = 101, Permission = Permission.Read },
	new Forum.ForumUser { UserId = 102, Permission = Permission.Write }
};

await this.DataAccess.InsertAsync(forum, "*, Users{*}");
```


<a name="usage-import"></a>
### 导入操作

调用 `DataServiceBase<TModel>.ImportAsync` 时，只要输入流不是 `null`，服务就会先检查 `CanImport`。该属性默认取 `CanInsert`，派生服务可以单独重写。禁用导入时抛出 `InvalidOperationException`，允许导入时仍需通过授权。

`ImportAsync` 用于批量导入数据。调用时传入目标实体名、数据集合，以及需要导入的成员列表。

```csharp
var users = new []
{
	new { SiteId = siteId, ForumId = 100, UserId = 100, Permission = Permission.Read },
	new { SiteId = siteId, ForumId = 100, UserId = 101, Permission = Permission.Write },
};

var count = await this.DataAccess.ImportAsync(
	"Discussions.ForumUser",
	users,
	"SiteId,ForumId,UserId,Permission".Split(','));
```

如果导入时希望跳过重复记录，可使用 `DataImportOptions.IgnoreConstraint()`。如果过滤器或服务还需要读取本次操作的上下文标记，也可以继续链式设置 `Parameter(...)`：

```csharp
var options = DataImportOptions
	.IgnoreConstraint();

var count = await this.DataAccess.ImportAsync(
	"Discussions.ForumUser",
	users,
	"SiteId,ForumId,UserId,Permission".Split(','),
	options);
```

<a name="usage-update"></a>
### 更新操作

```csharp
var user = Model.Build<UserProfile>();

user.UserId = 100;
user.Name = name;
user.Nickname = nickname;
user.Gender = Gender.Male;

await this.DataAccess.UpdateAsync(user);
```


<a name="usage-update-dynamic"></a>
#### 匿名类

写入的数据可以是匿名对象、动态对象 _(`ExpandoObject`)_ 或字典 _(`IDictionary`, `IDictionary<string, object>`)_。

```csharp
await this.DataAccess.UpdateAsync<UserProfile>(
	new {
		Name=name,
		Nickname=nickname,
		Gender=Gender.Male,
	},
	Condition.Equal("UserId", 100)
);
```

<a name="usage-update-schema"></a>
#### 排除字段

通过 `schema` 可指定要更新的字段，也可排除某些字段。

```csharp
/*
 * 只更新 Name、Gender 两个字段。
 * 其他字段即使发生变化，也不会被写入。
 */
await this.DataAccess.UpdateAsync<UserProfile>(
	user,
	"Name, Gender"
);

/*
 * 星号(*)表示允许更新所有字段，但 CreatorId 和 CreatedTime 被排除。
 * 即使 user 对象中包含这两个属性值，也不会为它们生成 SET 子句。
 */
await this.DataAccess.UpdateAsync<UserProfile>(
	user,
	"*, !CreatorId, !CreatedTime"
);
```

<a name="usage-update-complex"></a>
#### 关联更新

基于主题与内容帖模型，可在一次异步操作中更新关联记录：

```csharp
public async ValueTask<bool> ApproveAsync(ulong threadId, CancellationToken cancellation = default)
{
	var criteria = Condition.Equal(nameof(Thread.ThreadId), threadId) &
	               Condition.Equal(nameof(Thread.Approved), false) &
	               GetIsModeratorCriteria();

	return await this.DataAccess.UpdateAsync<Thread>(new
	{
		Approved = true,
		ApprovedTime = DateTime.Now,
		Post = new
		{
			Approved = true,
		}
	}, criteria, "*,Post{Approved}", cancellation) > 0;
}
```

`GetIsModeratorCriteria()` 是同一类中的私有方法，见[子查询过滤](#usage-query-13)。`*,Post{Approved}` 显式纳入内容帖的审核字段，不能删除版主条件或模块校验器。一对多关联写入使用 Upsert 语义，具体 SQL 由驱动决定。

<a name="usage-upsert"></a>
### 增改操作

Upsert 在主键不存在时插入、存在时更新。浏览历史可按用户与主题的组合键增改，记录 `LastViewedTime` 并递增 `ViewedCount`。


Upsert 契约与驱动限制见 [IDataAccess](../Zongsoft.Core/src/Data/IDataAccess.cs)、[DataUpsertOptions](../Zongsoft.Core/src/Data/DataUpsertOptions.cs) 和所选驱动 README。主键匹配、序号生成、新增时默认值、已有行更新需分别考虑。

<a name="usage-returning"></a>
### 返回写入值

删除、新增、更新、增改选项可以向数据库提供程序请求返回值。它适合获取被删除的文件编号、自增值、生成值、更新后的计数值等。该能力只有在当前驱动支持返回值时才可用。

返回行只描述主实体，受影响行数还可能包含关联写入。所有语句执行成功后、完成回调之前向原选项对象追加结果；操作自有事务必须先提交，调用方事务中的返回值则在调用方提交前保持暂定状态。执行失败或提交前取消不追加返回行。返回行顺序不作保证。请在操作开始前配置返回选项和列，并在执行期间保持不变。

SQL Server 和 PostgreSQL 18 及以上支持更新前后的值。SQLite 和 DuckDB 支持更新后的值及删除前的值；不支持的更新/增改旧值列缺失（`TryGetValue` 返回 `false`）。SQLite 和 DuckDB 的关联更新不允许同时写入关联锚点。MySQL 支持更新、删除返回值，须满足[驱动的事务及主键要求](drivers/mysql/README.zh-Hans.md#returning-values)。

```csharp
var options = DataUpdateOptions.Return(ReturningKind.Newer, nameof(Thread.TotalViews));

await this.DataAccess.UpdateAsync<Thread>(
	new {
		TotalViews = Operand.Field(nameof(Thread.TotalViews)) + 1,
	},
	Condition.Equal(nameof(Thread.ThreadId), threadId),
	options);

if(options.Returning.Rows.Count > 0 &&
	 options.Returning.Rows[0].TryGetValue(nameof(Thread.TotalViews), ReturningKind.Newer, out var value))
{
	var totalViews = Convert.ToInt64(value);
}
```

对于简单计数器，可直接使用 `IncreaseAsync` 和 `DecreaseAsync` 辅助方法：

```csharp
var totalViews = await this.DataAccess.IncreaseAsync<Thread>(
	nameof(Thread.TotalViews),
	Condition.Equal(nameof(Thread.ThreadId), threadId));
```

删除选项返回的是删除前的值：

```csharp
var options = DataDeleteOptions.Return(nameof(PostAttachment.AttachmentId));

await this.DataAccess.DeleteAsync<PostAttachment>(
	Condition.Equal(nameof(PostAttachment.PostId), postId),
	options);

foreach(var row in options.Returning.Rows)
{
	if(row.TryGetValue(nameof(PostAttachment.AttachmentId), out var value))
		Console.WriteLine(value);
}
```

服务过滤器或数据访问过滤器可以通过 `IDataMutateContextBase.Returning` 请求自己的结果投影，无需修改 `context.Options.Returning`。执行前添加列，在完成回调中读取 `context.Returning.Rows`。调用方 Returning 对象、列顺序及种类保持不变；原来为空的 Returning 仍为空，调用方结果仍只累积其请求的字段。上下文只包含当前操作的返回行。多个过滤器追加的同名同种类列自动去重。

```csharp
// 更新前，在服务过滤器或数据访问过滤器中请求：
context.Returning.Columns.Append("UserId", ReturningKind.Newer);
context.Returning.Columns.Append("Name", ReturningKind.Newer);

// 操作成功后读取：
var records = context.Returning.Rows.ToDictionaries<UserModel>(ReturningKind.Newer).ToArray();
```

示例中的 `context` 是 `DataUpdateContextBase`，`UserModel` 是应用中的映射模型。这些请求属于必需结果：不支持的种类、未映射或非简单字段会被拒绝；返回行不完整时在会话提交前失败。调用方请求不支持种类时的原有处理方式不变。驱动限制作用于合并后的请求，包括 MySQL 禁止主键修改与返回值组合的限制。每次访问操作的全部批次及从属语句成功后才执行一次完成回调，只有主实体产生返回行；环境事务仍由调用者决定提交或回滚。

<a name="usage-options"></a>
### 选项、事件与事务

每类数据访问操作都有对应的选项对象。选项对象本身很小，但很重要，因为验证器、过滤器、事件以及服务钩子都会拿到同一个选项实例。

常用选项成员如下：

| 选项成员 | 适用操作 | 说明 |
| --- | --- | --- |
| `Parameter(...)` / `new DataXxxOptions(parameters)` | 所有选项类型 | 添加本次操作的附加参数。这些参数用于验证器、过滤器、回调和服务钩子，不是 SQL 参数；映射命令的 SQL 或存储过程参数使用 `IEnumerable<Parameter>` 传入。 |
| `SuppressValidator()` | Select、Exists、Aggregate、Delete、Insert、Update、Upsert | 跳过本次操作注册的数据验证器。通常只用于调用方已经完成约束检查，或内部维护操作需要绕开常规验证规则的场景。 |
| `Return(...)` | Delete、Insert、Update、Upsert | 请求返回值。新增返回新增后的值，删除返回删除前的值，更新和增改可指定返回 `ReturningKind.Newer` 或 `ReturningKind.Older`。 |
| `IgnoreConstraint()` | Insert、Import、Upsert | 在驱动支持时，跳过与数据库约束冲突的记录。 |
| `Sequence(...)` | Insert、Upsert | 控制序号字段的生成行为。 |

读取类选项：

| 选项 | 说明 |
| --- | --- |
| `DataSelectOptions.Distinct()` | 生成去重查询，常用于标量或小投影查询。 |
| `DataSelectOptions.SuppressLazy(false)` | 禁用导航子集的延迟加载；如果同时需要去重，可传入 `true`。 |
| `DataExistsOptions.SuppressValidator()` | 在不执行验证器的情况下进行存在性判断。 |
| `DataAggregateOptions.SuppressValidator()` | 在不执行验证器的情况下进行计数、求和等聚合查询。 |

写入类选项：

| 选项 | 说明 |
| --- | --- |
| `DataInsertOptions.Sequence(DataSequenceBehavior.Auto)` | 如果调用方提供了序号值则使用该值，否则由序号器生成。这是默认行为。 |
| `DataInsertOptions.Sequence(DataSequenceBehavior.Alway)` | 总是由序号器生成序号值。 |
| `DataInsertOptions.Sequence(DataSequenceBehavior.Never)` | 不生成序号值，直接使用调用方提供的值。 |
| `DataUpdateOptions.SuppressValidator(UpdateBehaviors.PrimaryKey)` | 允许更新语句包含主键字段。它只适合修复或迁移数据，不适合普通业务更新。 |
| `DataUpsertOptions.IgnoreConstraint()` | 对增改语句表达同样的忽略约束冲突意图。 |

真实的操作参数包括 [PostService.OnInsert](../../discussions/src/Services/PostService.cs) 读取的 `"Thread"`：服务接受 `Thread` 模型或 `IDataDictionary<Thread>`，再从服务容器定位 `ForumService` 并判断新帖审核状态。空值处理和文件内容存储需阅读完整方法。这些选项属于操作上下文，不是 SQL 参数；不存在内建的 `SkipSynchronization` 或 `SkipAudit` 开关。

前后回调、IDataAccess 事件及过滤器均可等待。事件处理器接受 (sender, args, cancellation) 并返回 ValueTask；处理器按订阅顺序完成。结果过滤使用异步枚举及 Pageable.FilterAsync/MapAsync，并保留分页信息。IEnumerable 导航属性提供已加载的内存集合；IAsyncEnumerable 导航属性使用异步枚举读取。

`InsertManyAsync` 和 `UpsertManyAsync` 支持内存集合与 `IAsyncEnumerable<T>`，输入只枚举一次，按最多 256 条记录分批处理，并按驱动的参数限制进一步缩小批次。普通关系型插入使用多行 `VALUES`；忽略约束和增改采用对应数据库方言。返回值为累计影响行数，包含级联写入。所有批次共用一次操作的会话；在支持且未抑制事务时，全部完成后提交，失败或取消会回滚已执行批次。

使用 `await using` 管理事务，并等待提交。例如，将订单与明细写入同一个事务：

```csharp
await using var transaction = new Transaction();
await accessor.InsertAsync("Orders", order, cancellation);
await accessor.InsertManyAsync("OrderLines", lines, cancellation);
await transaction.CommitAsync(cancellation);
```

`accessor` 为 IDataAccess，订单和明细由调用方提供。未提交时释放事务会回滚；事务不能回滚文件或对象存储写入。普通应用调用应保留授权与校验器。

提交或回滚前先结束读取并归还共享租约。使用 `await using` 管理事务范围，显式等待 `CommitAsync()` 或 `RollbackAsync()`。提交决议接受后不可取消。退出未终结的作用域会自动回滚，隐式回滚失败由框架记录，不覆盖业务异常。需要确认回滚成功时请显式回滚。

环境事务的所有操作使用同一可写数据源。即使首先执行查询，也选择 `Write` 或 `All`，随后复用该会话。找不到可写来源或下一次访问需要另一数据源时，在执行前失败。

在环境事务中，`Paginated` 回调和 `await foreach` 循环都能使用同一会话执行下一条命令。引擎按需缓冲剩余结果并释放物理读取器，原查询可以继续枚举和执行从属查询。缓冲没有容量上限，大结果集请分页。

请先结束枚举，再显式提交或回滚根事务，否则会抛出 `InvalidOperationException`。缓冲失败会阻止新命令执行，根事务无法提交。即使数据源禁用了物理事务，这条规则也适用于逻辑提交。

数据源声明 `ITransactionFeature.Suppressed` 时，环境事务允许查询、存在性判断、聚合和只读命名命令。会话参与逻辑终结及通知。增删改、可写命名命令和普通导入会抛出 `NotSupportedException`。显式设置 `DataImportOptions.TransactionSuppressed` 的独立导入不占用根会话，外层回滚不能撤销导入。需要独立执行其他操作时，可用 `TransactionContext.SuppressAsync` 暂时隔离环境事务。

`DataSession.Completion` 通过 `EnlistmentResult.Status` 与 `Exception` 给出终结状态和故障。业务代码检查[根事务状态](../Zongsoft.Core/README.zh-Hans.md#事务)。提前处置会话可能导致根提交失败。提交结果未知时先核实持久化结果，清理和通知故障由框架单独报告。

通过数据访问器或直接调用内置导入器时，使用共享连接的输入回调不得等待所属会话的处置、根事务的终结或未决的事务条件，否则抛出 `InvalidOperationException`。支持事务的内置驱动在发现导入成员前确定本次操作的 `TransactionSuppressed` 和 `ConstraintIgnored`。回调修改原始选项不会改变本次导入的连接或约束策略。在环境事务中启用 `TransactionSuppressed` 时，导入使用独立连接。

**数据引擎和驱动必须配套升级。** 不支持将依赖可变导入选项或直接借用会话连接的旧驱动与当前引擎混用。自定义上下文重写 `GetFeature<TFeature>()` 时，应将未处理的请求转交给 `base.GetFeature<TFeature>()`。

自定义导入器通过 `context.GetFeature<DataImportOptions>()` 获取本次导入的事务与约束设置，附加参数仍从 `context.Options.Parameters` 读取。需要会话租约时，使用当前上下文提供的工厂，按本次设置借用连接。

```csharp
var options = context.GetFeature<DataImportOptions>() ?? throw new InvalidOperationException();
var acquire = context.GetFeature<Func<bool, CancellationToken, ValueTask<DataSession.ConnectionLease>>>() ?? throw new InvalidOperationException();
await using var lease = await acquire(options.TransactionSuppressed, cancellation);
```

每次导入使用自己的上下文。导入期间请勿更改事务和约束选项，也不要将工厂或租约用于其他操作。内置导入器缺少必要特性时会在写入前抛出 `InvalidOperationException`。同一导入请求切换共享连接和独立连接时抛出 `ArgumentException`。

导入失败或取消后，`DataImportContext.Count` 为零，直接调用内置导入器也遵循此约定。该计数表示本次操作的结果，独立连接上已经写入的批次是否保留取决于驱动的事务行为。

使用 SQL Server、PostgreSQL、ClickHouse 或 DuckDB 导入时，如果读取或处理记录失败，随后释放输入枚举器又失败，可从 `AggregateException.InnerExceptions` 中依次取得操作异常和释放异常。同一异常实例只抛出一次。DuckDB 关闭追加器时如果刷新失败，前面的异常或异常组作为第一项保留，刷新异常排列在后。DuckDB 在每批导入成功后删除该批临时表，同一环境事务内可以连续导入多批数据。若导入失败，应回滚所在事务。

使用共享连接时，请在读取、分页通知（`Paginated`）、写入返回值处理或导入结束后再等待会话或根事务终结。引擎调用 `IReturningFeature` 或直接调用 `ReturningFeature.ExecuteAsync` 时，在特性内等待所属会话处置或根事务终结会抛出 `InvalidOperationException`。禁用数据库事务后，读取器仍可能占用会话，此限制仍然适用。绕过引擎直接调用自行实现的接口时，调用方须避免这类等待。流式枚举提前退出时，请释放枚举器后再等待提交。命令和读取器的释放回调不得再次等待自身释放，否则会抛出 `InvalidOperationException`。驱动根据读取器异常判定事务是否失效时也受此限制。

重写 `DataSession.DisposeAsync(bool)` 时应等待 `base.DisposeAsync(disposing)`。在重写方法中调用并等待同一会话的公开 `DisposeAsync()` 会导致该方法等待自身完成。

对已绑定会话主连接的命令调用 `PrepareAsync` 时，请在准备完成后再显式提交或回滚根事务。环境事务中的命令不能另行指定其他连接。尚未绑定连接的命令按驱动自身的规则准备。调用方负责协调外部连接和独立连接上的操作。

共享读取器执行异步读取时，对它发起另一次读取、`CloseAsync` 或 `DisposeAsync` 会抛出 `InvalidOperationException`。请等待当前读取结束后再试。处置一旦开始，后续处置请求共享同一次释放结果，新的异步读取会抛出 `ObjectDisposedException`。使用独立读取器时，请等待当前读取结束再发起下一次操作或处置。自定义写入处理器必须在返回前等待所有读取完成。引擎只会接管共享会话读取器上尚未结束的读取，并将失败或取消传给写入操作。模拟返回值的特性若通过连接租约直接创建原生读取器，填充回调必须自行等待并观察读取结果。特性须在填充回调退出后释放自己创建的读取器和命令，并保留回调异常及清理故障。重复处置只返回资源清理结果。处理器负责观察收回前已完成的读取及自行发起的其他任务。处理器已经捕获的读取故障不会在收回时再次抛出。若处理器和遗留读取均返回成功，操作仍会因处理器提前退出而抛出 `InvalidOperationException`。

流式查询、命名命令、聚合查询、存在性检查、通用命令和写入后的返回值查询遇到单个故障时直接传播原异常。若执行、读取、释放输入或语句枚举器、释放读取器及其独占连接、提取输出参数或释放命令时发生多个故障，`AggregateException.InnerExceptions` 按发生顺序保留这些异常。跨多个资源范围的清理失败可能产生嵌套的聚合异常。提供程序抛出的聚合异常保留其实例和内部结构，包括从另一次操作重新抛出的聚合异常。提前结束枚举也要释放枚举器。

`DataConnector.ConnectAsync<TResult>` 的连接工厂在返回前一直占用连接器。如果会话有操作正在排队等待同一个连接器，工厂内等待该会话或所属事务终结会导致死锁。请先让工厂完成连接建立，再由外层调用方终结事务。

`DataConnector.Failed` 订阅者保留调用方的环境事务，默认连接故障日志在环境事务之外执行。每次连接失败都按注册顺序等待处理器执行。通知期间，已排队的其他连接请求可以继续执行，因此不同故障的通知可能重叠。处理器可以复用立即可用的连接。只有确认不存在反向依赖时，才可等待其他排队会话终结。两个失败处理器若相互等待对方的会话回滚，会导致死锁。处理器不能等待当前正在打开连接的会话终结，也不能在同一连接器上再次排队。需要重试或回滚时，请在外层捕获原始连接异常后处理。

除 `SelectAsync` 的独立准备阶段外，访问器同步前置委托写入的 `AsyncLocal` 在同一操作的执行和后置回调中可见。`ExecuteAsync<T>` 首次枚举时才启动操作。操作阶段结束后，延迟结果从首行起使用枚举方当前的执行上下文。严格模式下，若枚举参数时处置了访问器，取得提供程序前会抛出 `ObjectDisposedException`。已取得提供程序的操作可以继续。

前置处理短路或失败时，框架会等待尚未终结的独立会话回滚。已发起终结的调用方负责等待其完成。环境会话仍由根事务终结。前置处理和回滚都失败时，`AggregateException` 先保留前置异常，再保留回滚异常。参数枚举、命令执行或读取失败且资源释放也失败时，同样按发生顺序保留异常。在同一读取器的收回和清理过程中，多次观察到同一个异常实例时只报告一次。

SQLite、MySQL 和 PostgreSQL 的重复键错误抛出 `DataConstraintException`，可通过 `Kind` 判断已识别的主键或唯一约束。数据库外键冲突抛出 `DataConflictException`。`Code` 保留错误码（SQLite 使用扩展码），`InnerException` 保留原始异常。约束名、表名或字段可能缺失。锁等待、死锁或序列化错误不属于这两类，不能据此推断事务已回滚或直接重试提交。

执行命令、批量写入或导入时，若驱动转换异常的过程中又抛出其他异常，`AggregateException` 依次保留操作异常和转换异常。同一异常实例只保留一次。

命名命令执行失败时，驱动转换数据库错误，原始异常保留在转换异常中。`IStatementExecutionFeature` 的执行前后回调以及命令构造、结果填充和资源释放抛出的异常保留原样。扩展构建器在命名命令组中加入的通用准备语句也遵循此规则。即使填充器抛出其他连接的数据库异常，当前命令后续结果集的执行错误仍可单独转换。如果回滚本身也失败，框架直接聚合原始操作异常和回滚异常，跳过驱动转换和 `Error` 事件。若命令释放也失败，可从 `AggregateException.InnerExceptions` 中依次取得转换后的执行异常和清理异常。`Error` 处理器可以标记错误已处理或替换异常。若替换为新的 `AggregateException`，调用方收到的 `DataException` 将其保留为 `InnerException`。若处理器另抛异常，框架会先保留通知时的完整错误，再保留处理器异常。重新抛出同一实例不会重复聚合。只读结果集在枚举时打开，打开或读取失败会从枚举操作传出，已读取的行可能只是部分结果。若驱动在关闭读取器时检查剩余结果集，切换结果集时收到的数据库错误也会在枚举结束或提前退出时以转换后的异常传出。此时引擎不会再次触发操作级 `Error` 事件。

<a name="usage-other"></a>
### 其他

更多内容，譬如读写分离、继承表、数据模式、映射文件、过滤器、验证器、类型转换、数据隔离等，请查阅相关文档。

如果这个项目对你有帮助，欢迎 **Watch**、**Fork** 或 **Star**。

<a name="driver-tests"></a>
## 驱动容器测试

在 Windows 上启动 Podman，进入驱动的 `test` 目录。确认本机端口可用，且没有设置覆盖本地连接的测试环境变量。在 PowerShell 中运行对应的 `*-pod.start.cmd`，等脚本确认测试数据库就绪，再依次执行

```powershell
$env:ZONGSOFT_DATA_TESTS = '1'
dotnet test -f net10.0
dotnet test -f net11.0
```

测试结束后，运行对应的 `*-pod.stop.cmd` 删除测试 Pod 和数据。启动遇到同名 Pod 会失败并保留已有数据。需要重新建库时，先确认该实例可以删除，再停止并重新启动。

容器只绑定本机回环地址，测试自动读取容器内生成的临时凭据。若要使用已初始化的外部测试库，可跳过容器启停，设置驱动说明中列出的连接变量。测试会修改数据，只能使用可丢弃的数据库。

<a name="performance"></a>
## 性能

Zongsoft.Data 追求的是性能、可维护性和易用性的平衡，而不是为了某个单项基准测试牺牲设计目标。对于 ORM 数据访问引擎来说，性能主要取决于：

1. 生成简洁高效的 SQL，并在合适时使用特定数据库的语法；
2. 高效地将查询结果组装(**P**opulate)为实体对象；
3. 在热点路径避免反射，并缓存已解析的表达式树。

由于数据结构关系是声明式表达的，引擎可以把调用意图转换为表达式树，再生成不同数据提供程序的 SQL。应用代码更聚焦，数据提供程序也有更多优化空间。

## 插件化接入

优先通过宿主组合本能力；包引用用于编译，而插件加载还需要部署清单和运行产物。完整流程见[插件化入门](../Zongsoft.Plugins/README.zh-Hans.md)。

清单挂载 Data 环境及驱动集合。还需数据库驱动插件、具名连接及应用 `.mapping`；只安装引擎既不会选择数据库，也不会创建表。

| 运行产物 | 源码依据 |
| --- | --- |
| `Zongsoft.Data` | [Zongsoft.Data.plugin](src/Zongsoft.Data.plugin) |
| 文件复制及依赖 | [Zongsoft.Data.deploy](src/Zongsoft.Data.deploy) |

在已有宿主的 `.deploy` 中加入以下片段（保留宿主原有 Main 等基础清单，不要用片段覆盖整份文件）：

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data
```

按入门指南在测试部署目录执行 `dotnet deploy`，指定匹配宿主的 `framework`、`platform`、`architecture`，并按需指定 `site`。实际部署应固定兼容版本；片段没有列出的数据库、缓存、商业运行时等应用依赖仍需另外准备。

清单列出的附属产物包括：`Zongsoft.Data.plugin`。同时保留程序集、依赖与附属资源目录。部署后重启宿主，先检查插件加载与服务/驱动注册，再验证前文的使用流程；不要把“文件已复制”当作“功能已启用”。
