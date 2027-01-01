# Zongsoft.Data.DuckDB Data Driver Plugin Library

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.DuckDB)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.DuckDB)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## Overview

[**Z**ongsoft.**D**ata.**D**uckDB](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/duckdb) is a low-level data engine driver in the [_**Z**ongsoft_](https://github.com/Zongsoft/framework) open-source framework. It provides access to [_**D**uckDB_](https://duckdb.org) and is transparent to upper-layer applications; deploy this plugin library to the application plugin directory to enable it.

The host must provide `Zongsoft.Core` 9.0.0 or later and load `Zongsoft.Data` 9.0.0 or later.

## Script probing

`accessor.Explorer.Probers["DuckDB"].ProbeAsync(script, parameters, cancellation)`

Probing reads parameters and result fields from one prepared statement, including decimal precision and scale when available. If DuckDB cannot resolve the result columns, the probe retains the parameters and `Mutability` and leaves `Result` null. An explicit cast can help, as in `SELECT CAST($amount AS DECIMAL(16,4)) AS Total`. If you declare only `DataType.Decimal` for `amount`, the probe fills in precision `16` and scale `4`.

Statements such as `CREATE TABLE`, `ALTER TABLE` and `SET` have an empty `Result`. A single `BIGINT` from a mutation can represent either an affected row count or a `RETURNING` column. In that case `Result` is `null`. Call `context.Reader.GetFieldsAsync(cancellation)` in `OnFetchingAsync` to inspect the actual fields.

## Bulk Imports

Imports accept selected fields and preserve defaults for omitted target columns. Set `IDataImportOptions.ConstraintIgnored` to ignore supported constraint conflicts. The import captures this policy before member discovery. Changing the option while enumerating input leaves the current batch unchanged. Imports join the ambient Zongsoft transaction by default; `TransactionSuppressed` opts out. Without an ambient transaction, each import batch is atomic.

## When to Use DuckDB

DuckDB is an embedded analytical database: the application loads its engine in-process instead of connecting to a separate database server. It is suited to local analytical queries and imports. It is not interchangeable with a multi-process transactional server merely because it accepts SQL. The driver implements the [Zongsoft.Data mapping and Schema workflow](../../README.md).

## Install and Configure

```shell
dotnet add package Zongsoft.Data.DuckDB
```

The package uses DuckDB.NET.Data.Full, including native runtime assets. Publish for a supported OS/architecture and retain the native dependencies. Load the Data and DuckDB plugins, then select the exact driver name:

```xml
<option path="/Data">
	<connectionSettings>
		<connectionSetting connectionSetting.name="Analytics" driver="DuckDB"
			value="DataSource=analytics.duckdb" />
	</connectionSettings>
</option>
```

Connection text follows the [Core settings contract](../../../Zongsoft.Core/docs/settings.md). `GetOptions()` produces native DuckDB options; extension properties remain in the framework settings and its complete `Value`.

A file database persists across connections; `DataSource=:memory:` is useful for a short-lived experiment but is not a persistent store.

## Application Integration

The consumer obtains `IServiceProvider<IDataAccessor>` through `ApplicationContext.Current.Services` or the application's `Module.Current.Services`, then selects the `Analytics` accessor. The engine chooses DuckDB from connection settings; business modules depend only on shared contracts.

See the [Data plugin example](../../README.md#plugin-quickstart) for host configuration and named accessors. Prepare tables and field types for the selected database, and use the operations supported by this driver. Application services access data through the public contracts.

## Minimal Connection Check

The following isolated example checks the driver's connection conversion and native runtime without creating application tables. Application CRUD should use IDataAccessor and mapping, as described in the parent guide.

```csharp
using Zongsoft.Data.DuckDB;

await using var connection = DuckDBDriver.Instance.CreateConnection("DataSource=:memory:");
await connection.OpenAsync();
await using var command = connection.CreateCommand();
command.CommandText = "SELECT 42";
Console.WriteLine(await command.ExecuteScalarAsync());
```

The result is 42. This low-level example deliberately owns its connection; engine-managed operations instead own sessions and transactions.

## Limits and Troubleshooting

With Data 9.0.0 (in development), the integer expression `Flags ^ 3` maps to `xor(Flags, 3)` in DuckDB.

Use asynchronous data APIs for queries and imports, consume results with `await foreach`, and await transaction completion and disposal. DuckDB execution and bulk appends remain synchronous underneath these APIs.

For a multi-statement named command declared writable, `ExecuteScalarAsync` reads all result sets before commit and returns the first column of the first row in the first result set. An empty first result set yields `null`. SQL null yields `DBNull.Value`. An independent transactional session requests rollback if a later statement or read fails. With an ambient transaction, explicitly roll back the root after a failure or cancellation.

The development driver uses DuckDB.NET.Data.Full 2.0.1. Querying a missing table invalidates the transaction. Even if the application catches the query exception, pre-commit validation fails and the transaction rolls back its earlier writes.

`DataSession` runs one lightweight query before committing a transaction, including one used through a native lease or a custom data source. A data-source validator cannot override this check. Complete the transaction through the session or root transaction. Calling `Commit` on the native transaction directly bypasses validation.

If validation fails, the session requests rollback and propagates the failure even when an `Error` handler handled the command error. A confirmed rollback yields `Aborted`. If rollback also fails, the status is `Undetermined`. Some statement errors leave the transaction usable, so committing can still persist earlier writes.

- Limit the number and size of result sets to control memory use when running batches. If you need a single scalar, return just that value and issue other writes as separate commands in the same transaction.
- Imported field names must match mappings and actual column types; defaults apply only to omitted target columns.
- The connection adapter delegates transaction creation to DuckDB without an explicit ADO.NET isolation level; do not rely on requesting different isolation modes.
- Complex/custom data may use the slower parameterized import path described above. Measure representative batches.
- A native-library load failure usually requires checking runtime assets and architecture, not changing SQL.
- File access, database locking and native buffers must be released before backup or replacement.

🚨 Back up file databases before schema changes. This driver does not automatically migrate existing tables, and constraint-ignoring imports can skip conflicting rows.

## Further Reading

- [Driver tests](test) include import, transactions, CRUD, RETURNING and connection settings.
- [DuckDB concurrency](https://duckdb.org/docs/stable/connect/concurrency)
- [Data implementation skill](../../SKILL.md)

## Plugin-Based Integration

Compose this feature through the host; a package reference supplies compile-time APIs, while plugin loading also requires deployed manifests and runtime assets. See [the complete plugin workflow](../../../Zongsoft.Plugins/README.md).

The manifest adds the driver to `/Workbench/Data/Drivers` and the connection-settings registry. Configure the exact driver key shown above, deploy the application's mapping, then obtain IDataAccessor from the host. Database creation/migration remains an explicit application operation.

| Runtime artifact | Source of truth |
| --- | --- |
| `Zongsoft.Data.DuckDB` | [Zongsoft.Data.DuckDB.plugin](src/Zongsoft.Data.DuckDB.plugin) |
| File copying and dependencies | [Zongsoft.Data.DuckDB.deploy](src/Zongsoft.Data.DuckDB.deploy) |

Add this fragment to an existing host `.deploy` (retain Main and the host’s other base manifests; do not replace the whole file):

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data duckdb]
nuget:Zongsoft.Data.DuckDB
```

Run `dotnet deploy` against a test deployment as explained in the workflow, with the host's `framework`, `platform`, `architecture` and, where needed, `site`. Pin compatible versions in real deployments; application dependencies such as databases, caches or commercial runtimes are still separate prerequisites.

Additional artifacts listed by the deployment manifest include `Zongsoft.Data.DuckDB.plugin`. Retain assemblies, dependencies and satellite resource directories as well. Restart the host after deployment, check plugin loading and service/driver registration, then verify the workflow above; copied files alone do not prove that the feature is active.
