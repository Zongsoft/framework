# Zongsoft.Data.Influx Data Driver Plugin Library

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.Influx)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Data.Influx)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## Overview

[**Z**ongsoft.**D**ata.**I**nflux](https://github.com/Zongsoft/framework/tree/main/Zongsoft.Data/drivers/influx) is a low-level data engine driver in the [_**Z**ongsoft_](https://github.com/Zongsoft/framework) open-source framework. It provides access to [_**I**nflux**DB**_](https://www.influxdata.com) and is transparent to upper-layer applications; deploy this plugin library to the application plugin directory to enable it.


## Script probing

`accessor.Explorer.Probers["Influx"].ProbeAsync(script, cancellation)`

Use `$name` value parameters primarily in `WHERE` predicates, as in `WHERE store_id = $store`. Names are case-sensitive. For a logical parameter named `Store`, probing supplies the alias `store`. Probing returns parameter declarations only and leaves `Result` null.

## When to Use This Driver

Choose this package when a Zongsoft data model is stored in InfluxDB 3. The public application contract remains `IDataAccess`/`IDataService<T>`; this package translates expressions and mutations into the database dialect and creates connections through InfluxDB3.Client.

InfluxDB is a time-series system. Measurements, tags, fields, timestamps, buckets/databases, and its query language do not behave like relational tables; model and test those semantics explicitly.

## Installation and Plugin Deployment

```shell
dotnet add package Zongsoft.Data.Influx
```

Deploy `Zongsoft.Data.Influx.plugin` with the assembly. The manifest registers the connection-settings driver during environment initialization and the data driver under the workbench. A NuGet reference without the plugin manifest does not activate the driver in a plugin host.

## Connection Configuration

The development driver uses InfluxDB3.Client 1.10.0. The `Timeout` connection setting applies to both queries and writes. It defaults to 15 seconds.

```xml
<options>
	<option path="/Data">
		<connectionSettings default="Application">
			<connectionSetting connectionSetting.name="Application"
			                   driver="Influx"
			                   value="Server=http://127.0.0.1:8181;Database=docs;Token=REPLACE_WITH_TEST_TOKEN;Precision=ms" />
		</connectionSettings>
	</option>
</options>
```

The `driver` value is case-insensitive but should use the canonical `Influx` spelling. The `value` follows the [Core settings contract](../../../Zongsoft.Core/docs/settings.md): it contains explicit driver parameters and extension properties. `GetOptions()` maps driver parameters to the native options consumed by InfluxDB3.Client; extension properties remain in the framework settings and its complete `Value`. For native provider capabilities, consult the [provider documentation](https://docs.influxdata.com/influxdb3/) for supported keywords.

> 💡 Keep entity mappings, criteria, paging, transactions, and `IDataAccess` usage in the shared [Zongsoft.Data guide](../../README.md). Switching drivers should not require application services to depend on provider connection classes.

The connection string uses [this driver's public settings model](src/Configuration/InfluxConnectionSettings.cs), which does not necessarily expose every underlying SDK keyword. Examples target local test environments only. Prepare databases, accounts and permissions, and replace explicitly marked test credentials; this is not a server initialization script.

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

Fields, tags, and query parameters represent `DateOnly` and `TimeOnly` as ISO 8601 text. Inserts and bulk imports omit fields and tags set to `null` or `DBNull.Value`. Each point needs at least one non-null field. Omitting a value neither creates a column nor clears an existing value.

A property marked with `hint="timestamp"` maps to the InfluxDB `time` column. A `DateOnly` timestamp represents midnight UTC on that date, including `1970-01-01`. A standalone `TimeOnly` cannot be a timestamp.

Ambient transactions allow queries, existence checks, aggregates and read-only named commands. Writes and ordinary imports throw `NotSupportedException`. Use `TransactionContext.SuppressAsync` for independent writes. These writes survive an outer rollback.

Use the asynchronous methods on `IDataAccess` / `IDataService<T>` and consume query results with `await foreach`. Await transaction completion, rollback, and resource disposal. Imports accept in-memory collections and asynchronous sources, and operations propagate cancellation tokens. This driver is incomplete. Asynchronous APIs do not imply support for every query or write operation; unsupported operations fail explicitly. Verify the capabilities required by your application.

🚨 Never commit production connection strings. Use deployment-time configuration or a secret provider, grant the database identity only the required permissions, and verify destructive mutations against a disposable database first.

The Influx 1.4.0 driver (in development) supports logical `!`. In InfluxDB 3 SQL, `~` matches a regular expression. The driver throws `NotSupportedException` when translating the bitwise complement `~Operand` to SQL.

## Compatibility and Testing

The host must provide `Zongsoft.Core` 8.10.0 or later and load `Zongsoft.Data` 8.5.0 or later.

Database behavior is not completely portable. Verify identifier casing, null and comparison rules, date/time precision, generated values, transaction semantics, and bulk-import constraints on the same server/provider versions used in production. Repository tests require an explicitly configured disposable database and are not ordinary offline unit tests.

## Unit Testing

Follow the [driver container test instructions](../../README.md#driver-tests) using the [start](test/Zongsoft.Data.Influx-pod.start.cmd) and [stop](test/Zongsoft.Data.Influx-pod.stop.cmd) scripts in [test](test). Tests use the local `zongsoft` database on port `8181`. If set, `ZONGSOFT_INFLUX_TEST_CONNECTION_STRING` overrides the local connection.

## Related Resources

- [Zongsoft.Data user guide](../../README.md)
- [Driver implementation rules](../../AGENTS.md)
- [Data engine implementation skill](../../SKILL.md)
- [InfluxDB 3 provider documentation](https://docs.influxdata.com/influxdb3/)

## Plugin-Based Integration

Compose this feature through the host; a package reference supplies compile-time APIs, while plugin loading also requires deployed manifests and runtime assets. See [the complete plugin workflow](../../../Zongsoft.Plugins/README.md).

The manifest adds the driver to `/Workbench/Data/Drivers` and the connection-settings registry. Configure the exact driver key shown above, deploy the application's mapping, then obtain IDataAccess from the host. Database creation/migration remains an explicit application operation.

| Runtime artifact | Source of truth |
| --- | --- |
| `Zongsoft.Data.Influx` | [Zongsoft.Data.Influx.plugin](src/Zongsoft.Data.Influx.plugin) |
| File copying and dependencies | [Zongsoft.Data.Influx.deploy](src/Zongsoft.Data.Influx.deploy) |

Add this fragment to an existing host `.deploy` (retain Main and the host’s other base manifests; do not replace the whole file):

```ini
[plugins zongsoft data]
nuget:Zongsoft.Data

[plugins zongsoft data influx]
nuget:Zongsoft.Data.Influx
```

Run `dotnet deploy` against a test deployment as explained in the workflow, with the host's `framework`, `platform`, `architecture` and, where needed, `site`. Pin compatible versions in real deployments; application dependencies such as databases, caches or commercial runtimes are still separate prerequisites.

Additional artifacts listed by the deployment manifest include `Zongsoft.Data.Influx.plugin`. Retain assemblies, dependencies and satellite resource directories as well. Restart the host after deployment, check plugin loading and service/driver registration, then verify the workflow above; copied files alone do not prove that the feature is active.
