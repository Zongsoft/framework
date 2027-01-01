# Zongsoft.Data.MsSql Data Driver Plugin Library

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.MsSql)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.MsSql)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## Overview

[**Z**ongsoft.**D**ata.**M**s**S**ql](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/mssql) is a low-level data engine driver in the [_**Z**ongsoft_](https://github.com/Zongsoft/framework) open-source framework. It provides access to [_**M**icrosoft **SQL** **S**erver_](https://www.microsoft.com/sql-server) and is transparent to upper-layer applications; deploy this plugin library to the application plugin directory to enable it.


## Script probing

`accessor.Explorer.Probers["MsSql"].ProbeAsync(script, parameters, cancellation)`

SQL Server describes the parameters and first result set. Supply declarations to `ProbeAsync` if repeated use or ambiguous types prevent parameter inference. The driver looks up stored procedures by their mapped aliases. Once parameters are known, dynamic SQL, temporary tables or recursion can still leave `Result` null. Syntax and permission errors raise exceptions.

## When to Use This Driver

Choose this package when a Zongsoft data model is stored in Microsoft SQL Server. The public application contract remains `IDataAccessor`/`IDataService<T>`; this package translates expressions and mutations into the database dialect and creates connections through Microsoft.Data.SqlClient.

SQL Server quoting, identity retrieval, paging, parameters, and bulk import are emitted by this dialect. Server permissions and transaction isolation remain deployment concerns.

## Installation and Plugin Deployment

```shell
dotnet add package Zongsoft.Data.MsSql
```

Deploy `Zongsoft.Data.MsSql.plugin` with the assembly. The manifest registers the connection-settings driver during environment initialization and the data driver under the workbench. A NuGet reference without the plugin manifest does not activate the driver in a plugin host.

## Connection Configuration

The development driver uses Microsoft.Data.SqlClient 8.0.0. By default, waiting for a pooled connection and logging in share one connection timeout. Under load, time spent waiting for the pool reduces the time available for login.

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

The `driver` value is case-insensitive but should use the canonical `MsSql` spelling. The `value` follows the [Core settings contract](../../../Zongsoft.Core/docs/settings.md): it contains explicit driver parameters and extension properties. `GetOptions()` maps driver parameters to the native options consumed by Microsoft.Data.SqlClient; extension properties remain in the framework settings and its complete `Value`. For native provider capabilities, consult the [provider documentation](https://learn.microsoft.com/sql/connect/ado-net/introduction-microsoft-data-sqlclient-namespace) for supported keywords.

> 💡 Keep entity mappings, criteria, paging, transactions, and `IDataAccessor` usage in the shared [Zongsoft.Data guide](../../README.md). Switching drivers should not require application services to depend on provider connection classes.

The connection string uses [this driver's public settings model](src/Configuration/MsSqlConnectionSettings.cs), which does not necessarily expose every underlying SDK keyword. Examples target local test environments only. Prepare databases, accounts and permissions, and replace explicitly marked test credentials; this is not a server initialization script.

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

Outside ambient transactions, Multiple Active Result Sets (MARS) is enabled by default. Set `MultipleActiveResultSets=False` to use independent connections for overlapping reads. Within an ambient transaction each new command buffers remaining results on demand, regardless of MARS. Finish enumeration before commit or rollback.

Use the asynchronous methods on `IDataAccessor` / `IDataService<T>` and consume query results with `await foreach`. Await transaction completion, rollback, and resource disposal. Imports accept in-memory collections and asynchronous sources, and operations propagate cancellation tokens.

Imports prepare and write batches of at most 1024 rows, enumerating the input once. By default, batches share the session transaction. Without an ambient transaction, the operation commits after all batches succeed and rolls back its transaction on failure or cancellation. With an ambient transaction, the caller controls completion. Set `TransactionSuppressed` to open an independent connection before the first batch within an ambient transaction. A source without transaction support rejects ordinary ambient imports. Input callbacks can then complete the ambient transaction. Completed batches survive a rollback by the caller and may remain after later input or write failures.

🚨 Never commit production connection strings. Use deployment-time configuration or a secret provider, grant the database identity only the required permissions, and verify destructive mutations against a disposable database first.

The SQL Server 8.4.0 driver (in development) supports `!Enabled`, `~Flags` and the `&` and `|` operators on Boolean fields. For nullable `bit` values, `false & null` yields `false` and `true | null` yields `true`. Both `true & null` and `false | null` yield `null`.

## Compatibility and Testing

The host must provide `Zongsoft.Core` 9.0.0 or later and load `Zongsoft.Data` 9.0.0 or later.

Database behavior is not completely portable. Verify identifier casing, null and comparison rules, date/time precision, generated values, transaction semantics, and bulk-import constraints on the same server/provider versions used in production. Repository tests require an explicitly configured disposable database and are not ordinary offline unit tests.

## Unit Testing

Follow the [driver container test instructions](../../README.md#driver-tests) using the [start](test/Zongsoft.Data.MsSql-pod.start.cmd) and [stop](test/Zongsoft.Data.MsSql-pod.stop.cmd) scripts in [test](test). Tests use the local `zongsoft` database on port `1433`. The pod enables read committed snapshot isolation for `zongsoft`. If set, `ZONGSOFT_MSSQL_TEST_CONNECTION_STRING` overrides the local connection.

## Related Resources

- [Zongsoft.Data user guide](../../README.md)
- [Driver implementation rules](../../AGENTS.md)
- [Data engine implementation skill](../../SKILL.md)
- [Microsoft SQL Server provider documentation](https://learn.microsoft.com/sql/connect/ado-net/introduction-microsoft-data-sqlclient-namespace)

## Plugin-Based Integration

Compose this feature through the host; a package reference supplies compile-time APIs, while plugin loading also requires deployed manifests and runtime assets. See [the complete plugin workflow](../../../Zongsoft.Plugins/README.md).

The manifest adds the driver to `/Workbench/Data/Drivers` and the connection-settings registry. Configure the exact driver key shown above, deploy the application's mapping, then obtain IDataAccessor from the host. Database creation/migration remains an explicit application operation.

| Runtime artifact | Source of truth |
| --- | --- |
| `Zongsoft.Data.MsSql` | [Zongsoft.Data.MsSql.plugin](src/Zongsoft.Data.MsSql.plugin) |
| File copying and dependencies | [Zongsoft.Data.MsSql.deploy](src/Zongsoft.Data.MsSql.deploy) |

Add this fragment to an existing host `.deploy` (retain Main and the host’s other base manifests; do not replace the whole file):

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data mssql]
nuget:Zongsoft.Data.MsSql
```

Run `dotnet deploy` against a test deployment as explained in the workflow, with the host's `framework`, `platform`, `architecture` and, where needed, `site`. Pin compatible versions in real deployments; application dependencies such as databases, caches or commercial runtimes are still separate prerequisites.

Additional artifacts listed by the deployment manifest include `Zongsoft.Data.MsSql.plugin`. Retain assemblies, dependencies and satellite resource directories as well. Restart the host after deployment, check plugin loading and service/driver registration, then verify the workflow above; copied files alone do not prove that the feature is active.
