# Collector supervision sample

[English](README.md) | [简体中文](README.zh-Hans.md)

This sample runs several collectors in one process. [MySupervisable](MySupervisable.cs) reports every two seconds while sampling. [MySuperviser](MySuperviser.cs) checks consecutive errors and the time since the last report.

## Run the sample

Use the .NET 11 SDK from the framework root. No devices, database, or external services are required.

```shell
dotnet build Zongsoft.Core/src/Zongsoft.Core.csproj
dotnet run --project Zongsoft.Core/samples/superviser/Zongsoft.Samples.Superviser.csproj
```

[Program.cs](Program.cs) registers five idle collectors. S1 and S2 use the default 60-second timeout. S3 and S4 use 30 seconds. S5 inherits 10 seconds from the supervisor. Repeatedly running `info` or `info S5` does not extend the timeout.

## Try the commands

Enter `help` in the interactive terminal to list the commands. Each example uses a separate collector name.

| Command | Expected behavior |
| --- | --- |
| `create A --lifecycle:5s \| open A` | Starts reporting. After five seconds, `info A` still shows an advancing timestamp. |
| `pause A` | Pauses reporting. Use `resume A` before the deadline to resume. Pause again and wait more than five seconds for `Inactived`. |
| `create B --errors:1` | Allows one consecutive error. |
| `error B --round:2` | The second error triggers `Failed`. A normal report resets the count. |
| `create C --lifecycle:0s --errors:-1` | Disables both inactivity and error limits. |
| `close C` | Stops reporting and ends this registration with `Completed`. |
| `remove S1` | Cancels only S1 with `Manual`. Other collectors keep running. |
| `reset` | Cancels all registrations with `Manual` and all pending reconnects. |
| `exit` | Exits and releases resources. |

The sampling interval is two seconds. If samples keep the registration active, set the inactivity timeout above two seconds and allow for scheduling delays, for example `--lifecycle:5s`. A shorter timeout can cause a healthy collector to expire repeatedly and reconnect each time if automatic reconnection is enabled.

The default scan interval is one second. A late report cannot revive an expired registration. A tolerated error refreshes the activity timestamp. To handle a disconnection immediately, return `true` from `OnError` for the appropriate exception.

Reports are delivered directly. Calls to `OnError` can overlap. Each call receives the consecutive count at the time of that error. Returning `true` ends that registration. Return promptly and schedule reconnection and network requests separately.

## Send a heartbeat without sampling

```text
create H --lifecycle:10s --errors:1
error H
heartbeat H
error H
info H
remove H
```

Run the first five commands within ten seconds. Even before sampling starts or after `pause H`, `heartbeat H` sends one activity report, refreshes the deadline and resets the consecutive error count. The heartbeat command prints no success message. Both errors show a count of 1, confirming that the heartbeat reset the count. `info H` shows `Stopped | Observed` and the last sample time stays unchanged. To keep the registration active, send another heartbeat before each deadline.

## Reconnect after a failure

```text
create R --lifecycle:10s --errors:0 --reconnect
open R
error R
```

The first error triggers `Failed`. The sample waits two seconds, reopens the same collector and registers it again with its original name and settings. Run `info R` during the delay to see the pending reconnect. After `R reconnected.` appears, `info R` should show `Running | Observed`. Run `pause R` and leave it idle for more than ten seconds to trigger another reconnect when the scan detects inactivity.

Reconnection is off by default. Only collectors created with `--reconnect` reconnect after `Failed` or `Inactived`. Use `remove R` to cancel just this registration or its pending reconnect. `close R` stops the collector and also cancels a pending reconnect. The name stays reserved during the delay. The `open` and `resume` commands leave sampling stopped until the collector reconnects.

## Cancellation and disposal

For a single cancellation the supervisor releases the subscription, notifies the collector, and raises `Unsupervised`. A failed subscription disposal reaches the caller after the notifications. Bulk, scan and deferred cleanup log failures and continue. Cancellation during `Supervised` removes the registration immediately and defers cleanup until the event returns. Event and cancellation callback failures go to diagnostics and leave the state change in place.

The sample retains collectors scheduled to reconnect and disposes of all others when supervision ends. `reset` and `exit` also release all collectors waiting to reconnect. Running `create` after disposal creates a new instance.

## Register again

The first object registered for a key wins. Duplicate calls share the cancellation handle. Any holder can cancel the registration by disposing of it. Use `ReferenceEquals(handle.Observable, collector)` to check which object owns the key. If another object owns it, dispose of the unused collector and leave the shared handle alone. A handle returned during initialization does not guarantee successful subscription.

A collector accepts one observer at a time. An application that needs to reuse a collector can keep the instance, register it after the previous subscription and callbacks end, and dispose of it when finished.

```csharp
using var superviser = new MySuperviser();
using var collector = new MySupervisable("S1");

// Attach to a running collector. Earlier reports are not replayed.
collector.Open();
superviser.Supervise(collector.Name, collector);
collector.Error();
collector.Close();

// Wait for completion callbacks to return before reusing this instance.
superviser.Supervise(collector.Name, collector);
collector.Open();
```

Use `Observer?.OnNext(value)` for activity or a heartbeat and `Observer?.OnError(error)` for errors. Capture the current `Observer` when starting asynchronous work. Concurrent and reentrant reports may overlap. Calling `Observer?.OnCompleted()` ends the subscription immediately. Disposing the subscription sends no completion. Neither waits for reports in progress. The application coordinates shutdown, reuse and final disposal of the collector.
