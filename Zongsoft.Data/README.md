# Zongsoft.Data ORM Framework

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

<a name="abstract"></a>
## Abstract

The [Zongsoft.Data](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data) is a [GraphQL](https://graphql.org/)-style **ORM**(**O**bject/**R**elational **M**apping) data access framework.

Its core idea is simple: describe the data shape and entity relationships declaratively, and let the engine generate the SQL. Most application code can query, write, and navigate data without hand-written SQL or SQL-like strings.

The instance mapping APIs on this page target the development versions of `Zongsoft.Data` 8.5.0 and `Zongsoft.Core` 8.10.0. Use matching assemblies in the host and plugins and rebuild code that accesses mappings directly.

Use `Zongsoft.Core` 8.9.0 or later with `Zongsoft.Data` 8.4.0 and matching database drivers. The host must load a Core assembly that provides `IDataExecuteOptions.Strict` and transaction methods returning `Task`. Rebuild applications and plugins that call `CommitAsync` or `RollbackAsync` against that assembly.

Choose the driver for your database from the versions paired with Data 8.4.0. The host and its plugins must load the same Core and Data assemblies. Mixing older assemblies can cause type loading or missing method errors during a bulk write or commit.

| Driver package | Version | Driver package | Version |
| --- | --- | --- | --- |
| `Zongsoft.Data.SQLite` | 4.3.0 | `Zongsoft.Data.DuckDB` | 1.3.0 |
| `Zongsoft.Data.MySql` | 8.3.0 | `Zongsoft.Data.MsSql` | 8.3.0 |
| `Zongsoft.Data.PostgreSql` | 2.3.0 | `Zongsoft.Data.ClickHouse` | 3.3.0 |
| `Zongsoft.Data.Influx` | 1.3.0 | `Zongsoft.Data.TDengine` | 3.3.0 |

<a name="feature"></a>
## Features

- Supports strict POCO objects without attribute or annotation dependencies;
- Supports read/write splitting;
- Supports data operations on inherited tables;
- Keeps mappings isolated by business module and provides extension points;
- Supports navigation, filtering, paging, grouping, and aggregation without hand-written SQL;
- Fits common object-oriented programming habits and is easy to start with;
- Focuses on balanced performance, maintainability, and ease of use;
- Keeps dependencies small, usually only ADO.NET plus the native ADO.NET driver.

<a name="driver"></a>
## Drivers

| **Driver** | **Project Path** | **State** |
| --- | --- | :---: |
MySQL | [/drivers/mysql](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/mysql) | _**A**vailable_ |
SQL Server | [/drivers/mssql](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/mssql) | _**A**vailable_ |
PostgreSQL | [/drivers/postgres](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/postgres) | _**A**vailable_ |
SQLite | [/drivers/sqlite](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/sqlite) | _**A**vailable_ |
DuckDB | [/drivers/duckdb](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/duckdb) | _**A**vailable_ |
ClickHouse | [/drivers/clickhouse](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/clickhouse) | [Analytical queries and paging](drivers/clickhouse/README.md#report-queries), limited writes |
InfluxDB | [/drivers/influx](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/influx) | Incomplete |
TDengine | [/drivers/tdengine](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/tdengine) | _**A**vailable_ |

> 💡 Tip: If you need a driver that is not listed here or commercial support, please contact us ([zongsoft@qq.com](mailto:zongsoft@qq.com)).

### Executor Extensions

Drivers provide an executor through `IDataDriver.Executor`. Drivers derived from `DataDriverBase` use `DataExecutor.Instance` by default. Override `CreateExecutor()` to supply a custom `DataExecutor` subclass, then override factories such as `CreateUpdateExecutor()` or `CreateDeleteExecutor()`. Drivers implementing `IDataDriver` directly must also provide `Executor`.

`DataProvider.Executor` supports replacement or decoration. Its default executor selects the driver from each operation's actual data source. A typed executor's Boolean result controls traversal of subordinate statements; `false` does not trigger a fallback. Executor instances are shared across concurrent operations and must not retain mutable state belonging to an individual operation.

### Feature Extensions

Contracts and default implementations reside in `Zongsoft.Data.Features`. `IReturningFeature` provides returning capabilities and execution behavior by insert, update, upsert or delete operation and older/newer value kind; `IMultitableFeature` declares multi-table support through `CanUpdate` and `CanDelete`.

Register a feature under its interface during driver or data-source initialization:

```csharp
using Zongsoft.Data.Features;

driver.Features.Set<IReturningFeature>(ReturningFeature.Instance);
driver.Features.Set<IMultitableFeature>(new MultitableFeature(deletable: true, updatable: true));

var returning = source.Features.Get<IReturningFeature>();
var canDeleteMultiple = source.Features.Get<IMultitableFeature>()?.CanDelete ?? false;
```

The example assumes existing `IDataDriver` and `IDataSource` instances named `driver` and `source`. Only register capabilities implemented by the driver. `ReturningFeature` uses native SQL projections: its default supports newer insert values, older/newer update and upsert values, and older delete values. SQLite and DuckDB use `new ReturningFeature(older: false)`; MySQL's implementation supports update and delete only. Retrieval of built-in sequence values for inserts and upserts also follows the corresponding operation's returning capability. Derive from `ReturningFeature` and override `OnExecuteAsync`, or implement `IReturningFeature`, to customize execution. Await callbacks, invoke the ordinary write callback at most once, and dispose any reader created by the feature after awaiting the population callback. The Boolean result controls subordinate statements; `false` does not request a fallback.

`Get<TFeature>()` matches the exact registration type and falls back to the parent collection. A data-source registration overrides its driver's instance; `Set<TFeature>(null)` removes that local override. Instances may be shared concurrently and must not retain operation state. Configure collections before executing operations; collections do not dispose feature instances.

The driver owns the pre-commit check. `DataSession` uses only the driver's registration of `IValidator<DbTransaction>`. A separate feature collection or a validator registered on the data source cannot replace that check.

`ITransactionFeature.Suppressed` declares transaction behavior. The default implementation, `TransactionFeature(bool suppressed = false)`, stores an immutable property; `Instance` is the shared default instance with suppression disabled. Register `new TransactionFeature(suppressed: true)` to disable transactions. An absent feature or `Suppressed = false` retains normal transaction behavior. A data source can register the default instance to override suppression inherited from its driver.

`IConnectionSharingFeature.CanShare(IDataSource)` controls whether readers can share a connection outside an ambient transaction. Sharing defaults to false. An ambient transaction always uses one connection and buffers remaining results on demand.

`FeatureCollection.Count` and enumeration include local registrations only. Each enumerated entry pairs a contract type with its instance. Use `Set<TFeature>` to register, replace or remove a local feature.

### Statement Execution Features

Statements declare features through `IStatementBase.Features`; deriving from `StatementBase` provides an independent collection. Execution features implement `IStatementExecutionFeature`, with `OnExecutingAsync` and `OnExecutedAsync`. Register features and construct the statements participating in the unit before execution starts. The default executor applies features to dynamically added subordinate statements as separate units before executing them. Statements already prepared in the active unit do not repeat their callbacks. Custom executors obtain the same behavior by sending dynamic statements through the coordinator.

Use a composite to preserve an existing execution feature when extending a statement:

```csharp
var existing = statement.Features.Get<IStatementExecutionFeature>();
statement.Features.Set<IStatementExecutionFeature>(existing == null ? feature :
	new StatementExecutionFeature(existing, feature));
```

Here, `statement` is the statement to execute and `feature` is the additional execution feature. Registration uses the contract type: repeated calls to `Set<IStatementExecutionFeature>` replace the previous instance.

An ordinary statement and its planned subordinate statements form one execution unit. Builders can return `new StatementGroup(statements)` to combine multiple statements into a unit. All before-execution callbacks complete before any statement in that unit executes; success callbacks run in reverse order. Each registered feature instance runs once per unit and receives the statements declaring it. This list is not a record of executed statements: executors still control whether subordinate statements continue. Delete builders return a group so every reference check precedes the first deletion. Subordinate statements can also be grouped, preserving association parameter binding, collected target-key conditions for associated updates, and query navigation population.

`OnExecutedAsync` means that the unit's executors returned successfully, not that a transaction committed or a deferred query finished enumeration. Failures, cancellation and callback exceptions stop subsequent work. Do not use this callback to guarantee resource disposal. Feature instances may be shared concurrently and must not retain mutable operation state. Callbacks and executors must await the work they schedule; background tasks should use separate data-access operations.

Data-access operations and the public entry points of the default `DataExecutor` and `DataMutateExecutor<TStatement>` apply these features automatically. When invoking a custom executor manually, use `DataExecutorUtility.ExecuteAsync(context, statement, executor, cancellation)` to apply features. Custom executors receive actual statements. Groups generate no SQL and establish no transactions. Extensions implementing `IStatementBase` directly must provide `Features`; extensions consuming delete-builder output directly must handle `StatementGroup`.

<a name="plugin-quickstart"></a>
## A Real Plugin Workflow: Discussions

[Discussions](../../discussions/README.md) is a forum module using the Data engine. Deploy its package together with the engine and a database driver; application services use the public `IDataAccess` and `IDataService<T>` contracts.

### 1. Deploy the Module, Engine, and Driver

Add the following packages to an existing host deployment manifest; retain its Main, Web/Terminal and Security dependencies. See [plugin composition](../Zongsoft.Plugins/README.md).
```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data mysql]
nuget:Zongsoft.Data.MySql

[plugins zongsoft discussions]
nuget:Zongsoft.Discussions
```

### 2. Prepare the Actual Data and Configuration

Follow the [Discussions database documentation](../../discussions/database/Zongsoft.Discussions.md) and [module deployment manifest](../../discussions/src/Zongsoft.Discussions.deploy). Deploy the complete mapping and plugin, including validators and filters. Configure a named `Discussions` connection under `/Data/ConnectionSettings`, and configure the site and file storage using [the module option file](../../discussions/src/Zongsoft.Discussions.option). Mapping files describe existing structures; loading one does not initialize a database.

### 3. Access Data through Services

Resolve the module services from the configured host and await their data operations. Consume queries with `await foreach`, pass cancellation to the asynchronous methods, and keep the configured site and identity restrictions. An accessor obtained from `IDataAccessProvider.GetAccessor("Discussions")` is owned by its provider; do not dispose it at the end of each request.

Initialize the database, site, users, and identity before using the module. Loading mapping files does not create tables. See the [Discussions usage documentation](../../discussions/README.md) for the module configuration.

<a name="schema"></a>
## Query conditions

Data 8.5.0 (in development) accepts the `ICondition` returned by binding a [Core condition expression](../Zongsoft.Core/README.md). Examples include `Amount - Refund >= 100M`, `Details EXISTS (Quantity > 0)`, `CAST(Code AS Int32) = 12`, `CAST(#COUNT(Details.*) AS Int32) > 1` and `#SUM(Details.Amount WHERE Canceled = false) >= 100M`. Function and conversion support depends on the driver.

Queries and updates use `!Enabled` for logical NOT and `~Flags` for bitwise complement. For example, `(~Flags & 7) = 3` matches `Flags = 4`. The matching development drivers are MsSql 8.4.0, ClickHouse 3.4.0, Influx 1.4.0 and TDengine 3.4.0. Influx rejects bitwise complement. TDengine requires server version 3.4.5.0 or later for `~` and `^`. TDengine only supports `NOT` on predicates. Compare a Boolean field directly with `false`.

In `WHERE`, `HAVING` and update assignments, `&` and `|` apply logic to Booleans and bitwise operations to integers. The engine uses mapped fields, constants and `CAST` results to determine types. Mixing Booleans and integers raises `DataException`. For example, `Enabled & Approved = false` compares a Boolean result, while `Flags & 7 = 3` checks the three low bits of an integer. Only `+` concatenates strings.

In ordinary filters, an aggregate uses a separate subquery over the current entity or one related entity. Related subqueries apply the association keys and mapping constraints. Specify any restrictions on the aggregate in its own `WHERE`. `#COUNT(*)` counts all rows in the current entity. `#COUNT(* WHERE Enabled = true)` counts only matching rows. `#COUNT(Details.*)` counts related rows for each parent. `#COUNT(Details.* WHERE Canceled = false)` counts only active details. Null field values do not reduce the row count. Row counts ignore `DISTINCT`. Use `#COUNT(DISTINCT Details.ProductId)` to count distinct field values. Group filters require grouping keys. In `HAVING`, `#COUNT(*)` counts rows in the current group. Aggregates with fields are limited to local fields, and no aggregate can have its own filter.

Use `await accessor.CountAsync<Sale>("Details.*", criteria)` to count all detail rows matched by the selected sales. Use `Grouping.Group("StoreId").Count("Details.*")` to count them per store. The default column name is `DetailsCount`. Use `Count("Details.*", "Lines")` to specify an alias. Each match counts even if a detail field is null. No matches yield zero. Counting multiple navigations together preserves the parent row count and amount totals.

Related row counts require a single direct navigation with valid association keys. Required, optional and one-to-many relationships are supported. Query criteria filter parent rows. Association keys and mapping constraints determine which related rows match. An empty parent set yields zero without grouping keys and no groups with grouping keys.

Use `DataAggregate.Sum("Details.Amount")` or `Grouping.Group("StoreId").Average("Details.Price")` for fields on a direct collection navigation. Default column names are `DetailsAmountSum` and `DetailsPriceAverage`. Use `Count("Details.Price")` for non-null prices and `Count("Details.Price", true)` for distinct non-null prices. Averages and distinct values cover the entire business group. SQL Server preserves fractional averages for integer fields. When all values are null or no rows match, counts return zero and sums, averages and extrema return null. A parent filter such as `Details EXISTS (...)` selects parent records. Aggregates still include all their details that satisfy the mapping constraints.

For a paged `SELECT DISTINCT` query, the total counts distinct combinations of all projected columns, including nulls. Using `Count("Details.Price", true)` alone applies distinctness only to the price count.

Statistical functions depend on the database dialect. The SQLite driver does not provide median, standard deviation or variance. MySQL and SQL Server do not provide a simple median aggregate. PostgreSQL and TDengine use native percentile functions for median and reject distinct median values. Unsupported statistical functions throw `NotSupportedException`.

## The data schema

The data **schema** is a DSL(**D**omain **S**pecific **L**anguage) that describes which fields are queried or written _(**D**elete/**I**nsert/**U**pdate/**U**psert)_. It looks similar to [GraphQL](https://graphql.org/), but it does not need a server-side GraphQL definition. It is used to choose fields, include navigation properties, and control cascade scopes.

The `schema` argument in a data access method is the schema text.

<a name="schema-syntax"></a>
### Schema Syntax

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

💡 The `Department.Manager` / `Secret` grammar examples below come from the actual [SchemaParserTest](test/SchemaParserTest.cs) fixture and [Core SchemaTest](../Zongsoft.Core/test/unit/Data/SchemaTest.cs). They test parsing, not a Discussions organization module.

<a name="schema-overview"></a>
#### Schema Overview

- Asterisk(`*`): includes all scalar properties. Navigation properties are not included unless you name them explicitly.
- Exclamation(`!`): excludes fields. A bare `!` clears all members at the current level; `!Name` excludes the named property.
- A dot(`.`) joins nested member names. `Department.Manager.Name` is equivalent to `Department{Manager{Name}}`, and dotted paths may be mixed with braces. Whitespace is allowed on both sides of a dot.
- A terminal mapped navigation property automatically includes its scalar properties. Therefore `Department`, `Department.*`, and `Department{*}` produce the same member tree. The `.*` form is terminal and cannot be followed by another path segment.
- A dotted exclusion such as `!Department.Manager.Secret` validates every segment and removes only the target member. `!Department` removes the whole navigation member and is equivalent to `Department{!}`. The `!*` form and `!path.*` are invalid.
- Identifiers are composed of letters, digits, and underscores, must not start with a digit, and are case-insensitive.
- Multiple members are separated by commas(`,`); the sub-schema _（inside the braces）_ uses the same syntax, so nesting is allowed at any depth. Empty comma segments and leading/trailing commas are ignored.
- Whitespace is not allowed inside an identifier, but is allowed between members, after the asterisk, and between an identifier and the sub-schema/sorting/limit tokens, e.g. `Users {*}`、`Users :20`、`* , Users`.
- Whitespace is not allowed inside a limit or right after the colon(`:`); it is not allowed inside the sorting parentheses or a sorting field, but is allowed between sorting fields _（after a comma）_.
- A limit or sorting expression finishes the dotted path. For example, `Departments:10(~Name)` includes the navigation's scalar properties, while `Departments:10.Manager` and `Departments:10(~Name).Manager` are invalid.

<a name="schema-paging"></a>
#### Limit and Sorting

A limit is written after the member name and starts with a colon(`:`). It controls the maximum number of records loaded for a one-to-many member:

| Syntax | Meaning |
| --- | --- |
| omitted | unlimited _（the default）_ |
| `:N` | at most `N` records when `N > 0` |
| `:0` | unlimited |
| `:*` | unlimited |

The parsed limit is an integer. Any value less than or equal to zero means unlimited; canonical schema text omits an unlimited limit. Schema expressions accept only unsigned numbers or `*` after the colon.

Sorting is written after the optional limit and wrapped in parentheses; sorting fields are separated by commas. A `~` or `-` prefix means descending, while a `+` prefix or no prefix means ascending:

```
Users:20(-IsModerator,+UserId){*}
```

Every sorting field may carry its own prefix. `+CreatedTime` is exactly equivalent to `CreatedTime`. If a field is declared more than once, the last declaration determines its direction and position.

<a name="schema-sample"></a>
### Sample description

- **Note:** All scalar properties except `CreatorId` and `CreatedTime`.

	> ```graphql
	> *, !CreatorId, !CreatedTime
	> ```

- **Note:** All scalar properties plus the `Creator` navigation property, including all scalar properties of `Creator`.

	> ```graphql
	> *, Creator{*}
	> ```

	The following forms are equivalent:
	> ```graphql
	> *, Creator
	> *, Creator.*
	> *, Creator{*}
	> ```

- **Note:** All scalar properties plus the `Creator` navigation property, but only `Name` and `Nickname` are loaded for `Creator`.

	> ```graphql
	> *, Creator{Name,Nickname}
	> ```

- **Note:** All scalar properties plus the `Users` collection navigation property _(one-to-many)_, without sorting or a record limit.

	> ```graphql
	> *, Users{*}
	> ```

- **Note:** All scalar properties plus the `Users` collection navigation property _(one-to-many)_, limited to at most 1 record.

	> ```graphql
	> *, Users:1{*}
	> ```

- **Note:** All scalar properties plus the `Users` collection navigation property _(one-to-many)_, limited to at most 20 records.

	> ```graphql
	> *, Users:20{*}
	> ```

- **Note:** All scalar properties plus the `Users` collection navigation property _(one-to-many)_ with an explicitly unlimited record count.

	> ```graphql
	> *, Users:*{*}
	> ```

- **Note:** All scalar properties plus the `Users` collection navigation property _(one-to-many)_, sorted by `IsModerator` descending and `UserId` ascending, then limited to at most 20 records.

	> ```graphql
	> *, Users:20(-IsModerator,+UserId){*}
	> ```

-----

💡 Nested braces can be replaced or mixed with dotted paths. The following expressions produce the same member tree:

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
### Computed Members

An explicitly named member that is not mapped may still be used when the corresponding model defines a public instance property or field with that name. Such a computed member participates in the returned model shape but does not generate a database field. An unknown name that exists in neither the mapping nor the model is invalid. The `*` wildcard includes mapped scalar properties only and never adds computed members automatically.

💡 **Note:** Any mapped inputs required by a computed property must be included explicitly.


<a name="mapping"></a>
## Mapping file

A data mapping file is an XML file with the `.mapping` extension. It defines the metadata for entities, tables, fields, keys, and navigation relationships. **Do not** put all metadata for a large application into one file; each business module should have its own mapping file.

The [Zongsoft.Data.xsd](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Data/Zongsoft.Data.xsd) XML Schema file provides IntelliSense and validation for hand-written mapping files.

The root attribute `schema.name` selects the mapping. A missing or blank name selects the default mapping. The `container.name` attribute specifies the entity and command namespace. In the `Retail.Orders` mapping, the `Order` entity in container `Shop` is named `Shop.Order`. Mapping names are trimmed and matched in full, ignoring case.

Data services request an accessor by module name. The accessor uses the explicit `DataAccessOptions.Mapping` instance first, then a mapping with the accessor name. Only a missing name selects the collection’s default mapping. Entities, commands, base entities and navigation targets must all belong to the selected mapping. Parse schemas with `accessor.Schema` and reuse a parsed schema only with the same root entity.

Plugin hosts collect registered `Mapping.Loader` services. Inject `IServiceProvider<Mapping>` for named lookup. Standalone programs can create a collection for their own directory. The first lookup loads all sources. A failed load can be retried. After a successful load, each name returns the same instance. Create a new collection to reread files.

Create separate entity properties for each mapping. A `port` accepts an entity name, optionally qualified by a namespace, or `Entity:Property`. The property must be declared directly on that entity. Each hop declares its own `port`. A scalar property ends the path.

 A navigation property's `Foreign` identifies its immediate entity. `GetTarget()` follows indirect associations to the final entity. Anchor paths, model properties and dictionary fields resolve subsequent members against that entity. Ordinary queries include its primary key for single-valued navigations. Grouped queries omit automatic key selection. Each constraint must reference a scalar property on the specified principal or foreign entity. An invalid reference prevents the whole collection from loading.

Each anchor in a composite association starts from the same parent entity. For example, `Owner.Id` and `Id` can link to different foreign keys. Anchors cannot depend on one another in a cycle. Single-table updates and updates to related collections cannot write through indirect associations. Multi-table updates and related deletes require each navigation along the path to be writable.

```csharp
var loaders = new Mapping.LoaderCollection(new MetadataFileLoader(directory));
var mapping = loaders.GetMapping("Retail.Orders") ?? throw new InvalidOperationException();
var schema = new SchemaParser(mapping).Parse("Shop.Order", "*", typeof(object));
```

Here `directory` contains the mapping files. Import `Zongsoft.Data.Metadata.Profiles` for `MetadataFileLoader`. Without an application context, the static `Mapping.Loaders` is empty. Look up local mappings through their own collection.

The following is a partial excerpt of the [Discussions mapping](../../discussions/src/Zongsoft.Discussions.mapping); deploy the original complete file, not this shortened fragment.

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

Common mapping elements:

- `entity` maps an application entity to a table. `table` is the physical table name（when omitted it defaults to `namespace_entity`, or the entity name when the namespace is empty; `alias` is also accepted as an alternative to `table`）, `inherits` points to a parent entity, `driver` limits the entity to a specific data driver, and `immutable="true"` makes the entity read-only except for insert operations.
- `property` maps a scalar member to a field. Important attributes include `type`, `field`, `nullable`, `length`, `precision`, `scale`, `default`, `sequence`, `sortable`, and `immutable`. `nullable` defaults to `true` and `immutable` defaults to `false`. With `immutable="true"`, inserts and the insert branch of an upsert can set the column. Updates and the update branch of an upsert ignore caller-supplied values for it.
- `sequence="*"` means the database built-in identity/sequence is used. `sequence="#"` means the Zongsoft default external sequencer is used. `sequence="#Name"` means a named external sequencer; `sequence="#Name@seed/interval"` also specifies the seed and interval; `sequence="#(ParentId)"` means an external sequencer grouped by the specified reference property; `sequence="Entity:Property"` references the sequencer of another entity's property.
- `complexProperty` defines a navigation property. Its `port` points to the target entity, or to a target entity's navigation property such as `ForumUser:User`. `multiplicity` supports `?`（zero-or-one，default）、`!`（exactly one）、`*`（one-to-many）; `link` maps foreign key properties to the current entity（`anchor` specifies the anchor on the current side and defaults to the `port` name when omitted）, and `constraints` add fixed navigation filters（when `actor` is omitted it is inferred from the multiplicity: `Foreign` for one-to-many, otherwise `Principal`）.
- `command` defines a named SQL command or stored procedure. Commands are executed through `ExecuteAsync`, `ExecuteAsync<T>`, or `ExecuteScalarAsync`. `type` supports `text`（default）and `procedure`; `mutability` declares whether the command reads or writes data. It is not merely descriptive metadata: when read/write splitting is configured, the data source selector uses it as the routing basis—`none` selects a readable source, while `delete`、`insert`、`update`、`upsert` select a writable source. The selector does not infer mutability by analyzing the SQL text. The loader parses these enum values case-insensitively, but use lowercase to pass XSD validation.

Use `type="date"` with `DateOnly` and `type="time"` with `TimeOnly` for times of day. Use `DateOnly?` and `TimeOnly?` for nullable properties. Reads by `DbType.Date` and `DbType.Time`, including mapped dictionary entries, return `DateOnly` and `TimeOnly` respectively. Use `TimeSpan` for durations. Precision and range depend on the driver and column definition.

A mapped command with no `mutability` requires a writable source. Specify `mutability="none"` for read-only commands. Use `datetimeoffset` for timestamps with an offset, subject to database support.

Both regular and strict binding honor declared parameter types, including arrays and driver-specific types. A non-null value determines the type only when the type is unspecified or `DataType.Object`. Regular binding matches logical names and ignores undeclared arguments. Pass `new DataExecuteOptions { Strict = true }` to enable additional validation and type conversion. `IDataExecuteOptions.Strict` is independent of the custom entries in `Parameters`.

Strict binding compares names case-insensitively. It rejects unknown or duplicate names, mismatched directions, and values exceeding the declared length. Omitted inputs use the mapped `value` and fail if no default is declared. Explicit `null` and `DBNull.Value` bind a database null. Strict binding rejects null inputs declared with `nullable="false"`. Output and return parameters keep their declared positions. Strict binding reuses a supplied `Parameter[]`. Leave the array entries and parameters unchanged until execution, result enumeration, and output binding have all finished.

[Zongsoft.Data.xsd](Zongsoft.Data.xsd) defines the mapping XML. Use `type="procedure"` and an alias naming an existing stored procedure. Declare output-parameter directions and read the supplied `Parameter` objects after completing the query or ending enumeration and awaiting enumerator disposal.


> **Enable XML IntelliSense for mapping files:**
>
> Copy [Zongsoft.Data.xsd](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Data/Zongsoft.Data.xsd) and [Zongsoft.Data.catalog.xml](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Data/Zongsoft.Data.catalog.xml) to the XML Schemas template directory of **V**isual **S**tudio, for example:
> - **V**isual **S**tudio 2026 _(Enterprise Edition)_ <br />
> 	`C:\Program Files\Microsoft Visual Studio\18\Enterprise\Xml\Schemas`


> Although some developers like generating mapping files, we recommend writing them by hand:
>
> - Data structures and relationships are the foundation of a system. Database tables are their physical form, and mapping files describe how application entities match those tables.
> - Mapping files should be maintained by the system architect or module owner. Settings such as `inherits`, `immutable`, `sortable`, `sequence`, and navigation properties directly affect application code.


<a name="connection"></a>
## Data objects and script probing

Use `IDataAccess.Explorer` to browse the accessor's mapping. Tables and views return a `Tablature`. Named commands and stored procedures return a `Procedure`. Single-object lookups accept qualified names and return `null` for missing objects. Tables and commands may share a name. Anonymous scripts are excluded from named lookups and listings.

`GetTablaturesAsync()` and `GetProceduresAsync()` read only the mapping. The command list includes parameter declarations. Call `GetProcedureAsync(name)` after selecting a command to request metadata for its first result set. A table's `Key` references entries in `Fields` in the order supplied by the mapping.

Composite keys bind in the order of `<member>` elements in `<key>`. Names are case-insensitive. Each XML `<member>` must name a scalar property declared in the same `<entity>`. Loading fails for blank names, navigation properties and properties declared only in another file. When splitting an entity across files, declare only local key members in each file.

Call `entity.SetKey("Store", "Id")` to replace the entire key or `entity.SetKey()` to clear it. Removing a property removes it from the key. If you register another property with that name, declare the full key again to include it. When merging definitions of the same entity, the mapping retains existing key members in order and appends new members in declaration order.

`Model.GetDescriptor<T>()` reads the type's `[Model(Key = [nameof(Store), nameof(Id)])]` declaration. `service.GetDescriptor()` uses the effective entity key in mapping order. If the service model lacks any key member, `HasKey` is `false` and `Key` is empty. Without a mapping, the type declaration applies.

Both probing and execution prefer the default driver's script, then match configured drivers in script registration order. If the selected driver cannot probe, the mapped parameters remain available and `Result` is `null`.

The example uses a configured accessor named `accessor` and a cancellation token named `cancellation`. Write the script in the selected driver's dialect. Execution is a separate operation after registration.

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

Import `Zongsoft.Data.Metadata` for `DataCommandMutability`. `None` declares a read-only operation. `null` means unknown. `Procedure.Mutability` preserves the caller’s or mapping’s declaration. `Script(driver, script, procedure)` throws `ArgumentException` for unknown mutability. Once you know the operation’s effects, you can also call `Script(driver, mutability, script, procedure.Parameters)`.

Each configured driver has one entry in `Probers`. Declare all script parameters with the names, aliases and order required by the driver. Probing uses declarations and native metadata without executing the script. Unresolved types use `DataType.Object`. The binding uses `Alias` for the placeholder and the logical name for caller input. Declare all parameters in a command mapping, including any alias required by the driver. Probing a script can supply a missing physical name. Dynamic probing preserves explicit declarations. The driver can resolve `DataType.Object` and fill in missing length, precision, scale and nullability for compatible types. Explicit `0` and `false` values are preserved. For named commands, the mapping supplies all parameters and probing adds only result fields. Optional attributes include `precision`, `scale` and `nullable`. Setting `Procedure.Parameter.DefaultValue = null` explicitly supplies a database null default, represented by `DBNull.Value` on a command parameter. Omitting the initializer leaves the default unspecified.

A null `Result` means the schema is unknown. An empty collection confirms that there is no tabular result. A query returning zero rows can still have columns. Use aliases to make column names nonempty and unique under case-insensitive comparison. If probing fails, keep the draft script and avoid applying previous columns to it.

SQL Server, SQLite and DuckDB can provide parameter and result metadata. PostgreSQL uses your parameter declarations to describe fields. [MySQL](drivers/mysql/README.md#script-probing), ClickHouse, TDengine and InfluxDB preserve the declarations and mutability and return a null `Result`. See the [driver documentation](#drivers) for limitations.

## Command interceptors

Use `accessor.Interceptors.Add(new QueryInspector())` for a single accessor. Register globally with `DataEnvironment.Interceptors.Add(...)` or mount a plugin at `/Workbench/Data/Interceptors`. Requests can share the accessor. Pass the registered instance to `Remove`. In-flight commands keep their original interceptor list.

The data engine owns the command, reader, connection and transaction. Read the information you need during the callback. For later use, keep the field descriptions or redacted log entries.

This interceptor inspects the command text, parameter names and result columns. Read bound input values from `parameter.Value`. Redact sensitive text and values before logging.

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

Import `Zongsoft.Data` and call `reader.GetFieldsAsync(cancellation)` in `OnFetchingAsync` to describe the current result. The extension preserves column order and duplicate names, leaves the reader open and in position, and leaves `Procedure.Result` unchanged. Alias unnamed columns. Session readers use the driver’s column converter. Wait for schema retrieval to finish before reading rows, switching results or closing the reader. To supply your own, call `reader.GetFieldsAsync(converter, cancellation)`. Return `column.ToField(type)` to specify a type or `null` to use the default mapping.

- `OnExecutingAsync` runs after binding in registration order, global first. Each instance runs once. Make command changes here, preserving write behavior and result shape. Register synchronous callbacks with `OnReady` only during `OnExecutingAsync`. These callbacks inspect the final command in registration order. Leave the command unchanged in these callbacks.
- `OnFetchingAsync` runs before the first business row, even for empty results. `OnFetchedAsync` runs in reverse order at the end of the result or on early disposal. A nested query in the same transaction can buffer the current result. Subsequent interceptors can still inspect its original columns. Leave the reader open and in position. Scalars, ordinary writes and internal page counts skip these callbacks.
- `OnExecutedAsync` runs in reverse order after reader cleanup and output binding. Deferred queries run during enumeration. Dispose the enumerator on early exit. Read scalar results from the operation's `Context`. A successful command may still be rolled back.
- A failing entry callback stops further execution. On command, read or output failure, interceptors that completed entry receive `OnErrorAsync` in reverse order. Reverse callbacks continue after a failure. Multiple failures propagate together. A failing success notification does not trigger another round of error callbacks.
- `Statistics` reports affected rows, rows read, whether the reader reached the end and timing. Unknown counts are null. When using `DataSession.Build` directly, `RecordsRead` counts rows across results and `IsExhausted` describes the current result. If an asynchronous row read, result change, field read or schema request fails, closing the reader invokes `OnErrorAsync`. `Duration.Elapsed` adds `Execution` and `Fetching`, excluding time the consumer spends processing rows. Interception covers commands built by the session. Native operations such as direct bulk imports fall outside this scope.

## Connection Settings

Connection settings follow the [Core settings contract](../Zongsoft.Core/docs/settings.md). `Value` contains explicit driver parameters and extension properties such as `CircuitBreaker.Duration`. Database drivers create provider options through `GetOptions()`; pass those native options or their connection string to the provider, rather than the complete framework `Value`.

Each database connection-settings driver registers its ADO.NET factory under its driver name during initialization. Use `DbProviderFactories.GetFactory(settings.Driver.Name)` to retrieve it. The factory exposes the operations supported by its provider. Reading a configuration table with `DatabaseConfigurationProvider` requires synchronous queries and a command builder that quotes identifiers.

Use `DataAccessProvider.Instance.TryGetAccessor(name, out var accessor)` to require a named source. Matching ignores case and includes members with the `name#` prefix. A missing name returns `false`. Invalid settings raise an exception. `GetAccessor` allows fallback to the default connection. The provider owns shared accessors. Acquire one again after configuration changes. For an independent lifetime, supply a nonempty set of connections and use `await using var accessor = DataAccessProvider.Instance.Create(name, options);`.

An ambient transaction pins a writable source on first access. Subsequent requests must be able to reuse that source and driver. Clearing or copying `TransactionContext.Parameters` cannot reset the session or transfer it to another transaction. A separate accessor or an incompatible request throws `DataException` before execution.

An unnamed accessor uses the default connection group name. A requested module name is preserved even when the connection falls back to the default group. A group containing only `Orders#A` and `Orders#B` matches `Orders`. The `Mode` setting controls read and write routing. Use `TryGetAccessor(name, out var accessor, mapping)` to require a matching group with a specific mapping. Shared accessors are distinguished by logical name and mapping instance.

The connection name is resolved by [DataAccessProviderBase](../Zongsoft.Core/src/Data/DataAccessProviderBase.cs). Discussions requests its module name; configure that name explicitly instead of accidentally falling back to another module's default connection.

Use the following configuration shape with deployment-supplied values. `REPLACE_WITH_*` marks required environment values, not a shipped account or database.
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

For read/write separation, use `accessor#source`. `DataAccessMode` describes routing. Use `r`, `read` or `readonly` for `Read`, `w` or `write` for `Write`, and `*`, `all`, `both`, `read+write` or `write+read` for `All`. Reads in a transaction use the writable route. See [DataSourceSelector](src/Common/DataSourceSelector.cs) and the [MySQL driver](drivers/mysql/README.md).

<a name="usage"></a>
## Usages

All data operations go through the [`Zongsoft.Data.IDataAccess`](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Core/src/Data/IDataAccess.cs) interface in [Zongsoft.Core](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Core). It supports these operations:

- `ValueTask<int> CountAsync(...)`
- `ValueTask<TValue?> AggregateAsync(...)`
- `ValueTask<bool> ExistsAsync(...)`
- `IAsyncEnumerable<T> ExecuteAsync<T>(...)` `ValueTask<object> ExecuteScalarAsync(...)`
- `ValueTask<int> ImportAsync(...)`
- `ValueTask<int> DeleteAsync(...)`
- `ValueTask<int> InsertAsync(...)` `ValueTask<int> InsertManyAsync(...)`
- `ValueTask<int> UpdateAsync(...)`
- `ValueTask<int> UpsertAsync(...)` `ValueTask<int> UpsertManyAsync(...)`
- `IAsyncEnumerable<T> SelectAsync<T>(...)`

💡 Examples use the [Discussions models](../../discussions/src/Models/Thread.cs) and [mapping](../../discussions/src/Zongsoft.Discussions.mapping) to illustrate the current asynchronous API. They run inside a composed module service; siteId and userId are validated identity values. Import Zongsoft.Collections for the awaitable FirstOrDefault extension. Await scalar and write operations, consume query results with await foreach, and pass cancellation tokens as the last positional argument.

<a name="operand"></a>
### Operand

Operands can be used in conditions (`Condition`) and in values written to fields. The main operand types are:
- Constant operand `ConstantOperand<T>`
- Field operand `FieldOperand`
- Function operand `FunctionOperand`
- Aggregation operand `AggregateOperand`
- Unary operand `UnaryOperand`, including:
> - `!` logical `NOT`
> - `~` bitwise `NOT`
> - `-` arithmetic negation
- Binary operand `BinaryOperand`, including:
> - `+` addition
> - `-` subtraction
> - `*` multiplication
> - `/` division
> - `%` remainder
> - `&` bitwise or logical `AND`
> - `|` bitwise or logical `OR`
> - `^` bitwise or logical `XOR`

#### Examples

[ThreadService.OnGet](../../discussions/src/Services/ThreadService.cs) increments the persisted view count after its access checks. The following example expresses that operation with the asynchronous API:
```csharp
await this.DataAccess.UpdateAsync<Thread>(new
{
	TotalViews = Operand.Field(nameof(Thread.TotalViews)) + 1,
	ViewedTime = DateTime.Now,
}, Condition.Equal(nameof(Thread.ThreadId), thread.ThreadId));
```

`Operand.Field` refers to the stored value; `+ 1` is evaluated by the database rather than by a client-side read/modify/write loop. Keep the surrounding authorization and history handling when reading this service.

For operator precedence without a database, [OperandTest.Test1](../Zongsoft.Core/test/unit/Data/OperandTest.cs) constructs the expression below and checks its tree. These constants are test inputs, not an order-processing application:
```csharp
Operand a = Operand.Constant(1);
Operand b = Operand.Constant(2);
Operand c = Operand.Constant(3);
Operand d = Operand.Constant(4);
Operand e = Operand.Constant(5);

var expression = (a + b) * (c - d) / e;
```

Function and aggregate operands are defined by [Operand](../Zongsoft.Core/src/Data/Operand.cs); database support depends on the selected driver.

<a name="condition"></a>
### Condition

`Condition` represents predicates for queries and writes. Combine conditions with `&` and `|`; keep authorization constraints outside any business `OR` group.

The actual [ForumService.GetThreads](../../discussions/src/Services/ForumService.cs) starts with:
```csharp
var criteria =
	Condition.Equal(nameof(Thread.ForumId), forumId) &
	Condition.Equal(nameof(Thread.Visible), true);
```

The method then excludes the separately loaded topmost threads on the first page before calling `SelectAsync<Thread>`. See the complete method for paging behavior.

Search DTOs are also real models: [ThreadCriteria in Thread.cs](../../discussions/src/Models/Thread.cs) declares nullable fields and a `Range<DateTime>?` time range; its `Title` property uses `[Condition(ConditionOperator.Like)]`. [ThreadService](../../discussions/src/Services/ThreadService.cs) selects that type with `[DataService(typeof(ThreadCriteria))]`. Do not redefine a different DTO with the same name. The Core [Criteria](../Zongsoft.Core/src/Data/Criteria.cs) API supplies parsing and transformation.

<a name="usage-query"></a>
### Query operation

<a name="usage-query-1"></a>
#### Basic query

- By default, all scalar fields are returned. Use the `schema` argument to choose a smaller field set.
- Queries return IAsyncEnumerable<T>. Preparation starts on invocation; database rows are read during await foreach. Use await query.FirstOrDefault(cancellation) to obtain the first row.

**Note:** Queries are not paged by default. Prefer streaming or explicit paging and limit the number of records materialized in memory.

```csharp
// Query all scalar fields that match the condition(lazy loading).
var threads = this.DataAccess.SelectAsync<Thread>(
	Condition.Equal("SiteId", siteId) &
	Condition.Equal("Visible", true));

// Query one entity and load only selected fields.
var forum = await this.DataAccess.SelectAsync<Forum>(
	Condition.Equal("SiteId", siteId) &
	Condition.Equal("ForumId", 100),
	"SiteId,ForumId,Name,Description,CoverPicturePath").FirstOrDefault();
```

<a name="usage-query-exists"></a>
#### Exists and aggregate query

Use `ExistsAsync` when you only need to know whether a row exists. Use `CountAsync`, `SumAsync`, `AverageAsync`, `MaximumAsync`, `MinimumAsync`, `MedianAsync`, `DeviationAsync`, or `VarianceAsync` extension methods when you only need aggregate values.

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
#### Scalar value query

Scalar queries return a single field value. They avoid loading unused fields and avoid the cost of populating a full entity.

**Call description:**

1. Set the generic type to the field type, or to a type that the field can be converted to;
2. Specify the entity name with the method's `name` argument _（it must be the qualified name registered in the mapping file, i.e. `container.entity`; when the container name is empty, the bare entity name can be used — `Discussions.UserProfile` below is the qualified name from the forum module's mapping file）_;
3. Specify exactly one property name with the method's `schema` argument.

```csharp
var email = await this.DataAccess.SelectAsync<string>("Discussions.UserProfile",
	Condition.Equal("UserId", userId),
	"Email" // Load only the Email field, which is a string.
).FirstOrDefault();

/* Return a scalar value set(IAsyncEnumerable<uint>) */
var counts = this.DataAccess.SelectAsync<uint>("Discussions.History",
	Condition.Equal("UserId", userId),
	"ViewedCount" // Load only the ViewedCount field.
);
```

<a name="usage-query-3"></a>
#### Multi-field Query

[ThreadService.SetMostRecentThreadAsync](../../discussions/src/Services/ThreadService.cs) loads only the author fields needed to update the forum's latest-thread summary. This asynchronous example uses the `UserProfile` model:
```csharp
var userId = data.GetValue(p => p.CreatorId, this.Principal.Identity.GetIdentifier<uint>());
var user = await this.DataAccess.SelectAsync<UserProfile>(
	Condition.Equal(nameof(UserProfile.UserId), userId),
	$"{nameof(UserProfile.UserId)}," +
	$"{nameof(UserProfile.Name)}," +
	$"{nameof(UserProfile.Nickname)}," +
	$"{nameof(UserProfile.Avatar)}").FirstOrDefault();
```

`data` is the method's `IDataDictionary<Thread>` argument. The example shows the field selection; the complete service also performs authorization and related updates. Dictionaries and `ExpandoObject` are also supported for scalar projections; see [DictionaryPopulatorProvider](src/Common/DictionaryPopulatorProvider.cs). Navigation population requires a model-shaped target; do not expect nested navigation objects in dictionary projections.

<a name="usage-query-4"></a>
#### Paging query

Pass a `paging` argument to [`SelectAsync`](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Core/src/Data/IDataAccess.cs) to run a paged query. See [`Paging`](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Core/src/Data/Paging.cs) for the available options.

```csharp
// Page 2, 25 rows per page.
var paging = Paging.Page(2, 25);

var threads = this.DataAccess.SelectAsync<Thread>(
	Condition.Equal(nameof(Thread.SiteId), siteId) &
	Condition.Equal(nameof(Thread.ForumId), 100),
	paging
);

/*
 * After enumeration starts and Paginated completes, the paging object contains the result summary:
 * paging.Count is the total page count.
 * paging.Total is the total row count.
 */
```

<a name="usage-query-5"></a>
#### Sorting query

Pass `Sorting` values to [`SelectAsync`](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Core/src/Data/IDataAccess.cs) to order the result. See [Sorting](https://github.com/Zongsoft/framework/blob/main/Zongsoft.Core/src/Data/Sorting.cs) for details.

```csharp
var threads = this.DataAccess.SelectAsync<Thread>(
	Condition.Equal(nameof(Thread.SiteId), siteId) &
	Condition.Equal(nameof(Thread.ForumId), 100),
	Paging.Disabled, /* Disable paging for this query. You can pass a Paging object instead. */
	Sorting.Descending("TotalViews"),   // 1.Descending for TotalViews
	Sorting.Descending("TotalReplies"), // 2.Descending for TotalReplies
	Sorting.Ascending("CreatedTime")    // 3.Ascending for CreatedTime
);
```

<a name="usage-query-6"></a>
#### Navigation properties

Navigation(complex) properties are included through the `schema` argument. They support one-to-one, one-to-zero-or-one, and one-to-many relationships, and can be nested.

<a name="usage-query-7"></a>
##### One-to-One

```csharp
/*
 * 1) Thread.Post is a one-to-one navigation property associated with Post.
 *    In the mapping file this is multiplicity="!", so the generated SQL uses INNER JOIN.
 *
 * 2) Thread.MostRecentPost is a zero-or-one navigation property associated with Post.
 *    In the mapping file this is multiplicity="?", so the generated SQL uses LEFT JOIN.
 */
var thread = await this.DataAccess.SelectAsync<Thread>(
	Condition.Equal("ThreadId", 100001),
	"*,Post{*},MostRecentPost{*}"
).FirstOrDefault();
```

<a name="usage-query-8"></a>
##### One-to-Many

```csharp
/*
 * 1) ForumGroup.Forums is a one-to-many navigation property.
 *    In the mapping file this is multiplicity="*", so the navigation property is loaded by a separate SQL query.
 *
 * 2) Both one-to-one and one-to-many navigation properties can be nested.
 *
 * Note: * means all scalar properties only. Navigation properties must be named explicitly.
 */
var groups = this.DataAccess.SelectAsync<ForumGroup>(
	Condition.Equal("SiteId", siteId),
	"*,Forums{*, Moderators{*}, MostRecentThread{*, Creator{*}}}"
);
```

<a name="usage-query-9"></a>
##### Navigation constraint

For one-to-many navigation properties, you often need to filter the child collection. This is called a navigation constraint.

> A forum(`Forum`) has many forum members(`ForumUser`). Moderators are a subset of those forum members, and this subset is defined with `complexProperty/constraints` in the mapping file.
>
> In the example below, the `Users` navigation property of [Forum](https://github.com/Zongsoft/discussions/blob/main/src/Models/Forum.cs) represents all forum members, while `Moderators` represents only the members whose `IsModerator` field is `true`.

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

		<!-- Constraints of navigation property -->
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
##### Navigation springboard

Sometimes a navigation property should return the target of another navigation property on the associated entity. The `Moderators` property above is such a case:

1. Use the colon syntax in the `port` attribute. The left side is the associated entity name, and the right side is the navigation property to jump to.

2. Add constraints to decide which associated rows are included.

> Note: A moderator does not need to expose the forum member's `Permission` field. Returning [`UserProfile`](https://github.com/Zongsoft/discussions/blob/main/src/Models/UserProfile.cs) is simpler than returning `ForumUser` and then reading `ForumUser.User`. Therefore `Moderators` uses `port="ForumUser:User"`.
>
> Compare the `Users` and `Moderators` property types in the [Forum](https://github.com/Zongsoft/discussions/blob/main/src/Models/Forum.cs) class. This member excerpt preserves the nested `Forum.ForumUser` type; constructors, equality methods, and unrelated members are omitted:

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

// moderator is UserProfile (the navigation hop returns UserProfile directly, so just list its scalar properties).
foreach(var moderator in forum.Moderators)
{
	Console.Write(moderator.Name);
	Console.Write(moderator.Email);
	Console.Write(moderator.Avatar);
}

// member is ForumUser; its User navigation property leads to UserProfile.
foreach(var member in forum.Users)
{
	Console.Write(member.Permission);

	Console.Write(member.User.Name);
	Console.Write(member.User.Email);
	Console.Write(member.User.Avatar);
}
```

<a name="usage-query-11"></a>
#### Group Queries

[Grouping](../Zongsoft.Core/src/Data/Grouping.cs) describes grouping keys, aggregate functions and result aliases. It is separate from row paging and sorting.

Discussions defines per-forum counters on [Forum](../../discussions/src/Models/Forum.cs), but it does not define a `ForumStatistic` projection or a grouped statistics service. Its real workflow updates those counters in [ThreadService.SetMostRecentThreadAsync](../../discussions/src/Services/ThreadService.cs) and [PostService](../../discussions/src/Services/PostService.cs). Read that workflow before adding a separate aggregate query: stored counters and on-demand aggregates have different cost and consistency characteristics.

For grouping support itself, follow the `IDataAccess.SelectAsync` overloads accepting `Grouping` in [the public contract](../Zongsoft.Core/src/Data/IDataAccess.cs), and the selected [database driver](#driver). Choose fields from the actual mapping and a result shape matching the keys/aliases; there is no preinstalled forum statistics command to call.

<a name="usage-query-12"></a>
### Navigation condition

Navigation conditions filter by fields on associated entities.

```csharp
/*
 * Query history records whose related thread is valued,
 * and whose first or most recent view time is within the last 30 days.
 */
var histories = this.DataAccess.SelectAsync<History>(
	Condition.Equal("Thread.IsValued", true) & /* Navigation condition */
	(
		Condition.Between("FirstViewedTime", DateTime.Today.AddDays(-30), DateTime.Now) |
		Condition.Between("LastViewedTime", DateTime.Today.AddDays(-30), DateTime.Now)
	)
);

/* Same query, using Range.Timing to build the time range. */
var histories = this.DataAccess.SelectAsync<History>(
	Condition.Equal("Thread.IsValued", true) & /* Navigation condition */
	(
		Condition.Between("FirstViewedTime", Range.Timing.Last(30, 'D')) |
		Condition.Between("LastViewedTime", Range.Timing.Last(30, 'D'))
	)
);
```


<a name="usage-query-13"></a>
#### Subquery Filtering

[ThreadService.GetIsModeratorCriteria](../../discussions/src/Services/ThreadService.cs) uses a real navigation subquery to check forum membership:
```csharp
return Condition.Exists("Forum.Users",
	Condition.Equal(nameof(Forum.ForumUser.UserId), this.Principal.Identity.GetIdentifier<uint>()) &
	Condition.Equal(nameof(Forum.ForumUser.IsModerator), true));
```

`Approve`, `Visible` and other restricted methods combine this predicate with the target thread condition. For a more complex `OR` expression, read [ForumService.OnValidateAsync](../../discussions/src/Services/ForumService.cs): it calls the base validation first, then applies the whole visibility expression with `criteria.And(...)`.

🚨 Do not rewrite this as `siteCondition & publicCondition | privateCondition`: the second branch would no longer be constrained by `siteCondition`. Retain the [module validator](../../discussions/src/Data/DataValidator.cs) and service authorization when adapting these excerpts.

<a name="usage-query-14"></a>
#### Type conversion

Use a type converter when a database field type cannot be directly converted to the entity property type.

For example, the `Tags` field in the `Thread` table is `nvarchar`, but the `Tags` property of the [Thread](https://github.com/Zongsoft/discussions/blob/main/src/Models/Thread.cs) model is a **string array**. Reading and writing this property requires custom conversion. See [TagsConverter](https://github.com/Zongsoft/discussions/blob/main/src/Models/TagsConverter.cs) and the `Tags` property on [Thread](https://github.com/Zongsoft/discussions/blob/main/src/Models/Thread.cs).


<a name="usage-execute"></a>
### Execute operation

`ExecuteAsync` runs a named `command` defined in a mapping file. Use it for SQL statements, stored procedures, and commands that do not naturally map to one entity operation. The declared `mutability` is the data source selector's basis for read/write routing: `mutability="none"` selects a readable source, while `insert`, `update`, `delete`, and `upsert` select a writable source; the selector does not inspect the SQL script to determine this. A command without an explicit `mutability` is treated as writable _（`Delete|Insert|Update`）_. In code, `accessor.Mapping.Commands.Add(name)` defaults to `None`. Specify the appropriate `DataCommandMutability` for writes.

`accessor.Mapping.Commands.Script(driver, mutability, script)` caches anonymous commands separately for each combination of driver, script and `mutability`. Omitting the flag defaults to read-only. Specify it for writes and use the returned command’s `QualifiedName` when executing it.

Omit parameter declarations or pass an empty collection to retrieve a registered command. A nonempty list must match the original count, order, names, types, lengths, directions, aliases and defaults. SQL placeholder spelling must match exactly. With an alias, the alias is case-sensitive and the logical name is case-insensitive. Without an alias, the declared name is the placeholder and must match the original spelling. Execution arguments still match logical names case-insensitively. `DateTime` defaults must match in ticks and `Kind`. `DateTimeOffset` defaults must denote the same instant with the same offset. `Single` and `Double` defaults must match bit for bit. `Decimal` defaults must have the same value, scale and sign. Other defaults use `object.Equals`. If equal objects bind to different database values, supply them as execution parameters. A `null` element in the declaration list raises `ArgumentException`.

Use the declared logical name for both inputs and outputs. When a name or alias is `?`, the engine numbers anonymous placeholders in order as `p1`, `p2` and so on. For example, if the first anonymous placeholder has the name `Amount` and the alias `?`, use `@p1` in SQLite SQL and `Amount` in the call. Physical parameter names in one command, including generated names, must be unique ignoring case. This rules out using `@A` and `@a` together even on case-sensitive databases. Parameters supplied by a custom statement builder retain their values when the caller passes undeclared arguments.

`Script` throws `InvalidOperationException` if declarations conflict, the cached command type is no longer `Text`, or the script or mutability has changed. If parameter enumeration and enumerator disposal both fail, `AggregateException` preserves distinct failures in order. The same exception instance thrown twice propagates only once. Leave shared command metadata unchanged during registration and execution. Supply values that vary between calls as execution parameters.

When a before or after callback supplies a custom asynchronous result, `ExecuteAsync<T>` awaits enumerator disposal on completion or early exit. If reading and disposal both fail, `AggregateException` preserves the read failure first and the disposal failure second. This also applies when the read is canceled.

Each enumeration of the sequence returned by `ExecuteAsync<T>` starts a new operation. Writable commands buffer and return only the first result set. Before committing, the engine reads all remaining result sets, copies output parameters and releases the command. Post-execution callbacks and the caller share the first result buffer. For `object` or `dynamic`, the default mapping returns the raw first column of each row, including `DBNull.Value` for SQL nulls. For large read-only queries, set `mutability="none"` to stream rows.

A failure while executing a later statement or reading its rows fails the writable command. An independent session with database transactions enabled requests rollback. With an ambient transaction, explicitly roll back the root after a failure or cancellation. Stopping or cancelling enumeration after an independent session commits cannot undo the write.

When constructing `DataExecuteContext` directly for a non-query, use `isScalar: false` and `resultType: null`. Specifying `typeof(object)` for a non-scalar command requests a result set.

Discussions currently uses entity operations rather than mapped forum-statistics commands. There is no deployed `Forum.GetStatistics` or `Forum.RefreshStatistics` in its mapping. Do not invoke those names.

[Zongsoft.Data.xsd](Zongsoft.Data.xsd) defines the mapping XML. Use `type="procedure"` and an alias naming an existing stored procedure. Declare output-parameter directions and read the supplied `Parameter` objects after completing the query or ending enumeration and awaiting enumerator disposal.

<a name="usage-delete"></a>
### Delete operation

This fragment uses the real [Post model](../../discussions/src/Models/Post.cs), with caller-supplied `postId` and an authorized `userId`; it is not an excerpt of the Discussions deletion service. Use that service in application code so its authorization and attachment-cleanup workflow remain active.

```csharp
await this.DataAccess.DeleteAsync<Post>(
	Condition.Equal("Visible", false) &
	Condition.Equal("CreatorId", userId) &
	Condition.Equal("PostId", postId)
);
```


<a name="usage-delete-cascade"></a>
#### Cascade deletion

Cascade deletion can delete child records associated through zero-or-one, one-to-one, or one-to-many navigation properties.

```csharp
await this.DataAccess.DeleteAsync<Post>(
	Condition.Equal("PostId", 100023),
	"Votes"
);
```


#### Restricting deletion of referenced records

Declare `behaviors="restricts"` on the referencing entity's navigation to its target:

```xml
<entity name="QuoteRecord" table="Futures_Quote">
	<property name="ContractId" type="uint" nullable="false" />
	<complexProperty name="Contract" port="Contract" immutable="true" behaviors="restricts">
		<link port="ContractId" />
	</complexProperty>
</entity>
```

Place this declaration in the same mapping container as Contract. Existing quote records prevent both direct and cascading deletion of their contract. The engine throws `DataConstraintException` with `Kind = ForeignKey`, identifying the target table, referencing table, and related columns or navigation anchor paths. A batch does not supply an individual conflicting key value. Any referenced target causes the entire delete operation to be rejected. Including the referencing records in the same schema does not bypass the restriction; delete those records in a separate operation first.

Combine behaviors with commas, for example `principal,restricts`. `principal` retains its principal-side meaning and does not automatically enable cascading updates or deletions. The delete schema explicitly selects cascade navigations; all child records matching each association are deleted. Omitted navigations do not cascade automatically.

Navigation `immutable` defaults to `false`. When true, it permits reads only and prohibits inserts, updates, upserts, and deletions through that navigation. It can still declare `restricts`. Immutable entities allow reads and inserts but prohibit updates, upserts, and deletions. Checks use the actual statement operation and target tables, including cascade targets and sequence link writebacks; an outer insert operation cannot update or upsert an immutable target.

Reference checks use the current delete's writable data source; both sides must be queryable there. This capability reuses application deletion rules. It does not validate references on insert, update, or import, and does not intercept named SQL commands. Database foreign keys and transactions remain responsible for concurrent consistency and atomicity. Execution failures propagate through the existing exception mechanism.

<a name="usage-insert"></a>
### Insert operation

```csharp
await this.DataAccess.InsertAsync("Discussions.Forum", new {
	SiteId = siteId,
	GroupId = 100,
	Name = forumName
});
```

<a name="usage-insert-options"></a>
#### Insert options

`DataInsertOptions` controls insert-only behaviors:

- `IgnoreConstraint()` ignores database constraint conflicts, such as duplicate primary keys or unique keys. The failed row is skipped instead of throwing a conflict exception.
- `Sequence(...)` controls how sequence fields are generated. Use `DataSequenceBehavior.Never` when the value is supplied by the caller and should not be generated.
- `Return(...)` asks the database to return generated values when the current driver supports returning values.
- `SuppressValidator()` disables validators registered for this insert operation.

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


If you also provide a value for a sequence field, chain the sequence option:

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
#### Associated insertion

Related one-to-one and one-to-many navigation values can be inserted together.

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
### Import operation

For a non-null input stream, `DataServiceBase<TModel>.ImportAsync` checks `CanImport` before authorization. It defaults to `CanInsert` and can be overridden independently. Disabled imports throw `InvalidOperationException`. Enabled imports still require authorization.

`ImportAsync` is used for bulk data import. Pass the target entity name, the data collection, and the member list that should be imported.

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

Use `DataImportOptions.IgnoreConstraint()` when duplicated rows should be skipped during import. It can be chained with `Parameter(...)` when filters or services need operation-level flags:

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
### Update operation

```csharp
var user = Model.Build<UserProfile>();

user.UserId = 100;
user.Name = name;
user.Nickname = nickname;
user.Gender = Gender.Male;

await this.DataAccess.UpdateAsync(user);
```


<a name="usage-update-dynamic"></a>
#### Anonymous class

The value to write can be an anonymous object, dynamic object _(`ExpandoObject`)_, or dictionary _(`IDictionary`, `IDictionary<string, object>`)_.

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
#### Exclude fields

Use `schema` to choose the fields to update, or to exclude fields.

```csharp
/*
 * Only Name and Gender are updated.
 * Other fields are ignored even if their values changed.
 */
await this.DataAccess.UpdateAsync<UserProfile>(
	user,
	"Name, Gender"
);

/*
 * * allows all fields, but CreatorId and CreatedTime are excluded.
 * Even if user contains values for these two properties, no SET clauses are generated for them.
 */
await this.DataAccess.UpdateAsync<UserProfile>(
	user,
	"*, !CreatorId, !CreatedTime"
);
```

<a name="usage-update-complex"></a>
#### Associated Updates

The thread and content-post models can be updated in one asynchronous operation:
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

`GetIsModeratorCriteria()` is the private helper in the same class, shown under [subquery filtering](#usage-query-13). The schema `*,Post{Approved}` explicitly includes the post's approval field. Do not remove the moderator predicate or the module's validator. One-to-many associated writes use upsert semantics; the exact SQL belongs to the selected driver.

<a name="usage-upsert"></a>
### Upsert Operations

Upsert inserts a row when its key does not exist and updates it when it does. Browsing history can use the user/thread composite key, record `LastViewedTime`, and increment `ViewedCount`.


For the upsert contract and driver restrictions, see [IDataAccess](../Zongsoft.Core/src/Data/IDataAccess.cs), [DataUpsertOptions](../Zongsoft.Core/src/Data/DataUpsertOptions.cs) and the selected driver's README. Key matching, sequence generation, defaults on insertion and updates to existing rows must be considered separately.

<a name="usage-returning"></a>
### Returning values

Delete, insert, update, and upsert options can request returned values from the database provider. This is useful for deleted file paths, identity values, generated values, and updated counters. The feature is available only when the current driver supports returning values.

Returned rows describe the primary entity; the affected-row count can also include associated writes. Results are appended to the existing options after all statements succeed and before the completion callbacks. An owned transaction must commit first; within a caller-owned transaction, returned values remain provisional until the caller commits. Execution failures or cancellation before commit do not append rows. Row order is unspecified. Configure returning options and columns before the operation and keep them unchanged during execution.

SQL Server and PostgreSQL 18 or later support both older and newer update values. SQLite and DuckDB provide newer update values and older delete values; unsupported older update/upsert columns are absent (`TryGetValue` returns `false`). Associated updates on SQLite and DuckDB cannot also assign link anchors. MySQL supports update/delete returning under the [driver's transaction and key requirements](drivers/mysql/README.md#returning-values).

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

For simple counters, the `IncreaseAsync` and `DecreaseAsync` helpers wrap this pattern:

```csharp
var totalViews = await this.DataAccess.IncreaseAsync<Thread>(
	nameof(Thread.TotalViews),
	Condition.Equal(nameof(Thread.ThreadId), threadId));
```

The following adaptation uses the real PostAttachment model to inspect returned IDs only; it does not implement file deletion:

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

Service or access filters can request their own result projection through `IDataMutateContextBase.Returning`, without changing `context.Options.Returning`. Add columns before execution, then read `context.Returning.Rows` in the completion callback. The caller's Returning object, column order and kinds remain unchanged, including a null Returning; caller rows still accumulate only its requested fields. The context contains only the current operation's rows. Requests shared by multiple filters are deduplicated by column name and kind.

```csharp
// Before an update, in a service or access filter:
context.Returning.Columns.Append("UserId", ReturningKind.Newer);
context.Returning.Columns.Append("Name", ReturningKind.Newer);

// After successful completion:
var records = context.Returning.Rows.ToDictionaries<UserModel>(ReturningKind.Newer).ToArray();
```

Here `context` is a `DataUpdateContextBase`; `UserModel` is the application's mapped model. These are required requests: an unsupported kind or unmapped/non-simple field is rejected, and incomplete returned rows fail before the session commits. This does not change the existing behavior for unsupported caller-requested kinds. Driver restrictions, including MySQL's primary-key-update restriction, apply to the combined projection. Completion callbacks run once per access operation after all its batches and subordinate statements succeed; only the main entity contributes returned rows. An ambient transaction remains controlled by its caller.

<a name="usage-options"></a>
### Options, events, and transactions

Every data access method accepts an option object. Options are intentionally small, but they are important because validators, filters, events, and service hooks all receive the same option instance.

Common option members:

| Option member | Applies to | Description |
| --- | --- | --- |
| `Parameter(...)` / `new DataXxxOptions(parameters)` | All option types | Adds operation-level parameters. These parameters are for validators, filters, callbacks, and service hooks. They are not SQL parameters; mapped commands use `IEnumerable<Parameter>` for SQL/stored procedure parameters. |
| `SuppressValidator()` | Select, Exists, Aggregate, Delete, Insert, Update, Upsert | Skips registered data validators for this operation. Use it only when the caller has already enforced the scope or the operation is an internal maintenance operation. |
| `Return(...)` | Delete, Insert, Update, Upsert | Requests returned values. Insert returns newer values; delete returns older values; update/upsert can request `ReturningKind.Newer` or `ReturningKind.Older`. |
| `IgnoreConstraint()` | Insert, Import, Upsert | Skips rows that conflict with database constraints when the driver supports it. |
| `Sequence(...)` | Insert, Upsert | Controls sequence generation for sequence fields. |

Read option members:

| Option | Description |
| --- | --- |
| `DataSelectOptions.Distinct()` | Generates a distinct query. It is especially useful for scalar or small projection queries. |
| `DataSelectOptions.SuppressLazy(false)` | Suppresses lazy loading of navigation collections. Pass `true` when the query should also be distinct. |
| `DataExistsOptions.SuppressValidator()` | Runs an existence check without validators. |
| `DataAggregateOptions.SuppressValidator()` | Runs a count/sum/aggregate query without validators. |

Write option members:

| Option | Description |
| --- | --- |
| `DataInsertOptions.Sequence(DataSequenceBehavior.Auto)` | Uses the provided sequence value when present; otherwise generates one. This is the default behavior. |
| `DataInsertOptions.Sequence(DataSequenceBehavior.Alway)` | Always lets the sequencer generate the value. |
| `DataInsertOptions.Sequence(DataSequenceBehavior.Never)` | Never generates the sequence value; use the value supplied by the caller. |
| `DataUpdateOptions.SuppressValidator(UpdateBehaviors.PrimaryKey)` | Allows primary key fields to be included in an update. This is for repair or migration code, not normal business updates. |
| `DataUpsertOptions.IgnoreConstraint()` | Applies the same conflict-ignore intent to upsert statements. |

A real operation parameter is `"Thread"`, read by [PostService.OnInsert](../../discussions/src/Services/PostService.cs). The service accepts either a `Thread` model or `IDataDictionary<Thread>`, resolves `ForumService` through its service provider, then decides whether the new post is approved. Read the complete method for null handling and file-content storage. These options are operation context, not SQL parameters; there is no built-in `SkipSynchronization` or `SkipAudit` switch.

Before/after callbacks, IDataAccess events and filters are awaitable. Event handlers accept (sender, args, cancellation), return ValueTask, and complete in subscription order. Use asynchronous enumeration and Pageable.FilterAsync/MapAsync for result processing while retaining pagination. IEnumerable navigation members contain loaded records; consume IAsyncEnumerable navigation members asynchronously.

`InsertManyAsync` and `UpsertManyAsync` accept in-memory collections and `IAsyncEnumerable<T>`. Each input is enumerated once in batches of up to 256 records, with smaller command batches when required by driver parameter limits. Ordinary relational inserts use multiple `VALUES` rows; constraint suppression and upserts use the database dialect. The result accumulates affected rows, including cascading writes. All batches share the operation's session. When transactions are supported and enabled, completion commits all batches, while failure or cancellation rolls back earlier batches.

Manage transactions with `await using` and await completion. For example, insert an order and its lines in one transaction:

```csharp
await using var transaction = new Transaction();
await accessor.InsertAsync("Orders", order, cancellation);
await accessor.InsertManyAsync("OrderLines", lines, cancellation);
await transaction.CommitAsync(cancellation);
```

`accessor` is an IDataAccess instance; the caller supplies the order and lines. Disposal rolls back an uncommitted transaction. Transactions do not roll back external file or object-storage writes. Keep authorization and validators enabled in normal application calls.

Finish reading and release shared leases before awaiting commit or rollback. Manage the transaction with `await using` and explicitly await `CommitAsync()` or `RollbackAsync()`. Cancellation cannot revoke an accepted commit. Disposal rolls back an undecided transaction. Implicit rollback failures are logged without masking the business exception. Request rollback explicitly when confirmation is required.

An ambient transaction selects a writable source (`Write` or `All`) even for its first read. It reuses that session. Requests fail before execution if no writable source is available or another source is required.

Within an ambient transaction, a `Paginated` handler or an `await foreach` loop can issue another command on the same session. The engine buffers the remaining results on demand and releases the physical reader. The original query can continue enumerating and issuing dependent queries. Page large queries because the buffer has no size limit.

Finish enumeration before explicitly committing or rolling back the root transaction to avoid `InvalidOperationException`. If buffering fails, the new command does not run and the root transaction cannot commit. This also applies to logical commits when the source disables database transactions.

When the source declares `ITransactionFeature.Suppressed`, an ambient transaction accepts queries, existence checks, aggregates and read-only named commands. The session participates in logical completion and notifications. Mutations, writable commands and ordinary imports throw `NotSupportedException`. An explicit independent import using `DataImportOptions.TransactionSuppressed` does not occupy the root session and survives an outer rollback. Use `TransactionContext.SuppressAsync` to run other independent work outside the ambient scope.

`DataSession.Completion` reports the outcome and error as `EnlistmentResult.Status` and `Exception`. Application code checks the [root transaction status](../Zongsoft.Core/README.md#transactions). Early disposal of a session can cause a root commit to fail. Verify persisted data if the outcome is unknown. The framework reports cleanup and notification failures separately.

When importing through a data accessor or directly through a built-in importer, an input callback using a shared connection receives `InvalidOperationException` if it waits for session disposal, root transaction completion, or a pending transaction condition. Transactional built-in drivers capture `TransactionSuppressed` and `ConstraintIgnored` before discovering import members. Changing the original options in a callback leaves the connection and constraint policy for this import unchanged. Enabling `TransactionSuppressed` within an ambient transaction selects an independent connection.

**Upgrade the data engine and its drivers together.** Drivers that read mutable import options or borrow a session connection directly are unsupported. Custom contexts overriding `GetFeature<TFeature>()` must forward unhandled requests to `base.GetFeature<TFeature>()`.

Custom importers obtain the transaction and constraint settings for this import from `context.GetFeature<DataImportOptions>()`. Read additional parameters from `context.Options.Parameters`. For a session lease, use the factory supplied by the current context and the settings for this import.

```csharp
var options = context.GetFeature<DataImportOptions>() ?? throw new InvalidOperationException();
var acquire = context.GetFeature<Func<bool, CancellationToken, ValueTask<DataSession.ConnectionLease>>>() ?? throw new InvalidOperationException();
await using var lease = await acquire(options.TransactionSuppressed, cancellation);
```

Use a separate context for each import. Keep transaction and constraint settings stable during the import. Use the factory and lease only for the current operation. Built-in importers that require these features throw `InvalidOperationException` before writing if either feature is missing. Switching between shared and independent connections within the same import throws `ArgumentException`.

After a failed or canceled import, `DataImportContext.Count` is zero, including when the built-in importer is called directly. The count describes the result of this operation. Whether earlier batches on an independent connection persist depends on the driver’s transaction behavior.

For SQL Server, PostgreSQL, ClickHouse and DuckDB imports, if reading or processing a record fails and disposing the input enumerator also fails, `AggregateException.InnerExceptions` contains the operation failure first and the disposal failure second. If both throw the same exception instance, it propagates once. If closing a DuckDB appender also fails while flushing, the aggregate retains the earlier exception or exception group first and the flush failure second. DuckDB removes the staging table after each successful batch, including batches in the same ambient transaction. Roll back the transaction if a batch fails.

When using a shared connection, finish reading, handling `Paginated` notifications, processing returned values or importing data before awaiting session or root transaction completion. When the engine invokes `IReturningFeature` or you call `ReturningFeature.ExecuteAsync` directly, awaiting disposal of the owning session or completion of its root transaction inside the feature throws `InvalidOperationException`. This also applies when database transactions are disabled because a reader can still occupy the session. Callers invoking their own interface implementation outside the engine must avoid these waits themselves. If you stop streaming early, dispose the enumerator before awaiting commit. A command or reader disposal callback that awaits its own disposal receives an `InvalidOperationException`. This protection also applies when a driver checks a reader error for transaction failure.

When overriding `DataSession.DisposeAsync(bool)`, await `base.DisposeAsync(disposing)`. Calling and awaiting the public `DisposeAsync()` on the same session from the override would wait for the override itself.

When a command is bound to the session’s main connection, finish `PrepareAsync` before an explicit root commit or rollback. An ambient command cannot be assigned a different connection. Preparation of an unbound command follows the driver's rules. Callers coordinate operations on external and independent connections.

While an asynchronous read is in progress on a shared reader, a second read, `CloseAsync` or `DisposeAsync` on that reader throws `InvalidOperationException`. Wait for the read to finish before retrying. Once disposal starts, subsequent disposal requests share its result and new asynchronous reads throw `ObjectDisposedException`. Await each read before starting another operation or disposing an independent reader. A custom write handler must await all reads before it exits. The engine awaits outstanding reads only on shared session readers and passes any failure or cancellation to the write operation. If a feature simulates returning rows with a native reader created directly from a connection lease, the callback must await and observe the read itself. The feature must dispose the reader and command it created after the callback exits and preserve both callback and cleanup failures. Repeated disposal reports only resource cleanup results. Handlers remain responsible for observing reads that have already finished and any other tasks they start. Cleanup does not replay read failures the handler has caught. If both the handler and the pending read succeed, the operation throws `InvalidOperationException` because the handler returned early.

Streaming queries, named commands, aggregates, existence checks, general commands and queries that retrieve values after a write propagate a single failure directly. If execution, reading, disposal of input or statement enumerators, disposal of the reader and its owned connection, output parameter retrieval or command disposal produces multiple failures, `AggregateException.InnerExceptions` preserves them in order. Cleanup failures across resource scopes may produce nested aggregates. Provider aggregates retain their identity and structure, including exceptions rethrown from a previous operation. Dispose the enumerator even when you stop early.

A connection factory passed to `DataConnector.ConnectAsync<TResult>` holds the connector until the factory returns. Waiting inside the factory for a session or transaction to finish can deadlock if one of its operations is waiting for the same connector. Finish opening the connection first and let the caller complete the transaction.

Subscribers to `DataConnector.Failed` retain the caller’s ambient transaction. Default connection failure logging runs outside that transaction. Each failed connection attempt awaits its handlers in registration order. Other queued connection attempts can proceed during notification, so handlers for different failures can overlap. A handler may reuse an immediately available connection. Await another queued session only if it cannot depend on the current handler. Two handlers that each wait for the other session to roll back will deadlock. It cannot wait for its own opening session or queue a new connection request on the same connector. To retry or roll back, catch the original connection exception in the outer caller first.

Changes to `AsyncLocal` made by a synchronous accessor callback before execution remain visible during execution and post-execution callbacks. `ExecuteAsync<T>` starts the operation on the first move of the enumerator. Once the operation phase ends, deferred results use the enumerating caller’s execution context from the first row onward. `SelectAsync` has a separate preparation scope. In strict mode, disposing the accessor while enumerating parameters causes `ObjectDisposedException` before the operation acquires a provider. Operations that already acquired a provider may continue.

If preparation stops or fails, the engine awaits rollback of an independent session that has yet to begin completion. A caller that started completion is responsible for awaiting it. The root transaction retains control of ambient sessions. If rollback also fails, `AggregateException` preserves the original failure first. The same ordering applies when parameter enumeration, execution or reading fails and cleanup fails too. The engine reports the same exception instance only once when reclaiming a pending read and cleaning up its reader.

SQLite, MySQL and PostgreSQL report duplicate keys as `DataConstraintException`. Check `Kind` for the identified primary key or unique constraint. Database foreign key violations raise `DataConflictException`. The provider code is available in `Code` (the extended code for SQLite) and the original exception in `InnerException`. Constraint names, tables and fields may be unavailable. Lock waits, deadlocks and serialization failures are separate errors. They do not by themselves establish that a rollback occurred or that retrying a commit is safe.

If a driver throws a different exception while translating an error from a command, batch mutation or import, an `AggregateException` retains the operation error followed by the translation error. The same exception instance is recorded only once.

Drivers translate database errors from named commands and retain the original exception. Exceptions from `IStatementExecutionFeature` callbacks before and after execution, command construction, result population and cleanup retain their original form. This also applies to general preparation statements added to a named command group by a custom builder. If a populator reports a database error from a different connection, the driver can still translate a subsequent result set error from the current command. If rollback itself fails, the engine reports the original operation failure and the rollback failure together, bypassing driver translation and the `Error` event. If command disposal also fails, `AggregateException.InnerExceptions` contains the translated execution failure followed by the cleanup failure. An `Error` handler can mark an error as handled or replace the exception. If it assigns a new `AggregateException`, the caller receives a `DataException` with that replacement as its `InnerException`. If the handler throws a different exception, the aggregate retains the complete error passed to the event first and the handler failure second. Rethrowing the same instance does not duplicate it. Read-only result sets open during enumeration. Open and read errors surface during enumeration, so rows already delivered may be incomplete. If the driver checks remaining result sets while closing the reader, a database error first encountered there can surface as a translated exception when enumeration finishes or stops early. The engine does not repeat the operation-level `Error` event.

<a name="usage-other"></a>
### Other

For more details, see the related documentation for read/write splitting, inherited tables, schemas, mapping files, filters, validators, type conversion, and data isolation.

If this project is useful to you, please **Watch**, **Fork**, or **Star** it.

<a name="driver-tests"></a>
## Driver container tests

On Windows, start Podman and open the driver's `test` directory. Check that the local ports are free and that no test connection variable overrides the local database. Run the driver's `*-pod.start.cmd` in PowerShell. Once the script confirms the database is ready, run these commands in order.

```powershell
$env:ZONGSOFT_DATA_TESTS = '1'
dotnet test -f net10.0
dotnet test -f net11.0
```

Run the matching `*-pod.stop.cmd` to remove the test pod and its data. Starting a second pod with the same name fails and leaves the first one intact. To rebuild the database, confirm that the current instance is disposable, then stop and start it.

The pods bind only to loopback. Tests read temporary credentials from the container. To use an initialized external test database, skip the pod scripts and set the connection variable listed in the driver README. Tests modify data. Use a disposable database only.

<a name="performance"></a>
## Performance

Zongsoft.Data aims for balanced performance, maintainability, and usability instead of optimizing for a single benchmark. For an ORM data access engine, performance mainly depends on:

1. Generating clean and efficient SQL, using database-specific syntax when it helps;
2. Populating models/entities efficiently from query results;
3. Avoiding reflection on hot paths and caching parsed expression trees.

Because data relationships are described declaratively, the engine can turn user intent into expression trees and then into provider-specific SQL. This keeps application code focused and leaves more room for provider-level optimization.

## Plugin-Based Integration

Compose this feature through the host; a package reference supplies compile-time APIs, while plugin loading also requires deployed manifests and runtime assets. See [the complete plugin workflow](../Zongsoft.Plugins/README.md).

The manifest mounts the Data environment and driver collection. Add a database-driver plugin, a named connection and the application's `.mapping`; installing the engine alone neither selects a database nor creates tables.

| Runtime artifact | Source of truth |
| --- | --- |
| `Zongsoft.Data` | [Zongsoft.Data.plugin](src/Zongsoft.Data.plugin) |
| File copying and dependencies | [Zongsoft.Data.deploy](src/Zongsoft.Data.deploy) |

Add this fragment to an existing host `.deploy` (retain Main and the host’s other base manifests; do not replace the whole file):

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data
```

Run `dotnet deploy` against a test deployment as explained in the workflow, with the host's `framework`, `platform`, `architecture` and, where needed, `site`. Pin compatible versions in real deployments; application dependencies such as databases, caches or commercial runtimes are still separate prerequisites.

Additional artifacts listed by the deployment manifest include `Zongsoft.Data.plugin`. Retain assemblies, dependencies and satellite resource directories as well. Restart the host after deployment, check plugin loading and service/driver registration, then verify the workflow above; copied files alone do not prove that the feature is active.
