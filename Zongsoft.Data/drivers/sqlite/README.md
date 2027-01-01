# Zongsoft.Data.SQLite Data Driver Plugin Library

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.SQLite)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.SQLite)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## Overview

[**Z**ongsoft.**D**ata.**SQL**ite](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/sqlite) is a low-level data engine driver in the [_**Z**ongsoft_](https://github.com/Zongsoft/framework) open-source framework. It provides access to [_**SQL**ite_](https://sqlite.org) and is transparent to upper-layer applications; deploy this plugin library to the application plugin directory to enable it.


## Script probing

`accessor.Explorer.Probers["SQLite"].ProbeAsync(script, parameters, cancellation)`

The driver prepares one query or data operation. Use `@name`, `:name` or `$name`. Positional placeholders and `PRAGMA` are unsupported. Names are case-sensitive. For `@store`, probing can supply an alias for a logical parameter named `Store`. Set `Alias` to `store` or `@store` explicitly in a named mapping. Declarations such as `NVARCHAR(30)` and `DECIMAL(18,4)` supply length or precision and scale. Expressions without a declared type use `DataType.Object`. Trailing whitespace and comments are allowed. An extra semicolon in the tail prevents probing.

During execution, `GetFieldsAsync` uses SQLite type names when available. Length, precision and scale are `null` if the reader omits them. A bare `TINYINT` cannot distinguish a Boolean from an integer. SQLite may also report `BLOB` for an expression with no declared type and no rows. Both cases use `DataType.Object`. A declared `BLOB` column retains `DataType.Binary`.

## When to Use This Driver

Choose this package when a Zongsoft data model is stored in SQLite. The public application contract remains `IDataAccessor`/`IDataService<T>`; this package translates expressions and mutations into the database dialect and creates connections through Microsoft.Data.Sqlite.

SQLite is embedded and file-oriented. Concurrent writes, locking, journal mode, in-memory connection lifetime, type affinity, and path permissions differ materially from a client/server database.

## Installation and Plugin Deployment

```shell
dotnet add package Zongsoft.Data.SQLite
```

Deploy `Zongsoft.Data.SQLite.plugin` with the assembly. The manifest registers the connection-settings driver during environment initialization and the data driver under the workbench. A NuGet reference without the plugin manifest does not activate the driver in a plugin host.

## Connection Configuration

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

The `driver` value is case-insensitive but should use the canonical `SQLite` spelling. The `value` follows the [Core settings contract](../../../Zongsoft.Core/docs/settings.md): it contains explicit driver parameters and extension properties. `GetOptions()` maps driver parameters to the native options consumed by Microsoft.Data.Sqlite; extension properties remain in the framework settings and its complete `Value`. For native provider capabilities, consult the [provider documentation](https://learn.microsoft.com/dotnet/standard/data/sqlite/) for supported keywords.

> 💡 Keep entity mappings, criteria, paging, transactions, and `IDataAccessor` usage in the shared [Zongsoft.Data guide](../../README.md). Switching drivers should not require application services to depend on provider connection classes.

The connection string uses [this driver's public settings model](src/Configuration/SQLiteConnectionSettings.cs), which does not necessarily expose every underlying SDK keyword. The example creates or opens a local relative-path database file and needs no server account. The process needs file and directory permissions. `ReadWriteCreate` permits file creation, while `ReadWrite` requires an existing file; neither creates business tables automatically.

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

With Data 9.0.0 (in development), `&` and `|` use SQL three-valued logic for Boolean fields and bitwise operations for integers. The SQLite driver throws `NotSupportedException` when translating `^` to SQL.

Specify the database using `Database`, `DataSource`, `Data Source`, or `Filename`. A nonempty configuration must include a target. Conflicting targets are rejected.

Use the asynchronous methods on `IDataAccessor` / `IDataService<T>` and consume query results with `await foreach`. Await transaction completion, rollback, and resource disposal. Imports accept in-memory collections and asynchronous sources, and operations propagate cancellation tokens. SQLite executes database operations synchronously underneath these APIs; asynchronous calls do not make its database I/O nonblocking.

Writable named commands with multiple statements consume every result set before commit. `ExecuteAsync<T>` returns only the first result set. `ExecuteScalarAsync` takes its first row and column, returning `null` for an empty first result and `DBNull.Value` for SQL null. Non-generic `ExecuteAsync` returns the cumulative `RecordsAffected` reported by the SQLite provider. For scripts mixing writes with statements such as `CREATE TABLE` or `DROP TABLE`, this count can differ from the number of rows changed. If a later statement or read fails, an independent transactional session requests rollback. SQLite may still execute subsequent statements when disposing the reader after cancellation or a read failure. With an ambient transaction, explicitly roll back the root.

🚨 Never commit production connection strings. Use deployment-time configuration or a secret provider, grant the database identity only the required permissions, and verify destructive mutations against a disposable database first.

SQL placeholders are case-sensitive. Match the placeholder exactly in the parameter declaration or its alias. Callers may pass values by logical name without matching case. To correct a cached anonymous declaration, stop using the command, remove its registration and register it again with the correct spelling.

If one SQL statement uses both `@p1` and `:p1`, specify both full placeholders in the declarations or aliases. The unprefixed name `p1` generated for `?` is ambiguous in SQLite.

If an asynchronous import fails during enumeration or writing and disposing the input enumerator also fails, `AggregateException.InnerExceptions` retains the operation error followed by the disposal error. Primary key, unique and foreign key violations retain their structured exceptions and underlying SQLite errors.

## Compatibility and Testing

The host must provide `Zongsoft.Core` 9.0.0 or later and load `Zongsoft.Data` 9.0.0 or later.

Database behavior is not completely portable. Verify identifier casing, null and comparison rules, date/time precision, generated values, transaction semantics, and bulk-import constraints on the same server/provider versions used in production. Repository tests require an explicitly configured disposable database and are not ordinary offline unit tests.

## Related Resources

- [Zongsoft.Data user guide](../../README.md)
- [Driver implementation rules](../../AGENTS.md)
- [Data engine implementation skill](../../SKILL.md)
- [SQLite provider documentation](https://learn.microsoft.com/dotnet/standard/data/sqlite/)

## Plugin-Based Integration

Compose this feature through the host; a package reference supplies compile-time APIs, while plugin loading also requires deployed manifests and runtime assets. See [the complete plugin workflow](../../../Zongsoft.Plugins/README.md).

The manifest adds the driver to `/Workbench/Data/Drivers` and the connection-settings registry. Configure the exact driver key shown above, deploy the application's mapping, then obtain IDataAccessor from the host. Database creation/migration remains an explicit application operation.

| Runtime artifact | Source of truth |
| --- | --- |
| `Zongsoft.Data.SQLite` | [Zongsoft.Data.SQLite.plugin](src/Zongsoft.Data.SQLite.plugin) |
| File copying and dependencies | [Zongsoft.Data.SQLite.deploy](src/Zongsoft.Data.SQLite.deploy) |

Add this fragment to an existing host `.deploy` (retain Main and the host’s other base manifests; do not replace the whole file):

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data sqlite]
nuget:Zongsoft.Data.SQLite
```

Run `dotnet deploy` against a test deployment as explained in the workflow, with the host's `framework`, `platform`, `architecture` and, where needed, `site`. Pin compatible versions in real deployments; application dependencies such as databases, caches or commercial runtimes are still separate prerequisites.

Additional artifacts listed by the deployment manifest include `Zongsoft.Data.SQLite.plugin`. Retain assemblies, dependencies and satellite resource directories as well. Restart the host after deployment, check plugin loading and service/driver registration, then verify the workflow above; copied files alone do not prove that the feature is active.

### Native Dependency Troubleshooting

Windows x64 manual deployment requires a matching `e_sqlite3.dll` discoverable by the managed components. Do not assume a plugin's nested `runtimes` directory automatically joins native search paths. The project and deployment manifest use Microsoft.Data.Sqlite `11.0.1`, SQLitePCLRaw `3.0.5`, and `SQLite` `3.55.0`; retain the corresponding native assets when deploying.
