# Zongsoft.Data.ClickHouse Data Driver Plugin Library

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.ClickHouse)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.ClickHouse)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## Overview

[**Z**ongsoft.**D**ata.**C**lick**H**ouse](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/clickhouse) is a low-level data engine driver in the [_**Z**ongsoft_](https://github.com/Zongsoft/framework) open-source framework. It provides access to [_**C**lick**H**ouse_](https://clickhouse.com) and is transparent to upper-layer applications; deploy this plugin library to the application plugin directory to enable it.


## Script probing

`accessor.Explorer.Probers["ClickHouse"].ProbeAsync(script, cancellation)`

Use `{name:Type}` value parameters. Probing reads nullability from `Nullable(T)`, precision and scale from `Decimal(p,s)` and length from `FixedString(n)`. Repeated placeholders must agree on the type and its arguments. For `{code:FixedString(4)}`, a declaration of `DataType.String` alone picks up length `4` from the probe. Registering the script with the returned `Procedure` enables strict binding to reject a five-character input. Identifier parameters are unsupported. Probing returns parameter declarations only and leaves `Result` null.

## When to Use This Driver

Choose this package when a Zongsoft data model is stored in ClickHouse. The public application contract remains `IDataAccess`/`IDataService<T>`; this package translates expressions and mutations into the database dialect and creates connections through ClickHouse.Driver.

ClickHouse is column-oriented and optimized for analytical workloads. Review mutation and transaction expectations before using data-service patterns designed for OLTP databases.

## Installation and Plugin Deployment

```shell
dotnet add package Zongsoft.Data.ClickHouse
```

Deploy `Zongsoft.Data.ClickHouse.plugin` with the assembly. The manifest registers the connection-settings driver during environment initialization and the data driver under the workbench. A NuGet reference without the plugin manifest does not activate the driver in a plugin host.

## Connection Configuration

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

The `driver` value is case-insensitive but should use the canonical `ClickHouse` spelling. The `value` follows the [Core settings contract](../../../Zongsoft.Core/docs/settings.md): it contains explicit driver parameters and extension properties. `GetOptions()` maps driver parameters to the native options consumed by ClickHouse.Driver; extension properties remain in the framework settings and its complete `Value`. For native provider capabilities, consult the [provider documentation](https://clickhouse.com/docs/integrations/csharp) for supported keywords.

> 💡 Keep entity mappings, criteria, paging, transactions, and `IDataAccess` usage in the shared [Zongsoft.Data guide](../../README.md). Switching drivers should not require application services to depend on provider connection classes.

The connection string uses [this driver's public settings model](src/Configuration/ClickHouseConnectionSettings.cs), which does not necessarily expose every underlying SDK keyword. Examples target local test environments only. Prepare databases, accounts and permissions, and replace explicitly marked test credentials; this is not a server initialization script.

## Access Through Application Contracts

The consumer module references Core; the host deploys Data and this driver. After startup, obtain the accessor matching the configured connection name:

```csharp
using Zongsoft.Data;
using Zongsoft.Services;

var provider = ApplicationContext.Current.Services
	.ResolveRequired<Zongsoft.Services.IServiceProvider<IDataAccess>>();
var data = provider.GetService("Application")
	?? throw new InvalidOperationException("Data accessor not found.");
Console.WriteLine(data.Name);
```

See the [Data plugin example](../../README.md#plugin-quickstart) for host configuration and named accessors. Prepare tables and field types for the selected database, and use the operations supported by this driver. Application services access data through the public contracts.

The `Compression` setting controls bulk-insert compression as well. There is no `UseServerTimezone` setting; configure date/time behavior through ClickHouse column types and explicit query conversions.

## Report Queries

The development version of `Zongsoft.Data.ClickHouse` 3.4.0 uses `Zongsoft.Data` 8.5.0 and `ClickHouse.Driver` 1.7.0. Target ClickHouse 26.9 as a baseline. Filters on related records require server support for correlated subqueries.

Entity queries support projections, optional joins, collection navigation, filters, ordering, distinct results, grouping, `HAVING` and paging. An unmatched optional relationship stays null and its related row count is zero. Sum, average, minimum and maximum return null without valid values. Sample variance and sample standard deviation require at least two valid values. The exact median uses memory proportional to the number of values in the group.

`Paging.Page` issues separate queries for the total and the page. Totals count groups or distinct projected rows as appropriate. Concurrent writes can change the data between queries. Include a unique key in the sort order for stable paging. Use `Paging.Limit` to fetch a slice without a total.

Use `driver="ClickHouse"` on the `script` element of a read-only `.mapping` command to express window functions and array filters in a single SQL statement. For a `Sales` table with `City String` and `Amount Decimal(18,4)`, declare `cities` as `string[]` and `minimum` as `decimal` and use the following script.

```sql
SELECT City, count() AS Quantity, sum(Amount) AS Revenue,
	row_number() OVER (ORDER BY sum(Amount) DESC, City) AS Ranking
FROM Sales
WHERE City IN {cities:Array(String)} AND Amount >= {minimum:Decimal(18,4)}
GROUP BY City
ORDER BY Ranking
```

Use `{name:Type}` placeholders and parameter names without `@`. Supply values through `ExecuteAsync<T>` and match result properties to column aliases. Each query returns one result set. Stored procedures and output parameters are unsupported. The default `UseFormDataParameters=true` sends parameters as HTTP form data for long filter lists. If a proxy only accepts URL parameters, set it to `false` and check the request URL length limit.

## Runtime Behavior

`DateOnly` and `TimeOnly` parameters map to `Date` and `Time`. `Time` has second precision. Pass `null` or `DBNull.Value` for nullable columns.

ClickHouse disables database transactions by default. For an independent import within an ambient transaction, the driver opens a separate connection before reading the input. Input callbacks can complete the ambient transaction. Rolling it back does not undo the independent import.

Ambient transactions allow queries, existence checks, aggregates and read-only named commands. Writes and ordinary imports throw `NotSupportedException`. Use `TransactionContext.SuppressAsync` for independent writes or set `DataImportOptions.TransactionSuppressed` for an independent import. These writes survive an outer rollback.

Use the asynchronous methods on `IDataAccess` / `IDataService<T>` and consume query results with `await foreach`. Await transaction completion, rollback, and resource disposal. Imports accept in-memory collections and asynchronous sources, and operations propagate cancellation tokens. Validate updates, deletes and upserts separately for your table engine.

🚨 Never commit production connection strings. Use deployment-time configuration or a secret provider, grant the database identity only the required permissions, and verify destructive mutations against a disposable database first.

The ClickHouse 3.4.0 driver (in development) uses `bitNot`, `bitAnd`, `bitOr` and `bitXor` for bitwise operations. For example, `(~Flags & 7) = 3` compares the three low bits after inversion.

## Compatibility and Testing

The host must provide `Zongsoft.Core` 8.10.0 or later and load `Zongsoft.Data` 8.5.0 or later.

Database behavior is not completely portable. Verify identifier casing, null and comparison rules, date/time precision, generated values, transaction semantics, and bulk-import constraints on the same server/provider versions used in production. Connection-settings and command-construction tests run offline. End-to-end query and bulk-import validation requires an explicitly configured disposable ClickHouse database.

## Unit Testing

Follow the [driver container test instructions](../../README.md#driver-tests) using the [start](test/Zongsoft.Data.ClickHouse-pod.start.cmd) and [stop](test/Zongsoft.Data.ClickHouse-pod.stop.cmd) scripts in [test](test). Tests use the local `zongsoft` database on port `8123`. If set, `ZONGSOFT_CLICKHOUSE_TEST_CONNECTION_STRING` overrides the local connection.

## Related Resources

- [Zongsoft.Data user guide](../../README.md)
- [Driver implementation rules](../../AGENTS.md)
- [Data engine implementation skill](../../SKILL.md)
- [ClickHouse provider documentation](https://clickhouse.com/docs/integrations/csharp)

## Plugin-Based Integration

Compose this feature through the host; a package reference supplies compile-time APIs, while plugin loading also requires deployed manifests and runtime assets. See [the complete plugin workflow](../../../Zongsoft.Plugins/README.md).

The manifest adds the driver to `/Workbench/Data/Drivers` and the connection-settings registry. Configure the exact driver key shown above, deploy the application's mapping, then obtain IDataAccess from the host. Database creation/migration remains an explicit application operation.

| Runtime artifact | Source of truth |
| --- | --- |
| `Zongsoft.Data.ClickHouse` | [Zongsoft.Data.ClickHouse.plugin](src/Zongsoft.Data.ClickHouse.plugin) |
| File copying and dependencies | [Zongsoft.Data.ClickHouse.deploy](src/Zongsoft.Data.ClickHouse.deploy) |

Add this fragment to an existing host `.deploy` (retain Main and the host’s other base manifests; do not replace the whole file):

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data clickhouse]
nuget:Zongsoft.Data.ClickHouse
```

Run `dotnet deploy` against a test deployment as explained in the workflow, with the host's `framework`, `platform`, `architecture` and, where needed, `site`. Pin compatible versions in real deployments; application dependencies such as databases, caches or commercial runtimes are still separate prerequisites.

Additional artifacts listed by the deployment manifest include `Zongsoft.Data.ClickHouse.plugin`. Retain assemblies, dependencies and satellite resource directories as well. Restart the host after deployment, check plugin loading and service/driver registration, then verify the workflow above; copied files alone do not prove that the feature is active.
