# Zongsoft.Data.PostgreSql Data Driver Plugin Library

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.PostgreSql)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.PostgreSql)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## Overview

[**Z**ongsoft.**D**ata.**P**ostgre**S**ql](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/postgres) is a low-level data engine driver in the [_**Z**ongsoft_](https://github.com/Zongsoft/framework) open-source framework. It provides access to [_**P**ostgre**SQL**_](https://www.postgresql.org) and is transparent to upper-layer applications; deploy this plugin library to the application plugin directory to enable it.


## Script probing

`accessor.Explorer.Probers["PostgreSql"].ProbeAsync(script, parameters, cancellation)`

Supply complete declarations for placeholders such as `@name` or `:name`. The driver uses them to request result metadata from PostgreSQL. Scripts, procedures and executed queries use native field types and preserve array information. Procedures expose named output parameters. Ambiguous overloads leave the result unknown.

Probing and execution use the same parameter types. Declare arrays by element type, for example `new Procedure.Parameter("ids", DataType.Get("Int32[]"))`, and pass an `int[]` at execution. `DataType.String` and `DataType.Json` bind as `text` and `json` respectively. A `byte[]` represents one `bytea` value.

## When to Use This Driver

Choose this package when a Zongsoft data model is stored in PostgreSQL. The public application contract remains `IDataAccessor`/`IDataService<T>`; this package translates expressions and mutations into the database dialect and creates connections through Npgsql.

The dialect owns PostgreSQL identifiers, RETURNING clauses, paging, parameters, arrays/custom types where supported, and bulk import. Schema search paths and server extensions remain explicit deployment choices.

## Installation and Plugin Deployment

```shell
dotnet add package Zongsoft.Data.PostgreSql
```

Deploy `Zongsoft.Data.PostgreSql.plugin` with the assembly. The manifest registers the connection-settings driver during environment initialization and the data driver under the workbench. A NuGet reference without the plugin manifest does not activate the driver in a plugin host.

## Connection Configuration

The development driver uses Npgsql 11.0.0. It does not support `Multiplexing`. For a .NET 10 host, ensure that `Microsoft.Extensions.Logging.Abstractions` and `Microsoft.Extensions.DependencyInjection.Abstractions` resolve to version 11.0.0 or a compatible later version.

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

The `driver` value is case-insensitive but should use the canonical `PostgreSQL` spelling. The `value` follows the [Core settings contract](../../../Zongsoft.Core/docs/settings.md): it contains explicit driver parameters and extension properties. `GetOptions()` maps driver parameters to the native options consumed by Npgsql; extension properties remain in the framework settings and its complete `Value`. For native provider capabilities, consult the [provider documentation](https://www.npgsql.org/doc/) for supported keywords.

> 💡 Keep entity mappings, criteria, paging, transactions, and `IDataAccessor` usage in the shared [Zongsoft.Data guide](../../README.md). Switching drivers should not require application services to depend on provider connection classes.

The connection string uses [this driver's public settings model](src/Configuration/PostgreSqlConnectionSettings.cs), which does not necessarily expose every underlying SDK keyword. Examples target local test environments only. Prepare databases, accounts and permissions, and replace explicitly marked test credentials; this is not a server initialization script.

## Access Through Application Contracts

The consumer module references Core; the host deploys Data and this driver. After startup, obtain the accessor matching the configured connection name:

```csharp
using Zongsoft.Data;
using Zongsoft.Services;

var provider = ApplicationContext.Current.Services
	.ResolveRequired<Zongsoft.Services.IServiceProvider<IDataAccessor>>();
var data = provider.GetService("Application")
	?? throw new InvalidOperationException("Data accessor not found.");
Console.WriteLine(data.Name);
```

See the [Data plugin example](../../README.md#plugin-quickstart) for host configuration and named accessors. Prepare tables and field types for the selected database, and use the operations supported by this driver. Application services access data through the public contracts.

## Runtime Behavior

With Data 9.0.0 (in development), the integer expression `Flags ^ 3` means bitwise XOR and maps to PostgreSQL’s `Flags # 3`.

Map `type="date"` to `DateOnly` and `type="time"` to `TimeOnly` for times of day. Use `type="interval"` with `TimeSpan` for durations.

Use the asynchronous methods on `IDataAccessor` / `IDataService<T>` and consume query results with `await foreach`. Await transaction completion, rollback, and resource disposal. Imports accept in-memory collections and asynchronous sources, and operations propagate cancellation tokens.

🚨 Never commit production connection strings. Use deployment-time configuration or a secret provider, grant the database identity only the required permissions, and verify destructive mutations against a disposable database first.

Duplicate keys raise `DataConstraintException` (`Code = 23505`), foreign-key conflicts raise `DataConflictException` (`Code = 23503`), and oversized strings raise `DataArgumentException`. The original database exception is retained as `InnerException`. Constraint, table, and column names depend on the information available from the database; the field list may be empty, and the conflicting `Value` is not provided. Other database errors retain their original exception.

### Pre-commit validation

PostgreSQL can roll back a failed transaction when asked to commit it. Use matching versions of `Zongsoft.Data` and the PostgreSQL driver that support pre-commit validation. Complete the transaction through the root transaction or standalone session. Committing the native transaction directly bypasses the check.

The driver executes `SELECT 1` on the same connection and transaction before commit. This adds one database round trip per transaction, even when it contains multiple writes. Rollbacks and sessions without a database transaction skip the check.

Catching a statement error or handling the `Error` event can leave the transaction in a failed state. In that case a commit raises `PostgresException` (SQLSTATE `25P02`) and the session attempts a rollback. The session reports `Aborted` after a confirmed rollback or `Undetermined` if rollback fails. After successfully rolling back to a savepoint created before the error, you can commit the remaining writes.

## Compatibility and Testing

The host must provide `Zongsoft.Core` 9.0.0 or later and load `Zongsoft.Data` 9.0.0 or later.

Database behavior is not completely portable. Verify identifier casing, null and comparison rules, date/time precision, generated values, transaction semantics, and bulk-import constraints on the same server/provider versions used in production. Repository tests require an explicitly configured disposable database and are not ordinary offline unit tests.

## Unit Testing

Follow the [driver container test instructions](../../README.md#driver-tests) using the [start](test/Zongsoft.Data.PostgreSql-pod.start.cmd) and [stop](test/Zongsoft.Data.PostgreSql-pod.stop.cmd) scripts in [test](test). Tests use the local `zongsoft` database on port `5432`. The pod uses the `Asia/Shanghai` time zone. If set, `ZONGSOFT_POSTGRES_TEST_CONNECTION_STRING` overrides the local connection.

## Related Resources

- [Zongsoft.Data user guide](../../README.md)
- [Driver implementation rules](../../AGENTS.md)
- [Data engine implementation skill](../../SKILL.md)
- [PostgreSQL provider documentation](https://www.npgsql.org/doc/)

## Plugin-Based Integration

Compose this feature through the host; a package reference supplies compile-time APIs, while plugin loading also requires deployed manifests and runtime assets. See [the complete plugin workflow](../../../Zongsoft.Plugins/README.md).

The manifest adds the driver to `/Workbench/Data/Drivers` and the connection-settings registry. Configure the exact driver key shown above, deploy the application's mapping, then obtain IDataAccessor from the host. Database creation/migration remains an explicit application operation.

| Runtime artifact | Source of truth |
| --- | --- |
| `Zongsoft.Data.PostgreSql` | [Zongsoft.Data.PostgreSql.plugin](src/Zongsoft.Data.PostgreSql.plugin) |
| File copying and dependencies | [Zongsoft.Data.PostgreSql.deploy](src/Zongsoft.Data.PostgreSql.deploy) |

Add this fragment to an existing host `.deploy` (retain Main and the host’s other base manifests; do not replace the whole file):

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data postgresql]
nuget:Zongsoft.Data.PostgreSql
```

Run `dotnet deploy` against a test deployment as explained in the workflow, with the host's `framework`, `platform`, `architecture` and, where needed, `site`. Pin compatible versions in real deployments; application dependencies such as databases, caches or commercial runtimes are still separate prerequisites.

Additional artifacts listed by the deployment manifest include `Zongsoft.Data.PostgreSql.plugin`. Retain assemblies, dependencies and satellite resource directories as well. Restart the host after deployment, check plugin loading and service/driver registration, then verify the workflow above; copied files alone do not prove that the feature is active.
