# Zongsoft.Data.MySql Data Driver Plugin Library

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.MySql)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.MySql)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## Overview

[**Z**ongsoft.**D**ata.**M**ySql](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/mysql) is a low-level data engine driver in the [_**Z**ongsoft_](https://github.com/Zongsoft/framework) open-source framework. It provides access to [_**M**y**SQL**_](https://www.mysql.com) and is transparent to upper-layer applications; deploy this plugin library to the application plugin directory to enable it.


## Script probing

Use `ProbeAsync(script, cancellation)` to identify parameters locally. Declare `DataCommandMutability.None` only for a query you know is read-only. For a single `SELECT`, including a query starting with `WITH`, the driver sends a query with `LIMIT 0` in a separate read-only transaction. It reads the first result set’s column definitions and rolls back. Parameters remaining in the probe query bind as database nulls. Use explicit casts and aliases for computed columns.

```csharp
var prober = accessor.Explorer.Probers["MySql"];
var procedure = await prober.ProbeAsync(DataCommandMutability.None, script, cancellation: cancellation);
var command = accessor.Mapping.Commands.Script(prober.Driver, script, procedure);
```

Use named parameters (`@name` or `?name`) or positional parameters (bare `?`) throughout each MySQL text command. Mixing them fails during probing and execution. Probing replaces only a final outer `LIMIT count`, `LIMIT offset,count` or `LIMIT count OFFSET offset`. It preserves all original parameters and constant limits in nested queries. If pagination is ambiguous or a nested limit uses parameters, the driver skips the query and returns a null `Result`.

The same rules apply to named text commands with `mutability="none"`. Stored procedures, writable scripts and scripts of unknown mutability skip the query and return a null `Result`. A zero-row query still reaches the database and may have side effects. Use a read-only account and probe only trusted queries.

## When to Use This Driver

Choose this package when a Zongsoft data model is stored in MySQL. The public application contract remains `IDataAccess`/`IDataService<T>`; this package translates expressions and mutations into the database dialect and creates connections through MySqlConnector.

The dialect owns MySQL quoting, generated-value retrieval, paging, parameters, and bulk import. Confirm server SQL modes and character sets because they can change validation and comparison behavior.

## Installation and Plugin Deployment

```shell
dotnet add package Zongsoft.Data.MySql
```

Deploy `Zongsoft.Data.MySql.plugin` with the assembly. Its manifest registers the MySQL connection-settings driver during host environment initialization and the data driver under the workbench. An application plugin can declare a [database configuration source](../../../Zongsoft.Core/docs/settings.md#database-configuration) to load a configuration table at startup.

## Connection Configuration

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

The `driver` value is case-insensitive but should use the canonical `MySql` spelling. The `value` follows the [Core settings contract](../../../Zongsoft.Core/docs/settings.md): it contains explicit driver parameters and extension properties. `GetOptions()` maps driver parameters to the native options consumed by MySqlConnector; extension properties remain in the framework settings and its complete `Value`. For native provider capabilities, consult the [provider documentation](https://mysqlconnector.net/) for supported keywords.

> 💡 Keep entity mappings, criteria, paging, transactions, and `IDataAccess` usage in the shared [Zongsoft.Data guide](../../README.md). Switching drivers should not require application services to depend on provider connection classes.

The connection string uses [this driver's public settings model](src/Configuration/MySqlConnectionSettings.cs), which does not necessarily expose every underlying SDK keyword. Examples target local test environments only. Prepare databases, accounts and permissions, and replace explicitly marked test credentials; this is not a server initialization script.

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

## Runtime Behavior

Use `DateOnly` for `DATE` and `TimeOnly` for a time of day in `TIME`. Bulk imports preserve up to six fractional digits, subject to column precision. Read negative durations and durations of 24 hours or more as `TimeSpan`.

Use the asynchronous methods on `IDataAccess` / `IDataService<T>` and consume query results with `await foreach`. Await transaction completion, rollback, and resource disposal. Imports accept in-memory collections and asynchronous sources, and operations propagate cancellation tokens.

🚨 Never commit production connection strings. Use deployment-time configuration or a secret provider, grant the database identity only the required permissions, and verify destructive mutations against a disposable database first.

### Bulk imports

`ImportAsync` requires a writable temporary directory and permission to load local data. It captures `TransactionSuppressed` and `ConstraintIgnored` before resolving members and validators. Changes made by validators or input callbacks apply only to later calls. The importer enumerates the input once and disposes the enumerator before loading the data. It closes and deletes the temporary file on success, failure or cancellation.

While preparing input for a transactional import, you can run commands sequentially in the same transaction. If the transaction becomes invalid, the import skips `LOAD DATA` even when the enumerator handles the original error. While a shared import is active, including input preparation, the root rejects explicit commit and rollback. This applies to both the accessor and the MySQL importer. Input callbacks must not await that transaction’s completion. Avoid other operations on the same connection during loading. When `TransactionSuppressed` is set in an ambient transaction, the import uses an independent connection and can finish even if the input callback ends that transaction.

### InnoDB deadlocks and transactions

After a deadlock (`1213`) or lock table exhaustion (`1206`), end the transaction and retry the whole operation in a new transaction. The session preserves the first error that invalidated the transaction and rejects further transactional commands and commit even if the caller catches the error or an `Error` handler marks it handled. This also applies to errors from `LOAD DATA`, locking queries and reads of returned values. A subsequent shared import fails before consuming its input. A successful rollback yields `Aborted`. With default settings, lock wait timeout `1205` rolls back only the current statement. If `innodb_rollback_on_timeout` is enabled, explicitly roll back the transaction on a timeout as well.

Wait for each command to finish and dispose its reader before starting another operation on the same transactional connection. The session rejects overlapping writes and native lease requests while a command runs or propagates an error. Reading `HasRows`, retrieving a scalar and closing an unread result set can all surface database errors. If scalar conversion and a subsequent statement both fail, `AggregateException` preserves both failures in that order. Errors from other connections used by pagination callbacks and data populators do not invalidate the session transaction.

Handle exceptions inside callbacks such as `MySqlConnection.InfoMessage` and `ActivityListener.ActivityStopped`. Exceptions escaping into the connector can hide the original database error or make a failure from another connection appear to belong to this transaction.

When the driver borrows a transactional connection for an import or to retrieve values from a write, the session creates a savepoint and checks it before reuse or commit. Acquiring and returning `N` consecutive native leases followed by commit adds `N + 1` round trips. Engine commands alone require no extra probe. A missing savepoint blocks reuse and commit and can surface as error `1305`. If cancellation arrives during a savepoint operation, the session waits for that operation to finish before honoring cancellation and withholding the lease. Cancellation alone leaves the transaction valid.

The caller controls SQL inside a native lease. Stop using the connection and return the lease immediately after `1213` or `1206`. The session cannot block additional SQL issued within the same native lease. Keep application savepoints within one lease. Avoid overlapping operations on the connection, rolling back across leases, DDL that implicitly commits, and manual transaction completion. Accessing the session connection directly bypasses lease protection.

<a id="returning-values"></a>
## Returning Values

An update or delete that requests returned values reserves its transaction connection through readback and cleanup. Only its own write callback may reuse that connection. Competing operations requesting the same connection receive `InvalidOperationException`. Deploy matching builds of `Zongsoft.Data` and the MySQL driver together.

Custom mutation executors should pass the entire statement with its returning request to `base.MutateAsync` and extend `OnMutatingAsync` or `OnMutatedAsync`. A custom write callback passed directly to the MySQL implementation of `IReturningFeature.ExecuteAsync` lacks permission to reuse the connection and may receive `InvalidOperationException` even during sequential execution.

`DataUpdateOptions.Return` supports `Newer` and `Older`; `DataDeleteOptions.Return` returns the deleted values. The mapped entity must have a primary key, including every component of a composite key. Primary-key changes, including trigger-driven changes, are unsupported when requesting returned values. All participating tables must use InnoDB, transactions must be enabled, and the connection identity needs metadata visibility and `CREATE TEMPORARY TABLES` permission. Unsupported keys, suppressed transactions, views, and nontransactional tables are rejected.

The returned rows belong to the targets selected before the mutation, even when updated values no longer satisfy the original condition. Newer values are read after the update, including trigger changes. Results follow the [shared returning contract](../../README.md#usage-returning); affected-row counts retain MySqlConnector's configured matched/changed-row behavior. Insert/upsert do not provide general returning projections through this emulation.

The driver attempts to dispose the reader and commands and drop the temporary table even if the operation fails or is cancelled. An `AggregateException` preserves multiple failures in order, with the original operation failure before cleanup failures.

## Compatibility and Testing

The host must provide `Zongsoft.Core` 8.10.0 or later and load `Zongsoft.Data` 8.5.0 or later.

`ReturningSafetyTest` includes trigger scenarios and requires permission to create triggers. When binary logging is enabled, non-administrative trigger creation must also be allowed; the supplied test configuration sets `log_bin_trust_function_creators=1`.

Database behavior is not completely portable. Verify identifier casing, null and comparison rules, date/time precision, generated values, transaction semantics, and bulk-import constraints on the same server/provider versions used in production. Database integration tests require an explicitly configured disposable database. The `ConnectionSettingsTest` and `ConnectionSettingsPropertiesTest` classes run offline and cover native option conversion, extension properties, and complete settings text. The `DeadlockTest`, `ImportLeaseTest` and `ReturningLeaseTest` classes use a local loopback connection. When no database is available, filter the run to the offline classes.

## Unit Testing

Follow the [driver container test instructions](../../README.md#driver-tests) using the [start](test/Zongsoft.Data.MySql-pod.start.cmd) and [stop](test/Zongsoft.Data.MySql-pod.stop.cmd) scripts in [test](test). Tests use the local `zongsoft` database on port `3306`. The pod allows local imports and trigger creation. If set, `ZONGSOFT_MYSQL_TEST_CONNECTION_STRING` overrides the local connection.

## Related Resources

- [Zongsoft.Data user guide](../../README.md)
- [Driver implementation rules](../../AGENTS.md)
- [Data engine implementation skill](../../SKILL.md)
- [MySQL provider documentation](https://mysqlconnector.net/)

## Plugin-Based Integration

Compose this feature through the host; a package reference supplies compile-time APIs, while plugin loading also requires deployed manifests and runtime assets. See [the complete plugin workflow](../../../Zongsoft.Plugins/README.md).

The manifest adds the driver to `/Workbench/Data/Drivers` and the connection-settings registry. Configure the exact driver key shown above, deploy the application's mapping, then obtain IDataAccess from the host. Database creation/migration remains an explicit application operation.

| Runtime artifact | Source of truth |
| --- | --- |
| `Zongsoft.Data.MySql` | [Zongsoft.Data.MySql.plugin](src/Zongsoft.Data.MySql.plugin) |
| File copying and dependencies | [Zongsoft.Data.MySql.deploy](src/Zongsoft.Data.MySql.deploy) |

Add this fragment to an existing host `.deploy` (retain Main and the host’s other base manifests; do not replace the whole file):

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data mysql]
nuget:Zongsoft.Data.MySql
```

Run `dotnet deploy` against a test deployment as explained in the workflow, with the host's `framework`, `platform`, `architecture` and, where needed, `site`. Pin compatible versions in real deployments; application dependencies such as databases, caches or commercial runtimes are still separate prerequisites.

Additional artifacts listed by the deployment manifest include `Zongsoft.Data.MySql.plugin`. Retain assemblies, dependencies and satellite resource directories as well. Restart the host after deployment, check plugin loading and service/driver registration, then verify the workflow above; copied files alone do not prove that the feature is active.
