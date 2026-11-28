# Zongsoft.Externals.Hangfire Extension Plugin Library

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.Hangfire)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Externals.Hangfire)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

## Overview

`Zongsoft.Externals.Hangfire` adapts [Hangfire](https://www.hangfire.io/) to the Zongsoft scheduling abstractions. It provides:

- `IScheduler<SchedulerOptions.Cron>` for recurring jobs driven by Cron expressions.
- `IScheduler<SchedulerOptions.Latency>` for one-off jobs executed after a delay.
- A background `Server` worker that dispatches jobs to Zongsoft `IHandler` instances.
- Optional Redis storage and ASP.NET Core Dashboard integration.

With the plugin loaded, `Zongsoft.Scheduling.Scheduler.GetScheduler(options)` resolves the Hangfire scheduler for either option type.

The library targets .NET 10 and .NET 11. Hangfire storage must be configured before the scheduler or server starts.

## Packages

| Package | Purpose |
| --- | --- |
| `Zongsoft.Externals.Hangfire` | Core scheduler and background server integration. |
| `Zongsoft.Externals.Hangfire.Storages.Redis` | Hangfire storage backed by `Zongsoft.Externals.Redis`. |
| `Zongsoft.Externals.Hangfire.Web` | Registers Hangfire services and maps the Dashboard in a Zongsoft web application. |

Install the packages required by the host:

```shell
dotnet add package Zongsoft.Externals.Hangfire
dotnet add package Zongsoft.Externals.Hangfire.Storages.Redis
dotnet add package Zongsoft.Externals.Hangfire.Web
```

## Plugin setup

Load `Zongsoft.Externals.Hangfire.plugin` to register the schedulers. A daemon host should also load `Zongsoft.Externals.Hangfire-daemon.plugin`; it creates and starts the background server and exposes `/Workbench/Scheduler/Handlers` as the handler registration point.

Choose and configure exactly one Hangfire `JobStorage`. The Redis adapter is available through `Zongsoft.Externals.Hangfire.Storages.Redis.plugin` and uses the `Hangfire` connection setting from the Zongsoft Redis settings provider.

## Server configuration

The server reads options from `Externals/Hangfire/Server`. The packaged defaults set the schedule polling interval to 10 seconds:

```xml
<options>
	<option path="Externals/Hangfire">
		<server scheduleInterval="10s" />
	</option>
</options>
```

Supported server attributes:

| Attribute | Description |
| --- | --- |
| `queues` | Queue names processed by this server. |
| `workerCount` | Number of concurrent Hangfire workers. |
| `stopTimeout` | Grace period when stopping the server. |
| `shutdownTimeout` | Maximum server shutdown duration. |
| `scheduleInterval` | Polling interval for scheduled jobs. |
| `heartbeatInterval` | Interval between server heartbeats. |
| `checkInterval` | Interval used to check inactive servers. |
| `serverTimeout` | Time after which a server is considered inactive. |

Only positive numeric or duration values override Hangfire defaults. When the worker is named something other than `Server`, its Hangfire server name is emitted as `<worker-name>@<machine-name>`.

## Register a handler

The real [sample plugin](samples/Zongsoft.Externals.Hangfire.Samples.plugin) registers [MyHandler](samples/MyHandler.cs), a `HandlerBase<object>` that logs its argument, parameters and process-local invocation count:

```xml
<extension path="/Workbench/Scheduler/Handlers">
	<object name="MyHandler" type="Zongsoft.Externals.Hangfire.Samples.MyHandler, Zongsoft.Externals.Hangfire.Samples" />
</extension>
```

Deploy the sample assembly and its full manifest, not just this extension fragment. Each running server whose collection contains that name receives dispatched jobs. The name is persisted with jobs; changing it can orphan queued work. This sample does not generate business reports.

## Schedule jobs

The following API adaptation schedules the existing `MyHandler` sample through the public scheduler contract. Run it only after daemon/storage/sample plugin composition, with isolated test storage:

```csharp
using Zongsoft.Services;
using Zongsoft.Scheduling;

var services = ApplicationContext.Current.Services;
var cron = services.ResolveRequired<IScheduler<SchedulerOptions.Cron>>();
var latency = services.ResolveRequired<IScheduler<SchedulerOptions.Latency>>();

var recurring = await cron.ScheduleAsync(
	"MyHandler", "Zongsoft.Externals.Hangfire.Samples",
	new SchedulerOptions.Cron("hangfire-samples", "0 2 * * *", TimeZoneInfo.Utc),
	CancellationToken.None);

var delayed = await latency.ScheduleAsync(
	"MyHandler", "Zongsoft.Externals.Hangfire.Samples",
	new SchedulerOptions.Latency(TimeSpan.FromMinutes(5)),
	CancellationToken.None);
```

Read the recurring registration with `recurring.GetJobAsync()` and use `recurring.Identifier` to trigger or remove it. `cron.Jobs` lists recurring registrations owned by this adapter. `latency.Jobs` lists its one-off jobs visible in the native monitoring indexes. Hangfire manages individual recurring executions. `Jobs.GetAsync(JobStatus.Pending, page)` combines delayed and enqueued jobs before paging. Delayed retries also count as `Pending`. By ID, a job waiting for a continuation prerequisite (`Awaiting`) also reads as `Pending`. Hangfire's `Succeeded` maps to `Succeed`. A recurring job stays `Running` while any of its executions are active. Pagination reflects the states visible at query time, so index changes can affect results across pages and the matching total is unknown. The adapter reports the observed running count for recurring jobs. Lifetime trigger and failure counts are unavailable. Remove recurring test registrations after use. The [scheduling command](../../Zongsoft.Commands/src/Scheduling/ScheduleCommand.cs) outputs job identifiers.

## Command integration

The generic `Scheduler`, `Schedule`, `Reschedule`, and `Unschedule` commands are provided by the `Zongsoft.Commands` package under `Zongsoft.Scheduling.Commands`. Load `Zongsoft.Commands.plugin` when command-line scheduling is required; the Hangfire package itself no longer owns those commands.

## Web Dashboard

Loading `Zongsoft.Externals.Hangfire.Web.plugin` registers Hangfire with the ASP.NET Core host and calls `UseHangfireDashboard()` during application initialization. Configure Dashboard authorization and routing according to the security requirements of the hosting application; do not expose the Dashboard publicly without access controls.

## Samples

See the [sample project](samples) for a minimal handler plugin. Storage-specific and web-specific projects are available under [storages](storages) and [web](web).

## Plugin-Based Integration

Compose this feature through the host; a package reference supplies compile-time APIs, while plugin loading also requires deployed manifests and runtime assets. See [the complete plugin workflow](../../Zongsoft.Plugins/README.md).

The manifest selects `Zongsoft.Externals.Hangfire-${site}.plugin`; the daemon variant contributes the scheduler and startup worker. Deploy a storage adapter such as Redis and configure it before enabling the worker. A Web dashboard is a separate package, not a worker host.

| Runtime artifact | Source of truth |
| --- | --- |
| `Zongsoft.Externals.Hangfire.Daemon` | [Zongsoft.Externals.Hangfire-daemon.plugin](src/Zongsoft.Externals.Hangfire-daemon.plugin) |
| `Zongsoft.Externals.Hangfire` | [Zongsoft.Externals.Hangfire.plugin](src/Zongsoft.Externals.Hangfire.plugin) |
| File copying and dependencies | [Zongsoft.Externals.Hangfire.deploy](src/Zongsoft.Externals.Hangfire.deploy) |

Add this fragment to an existing host `.deploy` (retain Main and the host’s other base manifests; do not replace the whole file):

```ini
[plugins zongsoft externals hangfire]
nuget:Zongsoft.Externals.Hangfire
```

Run `dotnet deploy` against a test deployment as explained in the workflow, with the host's `framework`, `platform`, `architecture` and, where needed, `site`. Pin compatible versions in real deployments; application dependencies such as databases, caches or commercial runtimes are still separate prerequisites.

Additional artifacts listed by the deployment manifest include `Zongsoft.Externals.Hangfire.option`, `Zongsoft.Externals.Hangfire.plugin`, `Zongsoft.Externals.Hangfire-${site}.plugin`. Retain assemblies, dependencies and satellite resource directories as well. Restart the host after deployment, check plugin loading and service/driver registration, then verify the workflow above; copied files alone do not prove that the feature is active.
