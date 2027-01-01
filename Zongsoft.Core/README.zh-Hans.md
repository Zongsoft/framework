# Zongsoft Core

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Core)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Core)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) | [简体中文](README.zh-Hans.md)

-----

## 概述

_**Z**ongsoft.**C**ore_ 是 [_**Z**ongsoft Framework_](https://github.com/Zongsoft/framework) 的基础类库。它提供框架其它包共同依赖的抽象接口、基类、工具 API 和基础设施组件。

当前项目目标框架为 `net10.0` 和 `net11.0`，根命名空间为 `Zongsoft`，并以 `Zongsoft.Core` NuGet 包发布。项目集成了 `Microsoft.Extensions.*` 体系中的依赖注入、配置、选项、宿主抽象、对象池和内存缓存等能力。

## 安装

```powershell
dotnet add package Zongsoft.Core
```

## 包含内容

该包覆盖面较广，是 _**Z**ongsoft_ 其它上层包的公共基础层。主要能力如下：

- **通用工具** _(`Zongsoft.Common`)_
  > 类型转换、随机数、序列、断言谓词、计时器、位向量、字符串/类型/URI 扩展、时间戳、异步锁和验证接口。变量来源包括契约 [`IVariables`](docs/variables.zh-Hans.md#变量契约)、忽略大小写的内存变量字典 `Variables`、[通过 `Variables.Wrap()` / `ToVariables()` 获取的字典实时视图](docs/variables.zh-Hans.md#字典变量视图)，以及[环境变量实时视图 `Variables.Environments()`](docs/variables.zh-Hans.md#环境变量视图)。
  >
  > [`TypeAlias`](src/Common/TypeAlias.cs) 用 `+` 连接嵌套类型，每层只写自己声明的泛型实参。`typeof(Dictionary<string, int>.KeyCollection).GetAlias()` 生成 `Dictionary<String, Int32>+KeyCollection`。数组按 C# 的顺序从外到内标记维数。`Int32[][,]` 是元素为二维数组的一维数组，`Int32[,][]` 是元素为一维数组的二维数组。`Int32[]` 表示下标从零开始的向量，`Int32[*]` 表示 `typeof(int).MakeArrayType(1)` 返回的非向量一维数组类型。别名不记录数组实例的下界。用 `TypeAlias.Parse()` 还原类型时，请保留程序集名，例如 `List<Uri@System.Private.Uri>`。
  >
  > [DecimalUtility.TryParseExact](src/Common/DecimalUtility.cs) 按固定区域格式解析十进制数，支持科学计数法。输入无效、溢出或需要舍弃有效数字时，返回 false 并将结果置零。
- **数量与金额** _(`Zongsoft.Quantities`)_
  > 查找单位与币种、换算数量、解析金额，并按单价计算总额。[数量、金额与单价](docs/quantities.zh-Hans.md)
- **集合** _(`Zongsoft.Collections`)_
  > 层次节点、分类树、参数包、同步集合、队列、对象池，以及集合和字典扩展。
  > [`NamedCollection<T>`](src/Collections/NamedCollection.cs) 和 [`ReadOnlyNamedCollection<T>`](src/Collections/ReadOnlyNamedCollection.cs) 支持按位置和名称访问元素，默认忽略名称大小写。只读集合在构造时固定成员和顺序，保留元素引用。
- **组件模型** _(`Zongsoft.Components`)_
  > 命令基础设施、命令行解析、[命令选项变量与开关](docs/variables.zh-Hans.md#命令选项变量)、事件交换、特性管道、重试/回退/熔断/限流/超时特性、状态机、工作者、监视器、处理器、执行器、过滤器、转换器和标识符。
- **配置** _(`Zongsoft.Configuration`)_
  > [普通设置（Settings）与连接设置（ConnectionSettings）](docs/settings.zh-Hans.md)、配置绑定和识别、[XML 配置提供程序与处理指令](docs/xml-configuration.zh-Hans.md)、[数据库配置](docs/settings.zh-Hans.md#数据库配置)、[Profile/INI 解析、指令扩展及变量视图](docs/profiles.zh-Hans.md)，以及与 `Microsoft.Extensions.Options` 的集成。
- **数据抽象** _(`Zongsoft.Data`)_
  > 查询条件、条件集合、范围、分页、排序、操作数、模型描述、数据访问/数据服务契约、操作选项和事件、元数据模型、归档契约和事务基础类型。
  > `DataType.Get(typeof(byte[]))` 返回 `DataType.Binary`，与 `DataType.Get("byte[]")` 一致。二进制值数组使用 `byte[][]`，单字节数值数组可显式声明为 `tinyint[]`。
  >
  > 通过 [`IDataExplorer`](src/Data/IDataExplorer.cs) 浏览映射对象并查找指定驱动的 [`IDataProber`](src/Data/IDataProber.cs)。引入 `Zongsoft.Data.Exploring` 后，可对模型描述或实体调用 `ToTablature()`，对命令调用 `ToProcedure()`。 `Procedure.Mutability` 表示操作的读写特性。`null` 表示未知，`DataCommandMutability.None` 表示只读。
  >
  > 在属性登记完成后，用 `entity.SetKey("Store", "Id")` 按顺序定义整个主键，`entity.SetKey()` 清除主键。实体和模型单值属性的 `IsPrimaryKey` 都是只读的。实体绑定到映射后，其属性不能转移给其他实体。
  >
  > 在模型上用 `[Model(Key = [nameof(Store), nameof(Id)])]` 按逻辑属性名声明主键。特性会将键成员设为不可空、可排序。手工设置 `model.Key` 时请使用 `model.Properties` 中的单值属性实例，这只改变主键及其顺序。赋值 `null` 或空数组可清除主键。`ToEntity()`、`ToTablature()` 和 JSON 中的主键名称数组均保持这一顺序。
  >
  > `ToTablature()` 按名称合并继承成员，忽略大小写，采用最近的声明。主键按声明顺序引用最终字段。转换模型的跳跃关联（如 `Store:Owner`）时，请提供目标属性类型或可解析的直接导航。无法确定目标时会抛出 `InvalidOperationException`。已知变化性且脚本没有参数时，可以调用 `prober.ProbeAsync(mutability, script, cancellation)`。
- **服务** _(`Zongsoft.Services`)_
  > 应用上下文和应用模块、服务注册/发现辅助类型、依赖元数据、模块化服务、服务访问器和分布式锁抽象。
- **缓存** _(`Zongsoft.Caching`)_
  > 内存缓存封装、淘汰/变更事件、缓存扫描器、分布式缓存契约，以及用于批量聚合写入的 `Spooler<T>`。
  >
  > `GetOrCreate` 和 `GetOrCreateAsync` 并发未命中同一键时，工厂可能执行多次。键的哈希和相等比较应稳定、快速，不得重入修改缓存。
  >
  > `Remove(key, out value)` 删除前按引用复核值。键已消失或引用不同则返回 `false`，输出 `null`。同一引用或两个 `null` 视为相同。删除与自动过期、压缩之间不保证原子性，返回成功不代表调用方独占该值的释放权。
  >
  > 自定义 `IChangeToken` 的状态读取、注册和注销应快速完成，不应抛出异常或重入修改缓存。允许同步发送变更通知。注册失败不保证回滚，注销异常写入诊断信息，其他条目继续清理。
  >
  > `MemoryCache.Dispose()` 解除 `Limited` 和 `Evicted` 订阅并清理条目的变更回调，不等待已开始的通知。释放后仍可退订，新增订阅会抛出 `ObjectDisposedException`。`MemoryCache.Shared` 忽略释放请求。
- **通信与消息** _(`Zongsoft.Communication`、`Zongsoft.Messaging`)_
  > [网络地址与协议值](docs/networking.zh-Hans.md)、通道、监听器、发送器、接收器、请求/响应、传输器、分包器、通知器、消息队列、生产者/消费者、轮询器和队列选项抽象。
- **诊断与遥测** _(`Zongsoft.Diagnostics`)_
  > 日志契约、控制台/文本/XML 日志器和格式化器、诊断配置、遥测仪表、指标描述和导出器启动契约。
- **IO 与硬件** _(`Zongsoft.IO`)_
  > 虚拟文件系统契约和本地实现、路径解析、[Searcher 本地通配搜索](docs/searcher.zh-Hans.md)、MIME 辅助方法、压缩工具、二进制/文本读取扩展和硬件档案模型。
- **安全** _(`Zongsoft.Security`)_
  > Claims 辅助方法、凭证、证书、密钥/签名契约、密码工具、认证/授权流程、用户、角色、权限和权限评估器。
- **序列化** _(`Zongsoft.Serialization`)_
  > 序列化契约、JSON 序列化辅助方法、序列化选项、命名约定、成员特性和 System.Text.Json 转换器。
- **表达式** _(`Zongsoft.Expressions`)_
  > 词法分析器/分词器基础设施、表达式求值契约和语法异常。
- **文本与模板** _(`Zongsoft.Text`、`Zongsoft.Text.Templating`)_
  > 正则文本处理、模板契约，以及[文本模板求值、成员导航、格式化和诊断](docs/expressions.zh-Hans.md)。
- **反射** _(`Zongsoft.Reflection`)_
  > 高性能反射辅助方法，以及成员表达式解析和求值。
- **运行时辅助** _(`Zongsoft.Resources`、`Zongsoft.Scheduling`、`Zongsoft.Versioning`、`Zongsoft.Terminals`)_
  > 资源定位、触发器抽象、语义化版本解析，以及终端/控制台命令执行。

## 异步作用域

用 [`Zongsoft.Common.Scoper`](src/Common/Scoper.cs) 标记一段逻辑执行流。每个需要单独检查的资源持有一个实例。下面的回调允许独立调用并行执行，并拒绝同一调用链内的重入。

```csharp
private readonly Zongsoft.Common.Scoper _scoper = new();

public async ValueTask InvokeAsync(Func<ValueTask> callback)
{
	if(_scoper.IsEntered)
		throw new InvalidOperationException();

	using var scope = _scoper.Enter();
	await callback();
}
```

作用域可嵌套并随执行上下文传播。建议使用 `using` 从内向外依次退出，长时间循环中应先退出本次作用域再进入下一次。释放返回的对象只撤销本次登记，已捕获该登记的子任务也会看到它失效。用 `Scoper.Enter(first, second)` 同时进入多个作用域。它不提供互斥，也不会取消已启动的任务。

## 共享异步结果

[`Zongsoft.Common.Completion<T>`](src/Common/Completion.cs) 包装已有任务。多个调用方可以直接 `await` 同一个结果，也可以单独取消自己的等待。下面的示例中，`operation` 是已有的 `Task<int>`，`owner` 是负责完成该任务的操作所使用的 `Scoper`。

```csharp
var completion = new Zongsoft.Common.Completion<int>(operation, owner);
var value = await completion.WaitAsync(cancellation).ConfigureAwait(false);
var sameValue = await completion;
```

可以不指定作用域，也可以指定多个作用域。任务尚未完成时，在任一指定作用域内发起等待会得到 `InvalidOperationException`，即使传入的令牌已经取消。任务完成后，等待者可以直接取得结果或观察原始故障与取消。请勿使用未初始化的 `default(Completion<T>)`。

作用域检查发生在调用 `WaitAsync`、`GetAwaiter` 或 `ConfigureAwait` 时。在作用域外提前取得的任务或等待器不会再次检查，避免在负责产生结果的回调中等待它们。共享布尔结果可以通过 [`Feature.Defer`](docs/event-dispatching.zh-Hans.md) 用作事件投递条件。

## 数据库值转换

引入 `System.Data` 和 `Zongsoft.Data` 后，可以调用 `DbType.ConvertValue(value)` 转换数据库值。传入 `null` 或 `DBNull.Value` 时，结果均为 `DBNull.Value`。

```csharp
var timestamp = new DateTimeOffset(2024, 2, 29, 23, 30, 0, TimeSpan.FromHours(-8));
var date = (DateOnly)DbType.Date.ConvertValue(timestamp);
var time = (TimeOnly)DbType.Time.ConvertValue(timestamp);
var missing = DbType.Date.ConvertValue(null);
```

从 `DateTimeOffset` 提取日期和时刻时，使用原偏移量下的值。示例中的结果为 `2024-02-29` 和 `23:30:00`。`DbType.Time` 接受大于或等于零且小于 24 小时的 `TimeSpan`。将 UTC `DateTime` 转为 `DbType.DateTimeOffset` 时，结果的偏移量为零。

## 时间范围

`Zongsoft.Data.Range<T>` 支持 `DateTime`、`DateOnly` 和 `DateTimeOffset` 的起止值、单值及开放边界。文本使用 `起始值~截止值`，留空、独立的 `?` 或 `*` 表示无边界，允许一层配对的外层圆括号。区间包含两端，起止值反向时自动交换。

```csharp
var dates = Zongsoft.Data.Range<DateOnly>.Parse("2026-11-01~2026-11-30");
var today = Zongsoft.Data.Range.Timing.Today<DateOnly>();
var year = Zongsoft.Data.Range.Timing.Year<DateTimeOffset>(2026);
var day = Zongsoft.Data.Range.Timing.Day(DateTimeOffset.Now);
var recent = Zongsoft.Data.Range<DateTimeOffset>.Parse("last(3d)");
```

`Range.Timing` 的泛型方法支持上述三种类型，原有无类型参数的入口返回 `Range<DateTime>`。`Day(DateOnly)` 返回该日期的单值区间，`Day(DateTimeOffset)` 使用实参日期并保留其偏移量。`Day<DateTimeOffset>(DateTime)` 按实参的 `Kind` 解释时间，UTC 输入生成零偏移量区间。

三种类型均支持 `today`、`tomorrow`、`yesterday`、`thisweek`、`lastweek`、`thismonth`、`lastmonth`、`thisyear`、`lastyear`，以及 `year(2026)`、`month(2026,11)`、`day(2026,11,18)`、`ago(3d)` 和 `last(3d)`。名称忽略大小写，无参表达式允许省略括号。相对单位为 `y/Y` 年、`M` 月、`d/D` 日、`h/H` 时、`m` 分、`s/S` 秒。`ago` 生成无下界区间，`last` 生成截止当前时刻的区间。数量为零时，`last` 从当前年、月、日、小时或分钟的起点开始，秒单位取当前时刻。

时间表达式和泛型日历工厂按进程所在机器的本地日历计算，`DateOnly` 取计算结果的日期部分，`DateTimeOffset` 使用各端点对应的本地偏移量。明确日期时间文本中的偏移量会保留。周从星期一开始，周区间上界为星期日 `23:59:59`。日、月、年区间上界为末日 `23:59:59.999`。文本转换和 `ToString()` 使用当前区域设置。

`TryParse` 对非法表达式、参数数量或单位错误、无效日期及数值越界返回 `false`，输出默认区间。泛型时间工厂使用其它值类型时抛出 `NotSupportedException`。

## 查询设置解析

`Range<T>`、`Mixture<T>`、`Paging` 和 `Sorting` 均实现 `ISpanParsable<TSelf>`（包含 `IParsable<TSelf>`），提供 string 与 `ReadOnlySpan<char>` 的公开 `Parse`、`TryParse` 重载。接口方法的 `IFormatProvider` 参数被忽略，值转换沿用当前区域设置。

`Range<T>` 和 `Mixture<T>` 的泛型约束为 `where T : struct`。范围顺序比较使用 `Comparer<T>.Default`，支持枚举、实现 `IComparable<T>` 或非泛型 `IComparable` 的值类型。缺少顺序比较能力时，涉及比较的范围操作会抛出 `ArgumentException`，范围 `TryParse` 返回 `false`。多值选择使用默认相等性比较，允许仅具有值相等性的结构。范围条件构建器和 Range/Mixture Web 绑定器遵循相同的类型要求。

`Mixture<T>` 支持数值、枚举、`DateTime`、`DateTimeOffset` 和 `DateOnly` 的单值、多值及范围。顶层逗号分隔多值，时间表达式括号内的逗号保留为参数分隔符。`A~C` 生成包含两端的枚举数值范围，`A,B,D,F` 生成多值选择。多值中的空项被跳过，任一非空项无效时整体解析失败。

```csharp
var dates = Zongsoft.Data.Mixture<DateOnly>.Parse("month(2026,11)".AsSpan());
var days = Zongsoft.Data.Mixture<DayOfWeek>.Parse("Monday,Wednesday,Friday");
var paging = Zongsoft.Data.Paging.Parse("2|50");
var sorting = Zongsoft.Data.Sorting.Parse("-CreatedTime".AsSpan());
```

框架 JSON 序列化器为 `Mixture<T>` 复用相同的字符串解析规则，并接受 JSON 数组表示多值选择。`CriteriaBase` 的 `Mixture<T>` 和可空 `Mixture<T>?` 属性自动按值生成等值、`IN`、`BETWEEN` 或单边范围条件。

`Paging` 接受页号、`页号|页大小`、`限制数@偏移量`、`页号/页数(总记录数)`，以及 `*`、`Disabled`。分页结果文本中的页数必须大于零，计算所得页大小须在 `int` 范围内。空引用或空文本表示 `Paging.Disabled`。`Sorting` 使用名称表示升序，支持 `+` 前缀，以及表示降序的 `-`、`~` 前缀。

`Range<T>` 和 `Sorting` 的 `Parse` 对空引用或空文本抛出 `ArgumentNullException`。`Mixture<T>.Parse` 对空引用抛出 `ArgumentNullException`，对空文本或非法文本抛出 `FormatException`。这些输入使相应 `TryParse` 返回 `false` 并输出默认值。

## 压缩与解压

`Zongsoft.IO.Compression.Compressor` 支持 Brotli（别名 `br`）、GZip、ZLib 和 Deflate。算法名称忽略大小写和首尾空白。数组操作和向流压缩时，省略算法或传入 `null`、空字符串会使用 Brotli。压缩级别默认为 `CompressionLevel.Optimal`。

`Compressor.Options` 使用 `算法名:起压字节数` 格式。默认值、空白文本和 `none` 禁用压缩。阈值为零时，任何非空输入都达到起压条件。解析只检查语法，用 `IsSupported(name)` 检查数组和流操作，用 `IsSupported(name, blocked: true)` 检查整块操作。发送消息时，`MessageEnqueueOptions.Compression` 使用相同文本格式的 `MessageCompression`。

```csharp
var options = Compressor.Options.Parse("br:4096");

if(options.CanCompress(data.Length) && Compressor.IsSupported(options.Name, blocked: true))
{
	var status = Compressor.Compress(options.Name, data, buffer, out int written);

	if(status == OperationStatus.Done)
		output.Write(buffer.AsSpan(0, written));
}
```

示例中的 `data` 和 `buffer` 是互不重叠的字节数组。带 `out written` 的整块重载仅支持 Brotli，压缩时不接受 `NoCompression`。解压只接受一个完整编码单元，拒绝尾随数据和拼接。仅在返回 `OperationStatus.Done` 时使用输出前缀，有预期原长时还需核对 `written`。其余状态下 `written` 为零。

写流方法返回本次写入的字节数，保持调用者的流打开。成功时可定位目标恢复到原位置，保留未覆盖的尾部，不可定位目标只向前写。`Decompress(name, source, destination, maximumLength)` 要求明确指定算法、不同的源流和目标流以及非负的输出上限。超限抛出 `InvalidDataException`，已写入的数据不会回滚。解码器可能预读，请预先限定源流范围。

## 密码哈希

[`Password`](src/Security/Password.cs) 使用 PBKDF2，默认哈希算法为 SHA256。`Factor` 的范围为 `0～255`，默认值为 `10`。因子为零时关闭额外迭代，仅执行一次 PBKDF2；正值对应 `Factor × 65,535` 次迭代。默认因子 `10` 对应 655,350 次，因子 `127` 对应 8,322,945 次。实际耗时取决于硬件、哈希算法和负载。

文本格式为 `algorithm#factor:nonce|value`，因子为零时可以省略 `#factor`。密码摘要必须采用上述迭代规则生成。

`Password` 实现 `ISpanParsable<Password>` 和 `IParsable<Password>`，提供字符串与字符跨度的公开 `Parse`、`TryParse` 重载。文本格式不受区域设置影响，接口的格式提供者参数被忽略。空引用或空输入表示空密码；无效文本使 `TryParse` 返回 `false` 并输出空密码，`Parse` 则抛出 `FormatException`。

用户密码服务通过 `Passworder.SetAsync` 设置或清除密码，通过 `VerifyAsync(identifier, password)` 校验指定用户的密码，通过 `AuthenticateAsync(namespace, identity, password)` 认证账号身份。账号认证成功返回真实用户标识；密码不匹配返回空标识；账号不存在或禁用抛出带相应原因码的 `AuthenticationException`。按用户标识验证时，用户不存在返回 `false`。

用户密码为 `null` 或空数据时，密码登录和旧密码校验仅接受 `null` 或空字符串，非空输入（包括纯空白字符串）验证失败。用户可以提交空旧密码设置新密码；账号不存在、已禁用或存储密码格式损坏时仍拒绝验证。随机明文口令使用 `Zongsoft.Common.Randomizer.GenerateSecret`。

## 任务调度

插件在工作台的 `/Workbench/Scheduler/Schedulables` 扩展点挂入 `ISchedulable` 实例。`Scheduler` 持有这个集合，集合类型为 `Scheduler.SchedulableCollection`。工作台装配完成后，可通过 `Scheduler.Schedulables` 枚举任务，或按稳定名称忽略大小写查找。调度设置由 `ISchedulable.Settings` 提供。

`Scheduler.GetScheduler(options)` 从宿主注册的 `IScheduler<TOptions>` 契约选择可以接受该选项的唯一实例，支持选项基类与接口。无匹配或多个不同实例匹配时抛出 `InvalidOperationException`。调用方使用返回的调度器提交作业。

`ScheduleAsync` 受理作业后返回 `IJobTicket`。`ticket.Identifier` 是作业在原调度器内的编号。`ticket.GetJobAsync()` 读取当前快照，作业已清理时返回空。周期票据在多轮执行期间始终指向同一个周期注册。按编号查询使用 `scheduler.Jobs.GetAsync(identifier)`，按状态筛选、分页列举使用 `scheduler.Jobs.GetAsync(status, page)`。无需筛选状态时，可用具名参数 `page` 直接指定分页。一次性作业的 `GetNextOccurrence()` 返回空。`JobResult.Failure` 使用 `Zongsoft.Diagnostics.Failure` 表示失败详情。结果或统计指标为空表示提供方没有可报告的值。

`JobStatus` 包含 `Unknown`、`Pending`、`Running`、`Succeed`、`Failed` 和 `Deleted`。`Pending` 涵盖等待触发、排队和等待重试。提供方仍保留已删除的作业记录时，可查询到 `Deleted`。

## 服务注册

使用 `ServiceCollectionExtension.Register` 注册程序集中的服务。标注 `[Service]` 的公开类型参与自动注册；需要自定义注册时实现 `IServiceRegistration`。注册失败会向调用方传播。

## 事件调度

每个事件声明一个描述器：单一参数契约可用 `EventDescriptor<TArgument>`，多种参数契约使用非泛型 `EventDescriptor`；单条与集合处理器可以挂载到同一插件路径，本地与远程投递均保留声明类型。通过 `RaiseAsync` 触发事件并等待处理器完成，绑定的事件处理器必须返回可等待结果。`EventExchanger` 支持按事务状态控制事件投递，应用可通过 `IFeatureProvider` 增加条件，或通过 `EventDispatcher.Pipeline` 配置策略。详见[事件调度与环境特性](docs/event-dispatching.zh-Hans.md)。

## 数据服务写入事件

通过显式挂载 `DataServiceBase<TModel>.EventFilterBase`，可以复用新增、更新、删除、增改和导入的事件数据准备与单条/集合回调。业务模块保留事件声明及发布入口；读取操作不参与。用法、Returning 要求和输入生命周期见[数据服务写入事件](docs/data-service-events.zh-Hans.md)。

## 条件表达式

Core 9.0.0（开发版）可用 `Zongsoft.Data.Condition.Expression` 解析一次筛选条件，再为每次查询绑定独立参数。

```csharp
var expression = Condition.Expression.Parse(
	"StoreId IN @Stores AND Amount BETWEEN (@Min~@Max)",
	ConditionBehaviors.IgnoreNullOrEmpty);

var criteria = expression.Bind(new Zongsoft.Collections.Parameters
{
	["Stores"] = new[] { 1, 3 },
	["Min"] = 100M,
	["Max"] = null,
});

var text = criteria.ToString("X");
var restored = Condition.Expression.Parse(text).Bind();
```

示例得到 `StoreId IN [1, 3] AND Amount >= 100M`。参数名忽略大小写。即使允许忽略空值，调用方也须提供所有参数。缺失参数或值的形态不符会引发 `DataArgumentException`。所有条件均被忽略时，`Bind()` 返回 `null`。应用须单独保留必要的访问限制。

- `Parse` 默认使用 `ConditionBehaviors.None`。可传入统一行为或按 `Term` 选择行为的委托。解析成功后可从 `Terms` 读取每项的字段、参数和原文位置。调试时可调用 `Term`、`Field`、`Parameter` 的 `ToString()` 查看条件项摘要、字段全名和参数引用。语法错误可由 `TryParse` 返回的 `Error.Offset`、`Length` 和 `Code` 定位。
- `IgnoreNull` 忽略空引用和 `DBNull`，`IgnoreEmpty` 忽略空白字符串和空集合。`IN` 可绑定集合或逐项绑定 `[@A, @B]`，过滤后没有元素的条件会被忽略。直接书写的常量及运算和函数内部的参数保留原值。
- 未启用 `IgnoreNull` 时，若 `@Value` 为空，`@Value = Approved` 与 `Approved = @Value` 均绑定为 `Approved = null`，`!=` 同理。`<`、`<=`、`>`、`>=` 两侧的直接参数都不能绑定空值。
- `!Enabled` 表示逻辑非，`~Flags` 表示按位取反。升级到 Core 9.0.0 时，若原有 C# 代码用 `~Operand` 表示逻辑非，请改用 `!Operand`。`BETWEEN (100~500)` 中的 `~` 分隔范围边界。`==` 和 `*=` 在 X 格式中分别写为 `=` 和 `LIKE`。
- `Operand.Count()` 和 `Operand.Count("*")` 均按行计数，写为 `#COUNT(*)`。`Operand.Count("Details.*")` 写为 `#COUNT(Details.*)`，可用 `#COUNT(Details.* WHERE Canceled = false)` 筛选关联行。以上行计数的 `HasWildcard` 均为 `true`，按字段聚合时为 `false`。聚合中的 `*` 只用于行计数，不能用反引号将其作为字段名。行计数忽略 `DISTINCT`，例如 `#COUNT(DISTINCT Details.*)` 绑定后写为 `#COUNT(Details.*)`。去重计数须指定字段，如 `#COUNT(DISTINCT Id)`。
- 独立聚合和分组投影使用 `DataAggregate`。`null`、空名称和 `*` 统计主记录，`Details.*` 统计直接关联的明细行。以上写法的 `HasWildcard` 均为 `true`，只允许 `Count`，并忽略 `distinct`。按字段去重时请指定具体字段，例如 `DataAggregate.Count("Details.ProductId", true)`。
- `AND` 优先于 `OR`。单项条件集合用 `AND(Id = 17)` 或 `OR(Id = 17)` 保留组合方式。`LIKE` 使用传入的匹配模式。特殊字段名使用反引号。数值后缀如 `U`、`UL`、`L`、`F`、`D`、`M` 和类型别名如 `Date'2026-06-30'` 指明常量类型。
- 框架 JSON 序列化器将 `ICondition`、`Condition` 和 `ConditionCollection` 写为已绑定的 X 格式字符串，根空集合写为 JSON `null`。读取时拒绝未绑定的参数、对象及数组。保存可重复绑定的模板时请保留原文。

## 条件查找

`Criteria.Transform` 按条件模型的属性名或别名逐级解析字段路径。同一嵌套模型的多个条件会合并。非严格模式忽略未定义的路径并保留其余条件。严格模式遇到未定义的路径会抛出 `DataArgumentException`，其 `Name` 保留请求中的字段路径。Zongsoft.Web 将此异常映射为 HTTP 400。

查询条件属性可使用 `Mixture<T>?` 接收单值、多值数组或范围。`T` 支持数值、日期及枚举等可比较的值类型。价格、数量和金额的范围筛选可使用 `Range<T>?`，仅设置一个边界可表示单边范围。枚举名称列表如 `Pending,Failed` 转为 `IN` 条件，单个枚举值转为等值条件。

`Match` 和 `Find` 按忽略大小写的字段名查找首个条件，遵循集合顺序进行深度优先遍历；`Matches` 和 `FindAll` 包含嵌套集合中的全部匹配条件。这些方法负责查找条件树，不求解条件逻辑，也不推断字段的单个值。匹配 `IN` 条件时保留其操作符及集合值，`OR` 分支同样可以被查找。

`ConditionExtension` 重载支持 `maxDepth`：深度从零开始，只有进入组合方式不同的 `AND`/`OR` 子集合时才递增，同种组合的嵌套不增加深度。正数限制排除该深度及更深层，因此 `FindAll("Id", 1)` 仅查找根组合方式内的条件；零或负数表示不限深度。`Matches` 的 `maxCount` 对整棵树限制匹配数量，零或负数表示不限数量。

需要确定的等值常量时，使用 `criteria.TryGetValue("Id", out object value)` 或 `criteria.TryGetValue<int>("Id", out var id)`。只从独立条件和 AND 链取值，不从 OR 分支、IN 集合、区间或表达式推断值；常量操作数会被解包。重复等值常量必须满足 `Object.Equals`，存在冲突时返回 false，不推断数据库的类型转换和排序规则。字符串、字节数组作为单个值保留。泛型重载先确定常量再转换类型；空值对引用类型和可空值类型返回成功，对非可空值类型返回失败。这些方法不查询数据库，也不修改条件树。

```csharp
var criteria = Condition.Equal("TenantId", 17U) & Condition.In("BuildingId", new uint[] { 101, 102 });
criteria.TryGetValue<uint>("TenantId", out var tenantId); // true：17
criteria.TryGetValue<uint>("BuildingId", out var buildingId); // false：多个值
```

## 异步数据操作

在 Core 9.0.0（开发版）中，`IDataAccessor.Mapping` 是访问器使用的映射。直接构造 `new Mapping("Orders")` 可手工登记实体与命令。已登记实体的属性不能跨映射复用。在 `Zongsoft.Data.Metadata` 命名空间中，可用 `property.GetTarget()` 获取导航属性的最终目标实体。使用 `Mapping.Default` 获取当前环境的无名映射，`Mapping.Get("Orders")` 在名称不存在时返回 `null`。选择映射和连接组的规则见 [Data 映射文件](../Zongsoft.Data/README.zh-Hans.md#mapping)。

`IDataAccessorProvider.GetAccessor(name)` 返回共享的 `IDataAccessor`。数据服务和操作上下文通过 `Accessor` 属性提供对应的访问器。

IDataAccessor 和 IDataService 使用异步数据库方法。标量和写入操作返回 ValueTask，查询返回 IAsyncEnumerable<T>；取消令牌位于参数末尾。查询用 await foreach 消费，提前结束也会释放读取资源。自建数据访问器使用 await using，共享访问器由其所有者释放。

执行命名命令时，传入 `new DataExecuteOptions { Strict = true }` 可按声明的参数名称、方向和类型绑定。`IDataExecuteOptions.Strict` 默认为 `false`，与 `Parameters` 中的自定义参数相互独立。

`InsertManyAsync`、`UpsertManyAsync`、子服务的 `UpdateManyAsync(key, items, ...)` 和访问层的 `ImportAsync` 支持内存集合与 `IAsyncEnumerable<T>`。事件处理器接受取消令牌并返回 ValueTask；需要数据库或网络访问的处理器应等待操作完成。

使用 `UpdateAsync` 按条件更新数据。子服务的 `UpdateManyAsync` 根据父键补全每项数据，在同一事务内逐项调用 `UpdateAsync`，并在提交前释放输入枚举器。读取或更新失败且释放也失败时，`AggregateException` 按顺序保留原始异常和释放异常。回滚再次失败时，可从外层聚合异常中取得这组异常和回滚故障。

UpdateAsync 使用 TryGetValue 向模型回填确定的主键等值常量。IN、区间、不等条件、表达式、冲突的等值条件及 OR 分支不提供单个主键值。公开入口和受保护的更新入口遵循相同规则。DeleteAsync 将验证后的完整条件传入数据访问器，不提取单个主键。

单条查询的 Getted 事件提供已经取得的 Result 快照；读取该属性不会再次查询。IPageable.Paginated 在首条结果输出前完成，适合设置分页响应信息。数据服务的模板导出通过 GetModelAsync 等待模型提供程序取数。

状态机使用 `await using`，通过 `await machine.RunAsync(state, description, cancellation)` 发起流转。每次运行完成后再开始下一次或释放状态机；释放会等待状态持久化与事务终结。

`DataDictionary.GetDictionariesAsync<T>(items, cancellation)` 将内存集合转换为数据字典异步序列；异步输入使用 `GetDictionariesAsync<T, TSource>(items, cancellation)`。需要逐条准备数据时，在令牌前传入 `Func<IDataDictionary<T>, CancellationToken, ValueTask>` 回调。枚举时按输入顺序等待回调，跳过空元素，不预先读取整个集合。

### 命令拦截器

通过 `accessor.Interceptors.Add(interceptor)` 为一个访问器登记 [`IDataInterceptor`](src/Data/IDataInterceptor.cs)。只实现关心的回调即可。同一集合重复登记同一个实例时，`Add` 返回 `false`。调用 `Remove(interceptor)` 取消登记，集合不会释放该实例。

多个请求可以共享一个访问器，拦截器可能被并发调用。用 `DataInterceptionContext.Context` 关联同一次操作的多条命令，用 `Parameters` 在单条命令的回调间传递状态。参见[登记与执行顺序](../Zongsoft.Data/README.zh-Hans.md#命令拦截器)。

## 数据验证与结果处理

`ModelValidator` 实现 `IModelValidator`，通过 `ModelValidator.Default` 提供独立的同步和异步模型验证，不需要继承服务验证器基类或引入额外的验证库。模型可以声明 `System.ComponentModel.DataAnnotations` 中的 `Required`、`Range` 等特性，或实现 `IValidatableObject`。

`ModelValidatorContext` 保存模型的声明类型、原始数据、需要验证的 `Members` 和可选的 `DataService`。`Members` 是忽略大小写的成员名称集合，默认空集表示不执行成员规则；类型特性和模型验证接口仍按阶段执行。

```csharp
public class Product
{
	[System.ComponentModel.DataAnnotations.Required]
	public string Name { get; set; }

	[System.ComponentModel.DataAnnotations.Range(1, 1000)]
	public int Quantity { get; set; }
}
```

```csharp
// 只验证 Quantity 的成员规则，Name 不参与成员验证。
var context = new ModelValidatorContext(typeof(Product), new { Quantity = 3 })
{
	Members = { nameof(Product.Quantity) },
};
await ModelValidator.Default.ValidateAsync(context);

// 完整成员验证需要显式加入描述器中的成员。
context.Members.UnionWith(Model.GetDescriptor<Product>().Properties.Select(property => property.Name));
```

`TryValidate(context, results)` 和 `TryValidateAsync(context, results, cancellation)` 返回是否有效，并向可选的集合追加标准 `ValidationResult`；不指定集合时只返回是否有效。`Validate` 和 `ValidateAsync` 在失败时抛出标准 `ValidationException`，保留验证结果与相关原始值。业务异常和取消直接传播。

独立验证使用 `new ModelValidatorContext(modelType, data)`；需要服务解析时，使用 `new ModelValidatorContext(modelType, data, serviceProvider)`；关联数据服务时，使用 `new ModelValidatorContext(modelType, data, dataService)`。第三参数需要显式传空值时，使用 `serviceProvider: null` 或 `dataService: null` 指定重载。

- 验证依次执行成员特性、类型特性和模型验证接口；前一阶段失败时停止后续阶段，成员阶段可报告多个成员的错误。
- 成员遵循 `ModelDescriptor`：包含公共可写字段和可读写属性，排除只读成员和 `ModelProperty(Ignored = true)` 成员。`JsonIgnore`、`SerializationMember(Ignored = true)` 不影响数据验证。
- `Members` 只对描述器支持的成员生效，未知或被忽略的名称不会启用额外规则。被选中但未提供的成员仍检查注解，使用模型当前值或构造默认值；明确提供的 `null` 与未提供值保持区别。`Data.Contains(name)` 判断当前数据是否包含成员：`IModel` 使用变更标记，字典使用键是否存在，普通对象的公开成员均视为存在。
- `ModelValidatorContext.GetContext(validationContext)` 返回本次上下文。`Members.Contains(name)` 判断是否选择验证该成员，`Data.Contains(name)` 判断数据是否包含该成员，`States` 传递附加信息。`DataService` 提供当前数据服务及其 `Accessor`、`Principal` 和 `ServiceProvider`，独立验证时可以为空。标准 `ValidationContext.GetService()` 优先使用 `DataService.ServiceProvider`，没有该提供程序时使用显式传入的 `IServiceProvider`。模型接口执行一次，自行返回的错误不会按成员名单过滤。
- 字典和匿名对象按指定声明类型物化，只填入 `Members` 指定且描述器支持的成员；其他属性保持构造默认值，空名单不填入任何成员。原始字典保持不变；已经是目标类型的模型实例直接用于验证。抽象类和接口使用动态模型，普通模型需要无参构造函数，支持闭合泛型模型。默认验证器不读取数据库，也不递归遍历嵌套对象。
- 同步入口调用标准同步规则。异步入口在 .NET 11 支持 `AsyncValidationAttribute` 和 `IAsyncValidatableObject`，优先等待异步模型接口，不重复调用其同步接口；.NET 10 执行同步规则。同步入口不阻塞等待异步规则。
- 数据服务验证器可继承 `DataServiceValidatorBase`，通过受保护的 `OnValidateAsync` 重载修整条件或准备归属、租户和审计字段。公开 `ValidateAsync` 入口不可重写，写入钩子完成后自动执行新增、更新和增改的模型验证；派生类不需要调用基类钩子来启动模型验证。基类设置当前 `DataService` 并按准备后的 Schema 填充 `Members`：新增和增改包含范围内所有描述器成员，更新只包含当前数据中存在的成员，并将模型错误转换为 `DataArgumentException`。泛型验证器可保留接口转发方法。
- `IModelValidator`、`ModelValidator` 和 `DataServiceValidatorBase` 均支持不收集结果的 `TryValidateAsync(context, cancellation)`，取消标记可以省略；需要收集错误时使用 `TryValidateAsync(context, results, cancellation)`。返回假时，非空结果集合必须收到至少一项错误。`DataServiceValidatorBase` 默认组合 `ModelValidator.Default`，也可通过构造函数指定其他实现；其独立模型验证方法不执行业务准备钩子。
- 同时实现 `IDataServiceValidator` 和 `IModelValidator` 的对象，必须在新增、更新和增改的服务验证入口中，在业务准备完成后执行写入范围内的模型验证。Web 可据此将标准写入口的模型验证交给服务；单独实现 `IDataServiceValidator` 不表示承担模型验证。
- 服务写入验证只处理当前模型数据，不解释数据库表达式、预测访问层生成值或从映射约束合成注解。需要旧值或关联记录的规则由业务代码显式处理；异步查询使用异步验证入口或服务钩子，不在同步模型验证中阻塞等待。单条和批量写入经过服务验证入口；直接 `IDataAccessor` 和 `ImportAsync` 不经过该入口，访问层 `ValidatorSuppressed` 不控制服务验证。

实现 `IDataValidator.ValidateAsync` 验证查询条件，通过 `OnImportAsync`、`OnInsertAsync`、`OnUpdateAsync` 提供字段值。字段验证返回 `DataValidatorResult`：`default` 表示不替换原值；`HasValue = true` 表示使用 `Value` 替换，允许明确写入 `null`。替代值依赖当前记录时，可通过 `IDataValueBinder.BindAsync` 在绑定时计算。

`Pageable.FilterAsync` 和 `MapAsync` 为 `IAsyncEnumerable<T>` 提供可等待的筛选和映射回调。枚举时逐条处理，保留分页信息，并将枚举取消令牌传给回调。筛选返回 `Pageable.FilterResult<T>`：`Accepted = true` 表示输出 `Data`，允许替换记录或输出 `null`；`default` 表示丢弃当前记录。

`IDataMutateContextBase.Returning` 属于一次删除、新增、更新或增改操作。过滤器在执行前追加必需列，在操作成功后读取本次返回行。它独立于 `Options.Returning`，不替换调用方对象、不扩充其列定义，也不通过其返回行暴露额外字段。引擎合并 SQL 投影后分别交付两份结果；必需种类不受支持时拒绝执行，驱动限制仍然适用。执行期间保持两份请求不变。导入不支持 Returning；服务导入通过数据访问上下文参与现有服务过滤器管线。

`Returning.Columns.TryGetValue(name, kind, out column)` 通过不区分大小写的名称及 `ReturningKind` 查找列。省略 `kind` 的重载或传入空值时，使用集合的固定种类；没有固定种类则使用 `Older`。名称为空、种类与集合不符或列不存在时，返回 `false`，`column` 为默认值。

`Returning.Rows.Populate(record)` 读取当前 `IDataRecord` 并追加一行；它不推进或释放读取器。`Rows.AddRange(rows)` 将另一个行集合的内容追加到当前集合。

返回行通过不区分大小写的名称及 `ReturningKind` 取值，后续修改 `Columns` 不改变已有行的名称映射。`Row[int]` 和 `Values` 保留该行的值位置。缺失列的 `TryGetValue` 返回 `false`，数据库空值返回 `true` 且值为 `null`。集合不支持并发修改。

`row.ToDictionary(kind)` 和 `row.ToDictionary<T>(kind)` 将一行指定种类的值转换为 `IDataDictionary` 或 `IDataDictionary<T>`；必须显式选择 `ReturningKind.Older` 或 `ReturningKind.Newer`。字段名不区分大小写，不带 `@Older` / `@Newer` 后缀。仅包含实际返回的字段，保留 null，不用模型默认值补齐缺失字段。转换产生独立的字典容器，字段值不进行深复制；需要模型时可调用 `AsModel()`。字典的 `HasChanges` 表示字段存在，不表示比较过新旧值。

`returning.Rows.ToDictionaries<T>(kind)` 按行惰性转换，非泛型重载返回非泛型字典；不访问数据库、不修改或清空返回行。没有所选种类数据的行仍转换为空字典，空行集合产生空序列。每次枚举创建新的字典，需要稳定的批量事件实参时调用 `ToArray()` 一次物化。非法种类或与行的固定种类冲突时抛出 `ArgumentOutOfRangeException`；集合转换的异常在枚举时产生。

```csharp
var deleted = options.Returning.Rows
	.ToDictionaries<Building>(ReturningKind.Older)
	.ToArray();
```

其中 `options` 是已执行删除操作的选项，`Building` 是调用方模型。返回行按操作追加；复用选项时，调用方应按操作开始前的行数截取本次新增行。

## 事务

使用 `await using` 创建 `Zongsoft.Data.Transaction`。同一异步调用链中的子范围共享根事务的隔离级别和数据库会话。一个根事务最多登记一个会话，不能跨数据源。

```csharp
await using var transaction = new Transaction();
transaction.OnRollbacked(() => DeleteFileAsync(path, CancellationToken.None));
await SavePostAsync(path, cancellation);
await transaction.CommitAsync(cancellation);
```

示例中的文件已写入并关闭，`DeleteFileAsync` 返回 `ValueTask`。只在确认回滚时清理新文件。提交结果未知时，请先通过独立会话核对数据库记录。

- 显式等待返回 `Task` 的 `CommitAsync` 或 `RollbackAsync`。先结束子范围、释放查询枚举器并归还共享租约。存在未结束的子范围或根会话仍在使用时，显式终结抛出 `InvalidOperationException`，可以释放资源后重试。
- 提交只在接受决议前检查取消。接受后立即恢复调用方的父事务环境，拒绝时保留当前范围。重复相同决议不会再次操作数据库。不要并发终结同一范围。
- 子范围提交只结束本范围。子范围回滚或未提交即处置会将根事务标记为 `IsRollbackOnly`。此时请求根提交会执行回滚并报告失败。已捕获的业务异常本身不会改变事务状态。
- 未显式终结的范围在处置时使后代失效并回滚。需要确认回滚结果时请显式等待 `RollbackAsync`。传入原始异常时，回滚失败会同时保留两项故障。

通过根事务的 `Context.Status` 区分 `Active`、`Committed`、`Aborted` 和 `Undetermined`。`IsCompletionRequested` 表示已接受决议，`IsCompleted` 表示终结及通知已完成，`IsEnlisted` 表示曾登记数据库会话。

任一活动范围都可登记根事务通知。确认提交时按登记顺序等待 `OnCommitted`，确认回滚时按相反顺序等待 `OnRollbacked`，随后按登记顺序等待 `OnCompleted(status => ...)`。结果未知时只执行最后一类。通知使用返回 `ValueTask` 的委托，在原事务之外运行，可访问数据库、开启新事务和派发事件。通知或清理失败单独记录，不改变已确认的结果。

## 应用生命周期

`ApplicationContext` 接入宿主可等待的启动与停止阶段。`Exit()` 和 `Exit(exitCode)` 只请求宿主停止，不强制结束进程；`DisposeAsync()` 等待工作器实际收尾后释放上下文资源。应用构建器使用 `BuildAsync()`，以便初始化失败时等待异步释放。容器解析的初始化器和借用的服务容器视图保留其原有所有者。

## 终端输入

`ITerminal.Input` 使用 `TextReader`，普通流和内存文本可直接使用 `StreamReader`、`StringReader`。`Terminal.Console.Input` 提供与进程同寿命的共享行读取器：同时只允许一个等待者，取消仅结束等待，读取及结果保留给后续调用。执行器停止不释放输入；注入读取器遵循其自身的取消及资源契约。详见[终端输入](docs/terminal-input.zh-Hans.md)。

`ITerminalExecutor` 通过三个 `RunAsync` 重载运行命令循环，返回结束后的退出码；调用方必须等待该任务。

`ITerminal.Abort()` 同步发送中断通知并返回是否已处理，不停止执行器或进程。进程信号策略由宿主负责，Core 不注册全局控制台信号。

## 日志

同步 `Error(...)`、`Log(...)`、`Flush()` 立即调用日志器，不等待异步操作完成。`Logging` 不缓存日志，也不跟踪在途任务。日志器失败会被观察，但不向同步调用方传播；缓存、完成保证与失败报告由具体日志器负责。

需要等待完成或接收异常时，使用并等待异步入口。`FlushAsync()` 只转发日志器刷新，不等待此前尚未等待的日志调用。释放日志器前应停止日志生产，等待自有异步日志操作，再等待 `FlushAsync()`。日志器处理完成不等同于已持久化。

## 周期任务

`Common.Timer` 通过构造回调串行执行周期任务，支持注入 `TimeProvider`。`Start()` 建立周期调度；启动、停止和释放方法均不接受取消令牌。`Stop()` 请求内部取消，不等待回调和清理结束，`StopAsync()` 等待停止；`Dispose()` 永久关闭但不等待清理，`DisposeAsync()` 永久关闭并等待清理，先同步释放后仍可异步等待。调用方负责避免释放后使用业务功能及回调等待自身。`Failed` 通知运行故障，`Stopped` 通知本次回调及资源清理已结束；异步停止和异步释放等待通知返回并传播运行及通知异常。详见[异步周期计时器](docs/timers.zh-Hans.md)。

[`Spooler<T>`](docs/spoolers.zh-Hans.md) 按周期、满载写入或显式请求串行处理缓冲数据，支持消费性枚举与继承扩展。`PutAsync` 表示接收，`FlushAsync` 等待在途刷新并处理一轮剩余数据；仅支持异步释放，`DisposeAsync` 停止接收并等待在途刷新及清理结束，不排空缓冲区。周期故障通过 `Failed` 通知，并由异步释放传播，缓冲器不写日志。

两个构造函数均支持可选的 `TimeProvider`。`Zongsoft.Caching.Spooler` 指标源提供接收数、队列数量、刷新耗时、满载等待和故障指标，由应用选择导出；`FileLogger` 仅支持异步释放，等待文件写入结束后清理资源。

## 通信生命周期

调用工作器时等待 `StartAsync`、`StopAsync`、`PauseAsync` 和 `ResumeAsync`。`Enabled` 控制是否允许启动，修改它不会停止正在运行的工作器；暂停或恢复前检查 `CanPauseAndContinue`。成功停止的工作器可以重新启动，已释放的工作器不可复用。

自有工作器、监听器、消息队列、轮询器和分布式锁使用 `await using` 或等待 `DisposeAsync`；容器管理的服务由容器释放。通过 `CloseAsync` 等待通道关闭，关闭后的通道不能重新打开。生命周期回调不得等待自身的停止或释放。

通过 `await foreach` 枚举 `IRequestToken.GetResponsesAsync` 的响应，通过 `Message.AcknowledgeAsync` 等待消息确认；处理器完成不自动表示消息已确认。

工作器命令使用 `--timeout` 限制等待时间，默认五秒，非正数使用五秒，上限三十秒。超时抛出 `TimeoutException`，工作器操作继续执行。

Windows 的 `shell` 命令等待进程退出及输出读取完成。超时默认为一秒，非正数使用三十秒；超时返回 `-1`，调用方取消则传播取消，两者都不终止已启动的进程。

## 仓库结构

```text
Zongsoft.Core/
  src/               主类库源码。
  test/unit/         xUnit 单元测试。
  test/integration/  独立的终端输入与进程集成测试。
  samples/           MemoryCache、Spooler、Superviser 和 EventExchanger 控制台示例。
  benchmark/         针对反射、数据模型辅助类型和 Spooler 批处理的 BenchmarkDotNet 基准测试。
```

## 构建与测试

```powershell
dotnet restore Zongsoft.Core.slnx
dotnet build Zongsoft.Core.slnx -c Release
dotnet test test/unit/Zongsoft.Core.Tests.csproj -c Release
```

仓库也提供了 Cake 脚本：

```powershell
dotnet cake build.cake --target=test --compilation=Release
```

主解决方案与 Cake 默认目标仅运行 `test/unit`。[集成测试](test/integration/README.zh-Hans.md)需要显式执行：

```powershell
dotnet test test/integration/Zongsoft.Core.Tests.slnx -c Release -p:GeneratePackageOnBuild=false
# 或：dotnet cake build.cake --target=integration-test --compilation=Release
```

## 示例

`samples` 目录包含几个使用本包真实 API 的小型控制台程序：

- `memorycache`
  > `MemoryCache`、过期扫描、容量限制和终端输出。
- `spooler`
  > 高写入量场景下的 `Spooler<T>` 批量聚合。
- [采集器监测](samples/superviser/README.zh-Hans.md)
  > 使用 `Superviser<T>` 和 `Supervisable<T>` 监测进程内的采集器，演示独立心跳、失活检测、连续错误限制和按键取消监测。范例程序还可以在故障或失活后自动重连并重新注册采集器。
- `eventexchanger`
  > `EventExchanger` 通道和应用上下文集成。

## 许可

Zongsoft.Core 基于 [MIT](https://github.com/Zongsoft/framework/blob/main/LICENSE) 许可证发布。

## 标识

类型化标识支持逻辑名称、CLR 类型、复合键、业务编号、展示元数据及已登记简写，string/span 解析、JSON 与 TypeConverter 共用文本协议。详见[标识](docs/identifiers.zh-Hans.md)。
