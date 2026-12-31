# 采集器监测范例

[English](README.md) | [简体中文](README.zh-Hans.md)

本例在同一个进程中模拟多个采集器。[MySupervisable](MySupervisable.cs) 启动采集后每两秒报告一次数据，[MySuperviser](MySuperviser.cs) 按连续错误次数和最后活动时间决定何时结束监测。

## 运行范例

使用 .NET 11 SDK 在 framework 根目录执行以下命令。无需连接设备、数据库或外部服务。

```shell
dotnet build Zongsoft.Core/src/Zongsoft.Core.csproj
dotnet run --project Zongsoft.Core/samples/superviser/Zongsoft.Samples.Superviser.csproj
```

[Program.cs](Program.cs) 启动时注册五个采集器。S1、S2 使用默认的 60 秒期限，S3、S4 使用 30 秒期限，S5 使用监测器配置的 10 秒期限。启动时都未开始采集。反复运行 `info` 或 `info S5` 不会续期。

## 监测操作

在交互终端输入 `help` 查看命令。以下示例使用各自的采集器名称。

| 命令 | 预期行为 |
| --- | --- |
| `create A --lifecycle:5s \| open A` | 开始上报。超过 5 秒后执行 `info A`，时间戳仍在更新。 |
| `pause A` | 暂停上报。期限内执行 `resume A` 可恢复。再次暂停并等待超过 5 秒，监测器会报告 `Inactived`。 |
| `create B --errors:1` | 允许连续报告一次错误。 |
| `error B --round:2` | 第二次错误导致 `Failed`。正常数据报告会将错误计数清零。 |
| `create C --lifecycle:0s --errors:-1` | 同时禁用失活期限和错误次数限制。 |
| `close C` | 停止上报，以 `Completed` 结束本轮监测。 |
| `remove S1` | 以 `Manual` 单独取消 S1 的监测，其他采集器继续运行。 |
| `reset` | 以 `Manual` 取消全部监测，并取消所有等待中的重连。 |
| `exit` | 退出并释放资源。 |

采样周期为 2 秒。依靠采样报告保活时，失活期限应大于 2 秒，并为调度延迟留出余量，例如 `--lifecycle:5s`。期限过短会导致正常采集的实例反复失活，启用自动重连时还会反复重连。

监测器默认每秒检查一次。已超过期限的报告无法恢复原注册。允许继续运行的错误报告也会刷新活动时间。需要对断联立即作出反应时，在 `OnError` 中根据业务异常返回 `true`。

报告直接送达，`OnError` 可能并发执行。监测器按收到错误时的连续次数调用该方法，返回 `true` 会结束原监测关系。请快速返回，交给业务系统另行安排重连和网络请求。

## 独立心跳

```text
create H --lifecycle:10s --errors:1
error H
heartbeat H
error H
info H
remove H
```

在 10 秒内执行前五条命令。即使尚未启动采集或已用 `pause H` 暂停，`heartbeat H` 也能单独报告一次活动，刷新失活期限并清零连续错误次数。心跳命令不输出成功提示。可从两次错误的计数均为 1 看出心跳已生效。`info H` 显示 `Stopped | Observed`，最后采样时间保持不变。需要持续保活时，请在每次到期前再次发送心跳。

## 故障后重连

```text
create R --lifecycle:10s --errors:0 --reconnect
open R
error R
```

首次错误就会触发 `Failed`。范例程序等待两秒，重新打开原采集器，再用原名称和配置注册。等待期间执行 `info R` 可看到重连提示。看到 `R reconnected.` 后执行 `info R`，状态应为 `Running | Observed`。执行 `pause R`，保持静默超过 10 秒，扫描发现失活后也会触发重连。

重连默认关闭。只有指定了 `--reconnect` 的采集器才会在 `Failed` 或 `Inactived` 后自动重连。执行 `remove R` 可单独取消监测或取消等待中的重连。`close R` 主动结束采集，也会取消等待。等待期间名称保留，终端的 `open` 和 `resume` 命令都不会提前启动采样。

## 取消与释放

单独取消时，监测器先释放订阅凭证，再通知采集器并触发 `Unsupervised`。凭证释放失败会在通知后抛给调用方。批量、扫描和延迟清理会记录失败并继续。`Supervised` 期间取消会立即移除注册，等通知返回后再清理。事件和取消通知发生异常时写入诊断，已完成的状态变更仍然有效。

范例程序保留需要重连的采集器，其余采集器在监测结束时释放。`reset` 和 `exit` 也会释放所有等待重连的采集器。释放后再次执行 `create` 会创建新实例。

## 重新注册

同一键只监测首次注册的对象。重复注册得到共享取消凭证，任何持有者释放它都会取消本轮监测。使用 `ReferenceEquals(handle.Observable, collector)` 检查注册对象。遇到键冲突时不要释放已有凭证，释放自己创建但未采用的采集器即可。初始化期间取得凭证不保证订阅已成功。

同一采集器只允许一个观察者。如果应用需要复用实例，可以保留采集器，在本轮订阅和通知结束后重新注册，最后再由应用释放。

```csharp
using var superviser = new MySuperviser();
using var collector = new MySupervisable("S1");

// 可以接入已运行的采集器，之前的报告不会补发。
collector.Open();
superviser.Supervise(collector.Name, collector);
collector.Error();
collector.Close();

// 等本轮完成通知退出后，再次使用原实例。
superviser.Supervise(collector.Name, collector);
collector.Open();
```

采集器通过 `Observer?.OnNext(value)` 报告活动或心跳，通过 `Observer?.OnError(error)` 报告故障。开始异步工作时保存本轮 `Observer`。并发或重入报告可以同时到达。`Observer?.OnCompleted()` 立即结束本轮订阅，主动退订不触发完成。两者都不等待在途报告。由业务方协调同一实例的关闭、复用和最终释放。
