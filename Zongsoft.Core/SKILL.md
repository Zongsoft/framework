---
name: zongsoft-core
description: 设计、修改、审查或测试 Zongsoft.Core 的公共契约与基础实现。适用于 Data、Messaging、Communication、Services、Configuration、IO、Security、Serialization 等跨项目 API，以及评估公共变更的兼容性和下游影响；不用于只属于某个驱动或第三方适配器的行为。
---

# Zongsoft.Core 公共契约

## 先确定契约所有者

1. 阅读 [AGENTS.md](AGENTS.md) 和目标领域现有接口、基类、扩展方法与测试。
2. 搜索 Data、Plugins、Web、messaging、externals 中的所有实现和消费者。
3. 只有多个生产实现具有相同语义时才修改 Core；单一实现需求留在下游。

## 兼容性检查

- 公共类型、成员、默认值、异常类型、取消和释放语义都属于兼容契约。
- 序列化、文本解析、配置键、URL/Topic、时间和数值格式变化需要兼容旧输入或明确迁移策略。
- 异步 API 不同步阻塞，不吞掉取消或后台异常；集合和注册表明确线程安全与快照语义。
- 数据异步重载将 CancellationToken 放在末尾，并为常见参数前缀提供直接传令牌的短重载；调用方使用位置令牌检验便利性，不以命名 cancellation 绕过缺失入口。默认值只放在能明确承接省略调用的入口：短入口的令牌可选时，长入口对应的业务参数必填；不能同时匹配同一正常省略调用。调用方以具体类型的常量、实例或默认值区分 null/default 的业务含义，不为未定型表达式排列组合增加重载。保留 params 与位置令牌所需入口，核对类型明确的参数、条件、泛型键和排序的绑定及转发。
- 可选能力通过 Feature、Provider、Factory 或现有扩展点表达，不用宽泛接口成员迫使所有实现伪支持。
- 热路径优化先确认分配、锁竞争和复杂度，再用聚焦测试或基准证明。

## 类型别名

在 `src/Common/TypeAlias.cs` 中按声明类型的形参数量切分封闭泛型实参。嵌套层之间用 `+` 连接。省略 `System.` 前缀时检查已登记的短名冲突，包括完整的嵌套短名。发生冲突时保留 `System.` 前缀，例如 `System.Range` 与已登记的 `Range<Int32>`。程序集名独立判断，保留 `Uri@System.Private.Uri` 等类型解析所需的后缀。数组按 C# 从外到内的顺序标记各层维数，构造时逆序应用。生成一维数组后缀时以 `IsSZArray` 区分向量 `[]` 和非向量 `[*]`，不记录实例的下界。

`src/Common/TypeAlias.Parser.cs` 由 `ParseCore` 逐字符驱动，按状态分派到 `Do…(ref context)`。位置、当前类型、数组维数和父类型栈由 `AliasContext` 维护。`DoArrayable` 内部用 0 表示 `[]`，用 1 表示 `[*]`，首个逗号将维数设为 2，后续逗号逐个增加维数。星号只能单独出现一次。构造向量用 `MakeArrayType()`，其余用 `MakeArrayType(rank)`。泛型内逗号分隔实参，最外层逗号可指定程序集。每个实参独立保留可空、数组和程序集后缀。检查终止状态，拒绝缺少实参、括号不完整及超过 32 维的数组。

优先匹配已登记的完整别名。逐层查找嵌套类型定义，先精确匹配，再按选项忽略大小写。歧义时 `TryParse` 返回失败，解析委托自身的异常继续传播。按从外到内的顺序一次传入所有泛型实参。用 `TypeAliasTest` 核对程序集、别名、大小写、委托与混合维度，用 `ModelDescriptorTest` 核对模型及属性的 JSON 类型往返。

## 异步调用与资源契约

- `Message.AcknowledgeAsync`、发送器扩展和 `IRequestToken.GetResponsesAsync` 的消费必须可等待；响应通过 `await foreach` 枚举，保留取消、超时和提前结束的清理语义。临时数据流由创建者在发送完成后释放。
- `IMessageQueue`、`IMessagePoller` 与 `IDistributedLock` 使用异步释放。队列和轮询器停止接收操作后等待在途工作及自有资源清理；重复释放共享完成结果。借用容器服务不由调用者释放。
- 事件注册器通过 `RaiseAsync` 等待处理器；`EventBinder` 只绑定可等待的委托事件。认证事件使用 `Func<object, TArgs, CancellationToken, ValueTask>`，等待所有处理器；认证失败通知使用不可取消标记，通知故障保留原认证异常。
- 命令完成协议为 `ICommandCompletion.OnCompletedAsync`。执行器按逆序等待全部清理，单项失败不能跳过其余资源。Windows Shell 等待进程退出并排空 stdout/stderr；超时返回 -1，取消保留调用方令牌，两者都不终止已启动进程。
- 日志异步入口由调用方等待并观察失败。`Logging` 立即调用日志器，将每个 `ValueTask` 恰好一次转换为 `Task`，返回的异步结果涵盖全部已发起操作；单个日志器同步抛错不跳过其余日志器，取消标记原样传递。同步 `Log` 与 `Flush` 通过 `Common.Asynchronous.FireAndForget` 观察返回任务，不阻塞等待，不向调用方传播日志器失败。`Logging` 不缓存日志、不维护在途任务集合、批次或错误状态；缓存、完成保证和故障报告由具体日志器负责。`FlushAsync` 只转发刷新，不作为此前同步调用或未等待异步调用的完成屏障。上下文在自有模块和初始化器清理后刷新日志，宿主容器随后释放共享日志器；有完成要求的清理日志必须使用并等待异步入口。
- `HardwareProfile.LoadAsync/GetCurrentAsync` 与 `IHardwareCollector.CollectAsync` 构成硬件采集入口；外部进程输出应异步读取并等待退出。
- `IFile` 和 `ISequence` 同时提供同步与异步契约；是否支持同步远程调用由适配器明确声明。Core 不为异步适配器提供阻塞包装。
- `IDataAccessor`、`IDataService` 的数据库操作与结果枚举由数据引擎负责。事务终结只使用可等待入口，调用方必须保持完成顺序，不能以弃置任务隐藏同步边界，也不能将边界扩散到通用事件、文件或消息接口。

## 数据访问与服务

[Mapping](src/Data/Mapping.cs) 的加载器集合固定来源并按引用去重。首次查找共用一次完整装配，全部映射校验成功后才能读取。实体和命令在所属集合成功登记时绑定，撤销登记不解除归属。属性登记允许合并未绑定定义，禁止跨映射转移。`Mapping.Validate` 和 `DataAssociationLink.GetAnchors` 共用 [`DataEntityPropertyUtility.GetTarget`](src/Data/Metadata/DataEntityPropertyUtility.cs) 检查跳跃关联及循环引用。关联约束按 `Actor` 在主实体或直接外部实体上校验单值属性。访问器只在构造前按显式实例、逻辑同名、所属集合默认映射的顺序选择。按名查找本身不回退。缓存键包含逻辑名称和映射引用，连接设置、模块服务与过滤器单独核对。类型描述按类型缓存，服务描述和默认排序随服务名与访问器失效。

IDataAccessor、IDataService 的数据库操作使用异步入口；查询返回 IAsyncEnumerable<T>，通过 await foreach 或可等待的集合扩展读取。CT 位于最后，纯内存条件、模式和键转换保持同步。IDataAccessor 由所有者等待 DisposeAsync；服务容器提供的共享访问器由容器释放。

条件查找统一使用 ConditionExtension 的匹配遍历，ConditionCollection 的 Contains/Find/FindAll/Match/Matches 转发到此入口。每层只返回本子树的匹配数量，数量上限按剩余额度传给子树，首项匹配须停止整个遍历。深度只在 AND/OR 组合切换时递增。匹配使用 FieldOperand.Name，与单个 Condition 一致，不限制操作符。需要确定等值时使用 ConditionExtension.TryGetValue；它复用深度为 1 的公共遍历并排除 OR 根，只接受 AND 链的等值常量，解包 ConstantOperand，拒绝区间、集合（字符串和 byte[] 除外）、条件及表达式。重复值按 Object.Equals 检查冲突，不推断数据库转换；泛型重载只在取得确定常量后转换，null 仅适用于引用或可空类型。DataServiceBase 的公开及受保护 UpdateAsync 统一调用此入口，不在服务层另写条件遍历；DeleteAsync 保留完整筛选条件。条件查找、条件改写和父记录条件投影继续使用 Find/Matches，不替换为单值提取。

DataServiceBase 构造时按类型继承层级选取最近一层声明的 DataServiceAttribute，泛型特性的不同封闭类型不跨层合并。没有本层声明时才继承；同层多个匹配声明维持反射歧义异常。

访问层按前回调、前事件、过滤器前段、执行、过滤器后段、后事件、后回调的顺序等待；前回调或前事件取消时跳过后续执行和后通知。服务层保留前事件后调用前过滤器、后事件后调用后过滤器的顺序。事件使用 Func<object, TArgs, CancellationToken, ValueTask> 并按订阅顺序逐项等待。失败立即向当前操作传播，不以 async void 或后台任务隐藏失败。

SelectAsync 在调用时启动一次准备，枚举时等待同一准备结果；未枚举也观察准备故障并释放上下文。可兼容的已完成短路结果保持对象身份。方法令牌和枚举令牌共同约束枚举；取消一个等待者不取消共享准备。IDataAccessContext 的 Dispose 只清理本地状态，不接管数据会话。

DataAggregateContextBase.GetValue<T> 对 BigInteger、Int128 和 UInt128 聚合值按目标数值类型检查溢出，避免先收窄到 Int64。

DataAccessorBase 在同一个异步作用域中执行命令的前置委托、事件、过滤器、提供程序与后置处理。ExecuteAsync<T> 首次推进时等待整个操作阶段结束并释放上下文，再在枚举方环境中打开和读取结果。前置委托写入的 AsyncLocal 可传到后置处理，不能泄漏到延迟结果的首行。Select 的准备阶段由 PrepareSelectAsync 单独承载。进入提供程序前短路或抛错时，ReleaseAsync 通过 GetFeature<IAsyncDisposable>() 等待操作级清理，不得借此处置共享服务。前置处理和清理均失败时按此顺序聚合。

ExecuteAsync<T> 按调用方的取消令牌推进结果枚举器。前置回调短路或后置回调替换的结果也由此处释放。MoveNextAsync 或 Current 失败后仍等待 DisposeAsync，两个不同的故障按读取、释放顺序聚合，保留原始异常层级。

DataCommandCollection.Script 用驱动名、脚本文本及完整的 DataCommandMutability 标志生成匿名命令缓存键。驱动名忽略大小写。候选命令在锁外构造，竞争时只登记一个实例。命中时先核对显式非空参数声明，再核对命令仍为 Text 且可变性和脚本文本一致。参数的物理占位符按原样核对。无别名时使用声明名，有别名时核对别名并按忽略大小写的逻辑名匹配。无声明时允许按键检索后链式登记参数。登记与核对均只枚举输入一次，遍历和释放同时失败时按此顺序聚合原异常。

参数按序比较。DateTime 默认值比较 Ticks 和 Kind，DateTimeOffset 使用 EqualsExact，Single 与 Double 比较位表示，Decimal 比较数值、小数位数和符号，其他值使用 object.Equals。声明集合中的空元素触发 ArgumentException，参数名为 parameters。参数值不参与缓存键。登记或执行期间不得重入或并发修改共享的命令元数据。

DataSelectContextBase.Result 可承载内存序列或兼容的异步序列。Get 的结果过滤发生在首次读取前；Getted 在取得首条或确认无结果后通知，DataGettedEventArgs.Result 是已有值快照，读取属性不再次枚举。DataGettingEventArgs 只提供待查询上下文与取消标记，不提供尚未取得的 Result。取消的 Get 不执行 Getted。

InsertManyAsync、UpsertManyAsync、带父键的子服务 UpdateManyAsync 与访问层 ImportAsync 支持 IAsyncEnumerable<T> 及原有内存集合输入。服务批量新增/增改通过 IAsyncEnumerable<IDataDictionary<TModel>> 的 OnInsertManyAsync/OnUpsertManyAsync 扩展点处理，逐条等待 OnModel 后的验证；公共内存入口也走这一扩展点。DataImportContextBase.Data 使用 object，ModelType 识别两种输入的元素类型。GetModelAsync/GetExportModelAsync 等待模板取数，导入流和导出流的所有权属于调用方。

子服务的 UpdateManyAsync(key, items, ...) 在 DataServiceBase.Update.cs 中统一处理同步集合和异步序列。对每个非空项调用 OnModel 绑定父键，再在同一事务内逐项调用 UpdateAsync。枚举器释放成功后才提交。读取或更新异常与释放异常按顺序合并，作为 RollbackAsync 的原因，保留原有聚合异常实例。

IPageable.Paginated 使用可等待的委托，分页处理完成后才输出首条记录。包装器按需订阅源事件并转发自身作为 sender，取消最后一个订阅者时解除源订阅。纯内存筛选可以同步计算，不允许由同步迭代器读取数据库。

GetDataDictionariesAsync<T> 为插入、复写和更新上下文提供可等待的数据字典遍历，支持异步引用类型、值类型及内存集合；同步 GetDataDictionaries<T> 只用于内存集合。上下文 Data 的重复读取能力由输入数据源决定，需要多次读取的业务在边界保存已验证字典，不能重复消费一次性源。服务导入的 OnImportAsync 数据钩子只接收 IAsyncEnumerable<TModel>。

DataUpdateContextBase 保持单条更新契约；业务后置过滤器若额外接受批量输入，按实际 Data 形态选择字典工厂，不能以 IsMultiple 推断批量。字典本身应视为单条。

DataDictionary.GetDictionariesAsync<T> 转换内存集合，GetDictionariesAsync<T, TSource> 转换异步数据源；公共工厂只负责字典转换与逐条等待 handle，服务授权、模式准备、OnModel 和验证保持在调用方。无回调入口接受末尾可选令牌；带回调入口的 handle 必填，允许显式 null。保留惰性枚举、空元素跳过和源枚举器的释放语义，不缓冲或重复消费输入。

## 命令拦截契约

`IDataAccessor.Interceptors` 是实例级登记入口。维护 `IDataInterceptor`、`DataInterceptionContext`、`DataInterceptionStatistics`、`DataInterceptionDuration` 与 `DataInterceptorCollection` 时保持 Core 独立于数据引擎。集合按引用去重，写入时替换快照。重复登记同一实例返回 `false`。移除和清空只取消登记，不释放实例。上下文的 `Context` 标识数据访问操作，`Parameters` 延迟创建，仅属于一次命令执行。全局挂载、时序和异步收尾见[数据引擎技能](../Zongsoft.Data/SKILL.md#命令拦截)。

## 数据对象描述

`src/Data/Exploring` 的 Tablature、Procedure 与 Field 独立保存逻辑描述。通过 ExplorerExtension 从 ModelDescriptor、IDataEntity 和 IDataCommand 转换，禁止持有模型或映射的反向引用。ToProcedure 复制命令的 Mutability。IDataProber 的简写重载传入未知变化性，完整重载按变化性、脚本、参数和取消令牌的顺序接收声明。Script(driver, script, procedure) 只取变化性与参数，缺少变化性时在登记前抛出 ArgumentException。Key 引用 Fields 成员，Result 为空引用表示未知，空集合表示确定没有表格结果。按名称访问的成员使用 ReadOnlyNamedCollection，名称不可变。浏览接口与探查接口位于 src/Data，驱动逻辑在 Zongsoft.Data。

DataType.Get(Type) 在解开数组元素之前将 byte[] 映射为 Binary，与字符串别名和 JSON 往返保持一致。byte[][] 仍为 Binary 数组。

检查 ToTablature 时，按继承层次覆盖同名成员后再解析关联，主键引用最终字段。模型跳跃关联仅使用属性类型或可解析的直接导航，不能从 Mapping 反查。实体和模型的零长度、零精度表示未指定，精度非零时保留零标度。命令参数的可空精度、标度和 Nullable 按声明复制。ProbeAsync(mutability, script, cancellation) 的令牌必填。

IDataEntity.SetKey 按声明顺序整体替换主键，名称忽略大小写并按首次出现去重。无参调用清除主键。DataEntityBase 直接保存主键成员数组，实体属性 IsPrimaryKey 按引用判断是否属于该数组。删除成员后重登同名属性须重新声明。属性所属实体绑定映射后，即使目标实体属于同一映射也禁止转移。Mapping.Merge 先记录两端的键名，再按原有成员在前、新成员在后的顺序绑定到最终属性。核对属性新增、删除、整体清空及映射合并后 Key 的实例与顺序，用数据服务的更新回填和条件转换验证位置绑定。

ModelAttribute.Key 在模型属性装配完成后按逻辑名称绑定到实际单值属性，并设置 Nullable=false 和 Sortable=true。ModelDescriptor.Key 在构造函数中初始化。直接赋值只改变有序成员，IsPrimaryKey 按引用判断。调整主键时核对 Key、HasKey 与主键身份变化的双向通知。集合删除、替换及清空先验证并计算新键，Changing 全部返回后统一更新索引、归属和主键，再触发 Changed。前置通知失败保留旧状态，后置通知失败保留完整新状态。改名同步名称索引，原位替换同名单值属性保留主键位置，移除后重登须重新声明。KeyJsonConverter 只读写名称数组，IJsonOnDeserialized 在 Properties 填充后重绑，拒绝缺失、重复或导航成员。单值属性的 JSON 数值默认值优先读取 Int32、Int64，其余通过 Common.DecimalUtility.TryParseExact 判断能否精确表示为 Decimal，失败时读取 Double。验证长整数、高精度小数及极小浮点数往返。服务描述器优先取有效实体主键，只有模式时从成员所属实体解析，键不完整则清空，不能污染类型缓存。ToEntity 与 ToTablature 使用模型主键顺序。回归见 ModelDescriptorTest、ModelDescriptorServiceTest 和 ExploringTest。

Procedure.Result 由 ReadOnlyNamedCollection 校验名称唯一性，null 表示结果未知。Procedure.Parameter 的 DefaultValue 初始化器用 Type.Missing 表示未声明默认值，显式 null 表示数据库空值。

命令集合通过 IsAnonymous 区分 Script 登记的命令。参数声明与命令缓存一致性检查包含 Precision、Scale、Nullable、Alias 及默认值。命令参数 Value 为空引用时没有默认值，DBNull.Value 表示显式空默认值。Procedure.Parameter 的 DefaultValue 初始化器区分这两种情况。测试见 test/unit/Data/ExploringTest.cs。

## 数据验证与异步结果转换

ModelValidator 是实现 IModelValidator 的独立无状态实例组件，Default 提供只读默认实例，TryValidate/TryValidateAsync 返回布尔结果并追加标准 ValidationResult，Validate/ValidateAsync 在失败时抛出 ValidationException，附带原始成员值。成员、类型和模型接口按阶段执行，失败不进入下一阶段。net11 异步入口优先等待 AsyncValidationAttribute 和 IAsyncValidatableObject，不再调用其同步模型接口；同步入口只调用同步规则。成员集合复用 Model.GetDescriptor(Type)，只缓存声明模型的验证特性及物化委托，不另行反射发现成员；取值复用 Reflection.Reflector，显示名按 Display、DisplayName、描述器 Label 回退。Model.GetModelType(IDataService) 公开服务模型类型提取能力，使用 ConcurrentDictionary 按服务 CLR 类型缓存解析出的模型 Type（包括非泛型服务的空结果），不保存服务实例或映射状态；多个不同模型契约仍抛出 InvalidOperationException，不缓存异常。不读取服务映射描述器或改写全局类型描述器。

ModelDescriptor 包含公共可写字段及可读写的非索引属性，排除 ModelProperty.Ignored 成员；接口属性按名称忽略大小写去重，较派生声明优先，无继承关系的同名声明保留先遇到的成员。动态模型通过 Model.GetModelType 还原声明类型；支持闭合泛型业务模型，排除开放泛型和泛型集合。只读成员不加入描述器，以保持 ToEntity 的持久化成员范围。

ModelValidatorContext 保存声明模型类型、原始 IDataDictionary、可选 DataService、Members 与 States。构造函数统一以 Type、object 为前两个参数，提供双参数、第三参数为 IServiceProvider 和第三参数为 IDataService 的三个重载，均不设置可选参数。双参数构造函数统一检查并初始化模型类型、数据、Members 和 States；两个三参数重载均调用双参数构造函数，再分别保存显式传入的服务提供程序或数据服务；IDataService 重载不保存提供程序快照。显式传入空的第三参数时，使用参数名或明确类型选择重载。Members 为每次上下文独立的忽略大小写 ISet，默认空集，不自动填充；只对选中的描述器成员执行转换检查和注解。类型特性及模型接口仍按阶段执行，模型自行返回的错误不按成员名单过滤。Data.Contains 仅表示数据存在。字典或匿名对象只物化 Members 指定且描述器支持的字段，未选中字段保持构造默认值；现成模型实例直接复用，原始数据不回填。标准 ValidationContext 使用 DataService?.ServiceProvider，缺少时回退到显式传入的私有 _serviceProvider，不提供公开 ServiceProvider 属性。标准 Items 关联当前 ModelValidatorContext，States 复制到各标准上下文的 Items；缓存不保存请求数据或数据服务。

DataServiceValidatorBase 同时实现 IDataServiceValidator 和 IModelValidator，默认组合 ModelValidator.Default，受保护构造函数可接收替代模型验证器。公开服务验证入口非虚，派生类通过 OnValidateAsync 重载修整条件或准备字段；准备完成后创建带当前 DataService 的上下文，并从 ModelDescriptor.Properties 按已解析 Schema 填充 Members；新增和增改包括缺失成员，更新再检查 IDataDictionary.Contains，然后执行模型验证，将失败转换为 DataArgumentException。独立 TryValidate/TryValidateAsync 只委托模型验证，不执行服务准备。IModelValidator 的 TryValidateAsync(context, cancellation) 默认实现与基类同名便捷重载均转发到结果集合为 null 的长重载，保留取消令牌；长重载的 results 参数必填。IModelValidator 返回假时，非空错误集合至少追加一个 ValidationResult。自行同时实现两个接口的验证器也必须遵守写入准备后执行模型验证的约定；不按方法实现推断行为。业务异常与取消直接传播，准备完成后再次检查取消。

服务验证只处理 IDataService 写入入口的模型数据，不解析或求值 Operand，不推断 IDataValidator、序列、IDataValueBinder 或数据库默认值的输出，不从映射元数据合成验证注解。自定义写入由业务代码保证有效性，直接 IDataAccessor 调用不经过服务验证器。ImportAsync 不经过该服务验证入口，访问层 ValidatorSuppressed 不控制服务验证。

IDataMutateContextBase.Returning 是四种写入上下文各自拥有的混合种类请求与结果，初始列和行均为空。扩展在执行前追加必需列，完成后只读本次结果；不能借用或改写 Options.Returning、Parameters。DataServiceBase 的导入数据入口通过 IDataAccessor 的前后回调调用已有服务过滤器；前置短路跳过执行及后置过滤器，后置故障向调用者传播。

Returning 的 ColumnCollection 使用列数组，构造时复制输入数组，增删列时替换数组。TryGetValue 按不区分大小写的名称与 ReturningKind 查找并返回实际存储的列；省略种类或传入 null 时使用集合固定种类，无固定种类则使用 Older。名称为空、种类与集合不符或列不存在时返回 false，输出默认值；Contains(name, kind) 复用此查找入口。Row 保存采集时的列数组、默认 ReturningKind 和值数组，通过名称与 ReturningKind 查找值。RowCollection 根据列数组身份及读取器字段名缓存列序号，优先匹配别名，再回退到名称；缺失列与数据库空值分别保存。

RowCollection.Populate 解析并追加当前记录，AddRange 直接追加另一个行集合中的行。Core 只负责记录解析和行集合操作，操作过程中的暂存、成功追加与失败丢弃由 Data 引擎负责。集合不支持并发修改。

Row.ToDictionary(kind)/ToDictionary<T>(kind) 使用该行采集时保存的列和值生成忽略大小写的独立字段字典，再复用 DataDictionary 工厂。缺失字段跳过，null 保留，不按 T 反射补字段，不深复制字段值。必须显式选择 Older/Newer，非法或与固定种类冲突时抛出 ArgumentOutOfRangeException。RowCollection.ToDictionaries 两个重载逐行惰性转换，每次枚举生成新的字典，不跳过空投影行、不修改结果、不查询数据库。事件等需要稳定集合的调用方自行一次物化；选项复用时自行截取本次新增行。

IDataValidator 的条件验证使用 ValidateAsync；字段验证使用 OnImportAsync、OnInsertAsync、OnUpdateAsync，返回 DataValidatorResult。HasValue 为 false 表示不提供替代值，为 true 时 Value 允许为 null 或 IDataValueBinder。上下文验证保持显式条件优先、缺少验证器及 ValidatorSuppressed 跳过验证器的行为，不自行改写 Criteria；字段转发保持 Insert/Update 的选择规则。IDataValueBinder.BindAsync 在参数绑定时被等待，不能在返回验证结果时提前执行。

Pageable.FilterAsync/MapAsync 消费 IAsyncEnumerable，按原枚举次序逐条等待回调，把枚举取消令牌传给源与回调。FilterResult<T>.Accepted 决定是否输出 Data，允许接受 null，default 表示丢弃。纯内存 Filter/Map 保留；包装器传递 IPageable、Suppressed 和分页事件，事件 sender 为最外层包装器。重复读取 Current 不重复调用回调；提前退出或失败等待源枚举器释放，并保持标准 await foreach 的异常优先级。

## 事务生命周期

[TransactionContext](src/Data/TransactionContext.cs) 的根锁协调登记、活动计数和决议接受。只有数据库会话实现 [IEnlistment](src/Data/Transactions/IEnlistment.cs)。检查唯一登记、隔离级别继承、子回滚不可逆、父范围拒绝显式终结和处置使后代失效。用 EnlistmentContext.Enter 保护未结束的命令、枚举与原生租约。

[终结入口](src/Data/TransactionContext.Lifetime.cs) 在调用方同步恢复父环境。先拒绝驱动回调对所属根事务的反向等待，再处理环境恢复。被拒绝的请求不能清空正在终结的环境。验证跨 await 的父范围恢复以及后台任务捕获的已结束范围不可继续使用。提交前取消可重试。终结后用 Context.Status 和 IsEnlisted 判断结果。EnlistmentResult 报告实际状态和主异常。验证失败与回滚失败均保留，数据库提交响应不明时禁止补发回滚。

先发布根条件，再脱离原事务等待 OnCommitted、OnRollbacked 和 OnCompleted。分别测试顺序、逆序和结果未知。用 [事务测试](test/unit/Data/TransactionTest.cs) 和条件事件测试验证新建事务、回调内的数据访问、远程事件、故障隔离与日志次数。

## 应用宿主生命周期

ApplicationContext 通过 IHostedLifecycleService 等待工作器启动、失败回滚和停止；同一阶段共享完成任务，取消等待不放弃清理，回调不得反向等待所属上下文生命周期。Exit()/Exit(exitCode) 只请求 IHostApplicationLifetime.StopApplication，不强制结束进程。上下文通过 DisposeAsync 等待实际停止，再释放自有初始化器和模块；自有资源清理后等待 Logging.FlushAsync，共享日志接收器由宿主释放。容器解析的初始化器由容器释放。IApplicationBuilder<TApplication> 使用 BuildAsync，创建入口须等待初始化失败时的异步释放。服务容器视图不拥有其引用的容器，根容器支持异步释放。

## 终端输入

ITerminalExecutor 仅通过三个 RunAsync 重载运行命令循环，调用方等待 Task<int> 获取退出码。ITerminal.Input 使用 TextReader；普通流和内存文本直接使用 StreamReader、StringReader。Terminal.Console.Input 默认返回唯一的进程级行读取器，仅两种 ReadLineAsync 共用读取状态，ReadLine 始终抛出 NotSupportedException，不消费待领取结果；首次读取启动一个后台线程，按需调用 Console.In.ReadLine，不预读下一行。标准输入同时只允许一个等待者，取消只结束等待，未完成读取及结果留给下一次调用，EOF/故障保留；Peek 和字符读取不受支持。标准输入 Dispose/Close 无操作，执行器停止不关闭输入或等待底层标准输入读取。注入读取器由创建者释放，其取消语义取决于具体 TextReader，不承诺标准输入的结果保留行为。读取开始后不得更换 Console.In 或混用其它标准输入读取入口。具体契约见 [终端输入](docs/terminal-input.zh-Hans.md)。

ITerminal.Abort 同步触发 Aborting 并返回最终 Cancel，异常向调用方传播。Core 不订阅全局进程信号或修改控制台模式。Plugins 终端宿主对 Ctrl+C 优先通知终端、未处理时停止，SIGQUIT/SIGTERM 直接停止，等待业务清理。ReactiveAsync 在运行取消或进入失败后仍等待不可取消的退出清理，保留运行和清理故障。

## 周期任务生命周期

[Common.Timer](docs/timers.zh-Hans.md) 通过构造回调组合行为，构造时不启动时钟；每次 Start 创建独立的私有 Runner 并串行执行回调。每次运行使用接受 TimeProvider 的 PeriodicTimer，顺序等待 tick 与回调，由 PeriodicTimer 合并到期通知；所有生命周期状态共用同一个短锁。Start、Stop、StopAsync、Dispose、DisposeAsync 均无取消参数；每次运行创建内部取消源，停止和释放请求取消在途回调。Stop 不等待回调和清理结束，StopAsync 等待实际退出及收尾；Dispose 永久关闭但不等待，DisposeAsync 永久关闭并等待同一次清理，重复释放不重复清理。调用方在释放后不得再启动或访问 Period，仍可读取 IsRunning、IsDisposed。Failed 在清理结束后通知故障，Stopped 随后通知每次实际运行已结束；派生类通过 OnFailed(FailureEventArgs) 和 OnStopped(EventArgs) 定制通知，调用基类方法以通知订阅者；Failed 逐个调用订阅者，Stopped 使用普通事件调用、订阅者抛错中断后续通知；异步停止与异步释放等待通知调用结束并保留运行和通知异常，计时器内部观察后台任务异常、不写日志。回调及取消或事件通知不得反向等待自身运行；回调内请求停止或释放用 Stop、Dispose，由调用方保证不存在循环依赖，计时器不检测执行上下文。运行结束前不得释放回调依赖的外部资源。所有者通过事件衔接业务任务时，业务任务在事件调用链外等待 StopAsync 后继续。自定义 TimeProvider.CreateTimer 须成功返回有效计时器；不额外包装 PeriodicTimer 的失败构造终结器限制，具体约束见计时器文档。测试见 test/unit/Common/TimerTest.cs，使用受控时钟和同步信号验证时序。

[Spooler<T>](docs/spoolers.zh-Hans.md) 以周期、满载写入或显式 FlushAsync 串行触发消费性 IEnumerable<T> 回调；支持组合和继承，Limit=0 为无界，正数同时限制容量与每次枚举数量。生产者在满载时参与刷新；FlushAsync 等待在途回调，再处理一轮剩余数据，不建立接收水位。仅实现 IAsyncDisposable；通道引用置空统一表示关闭并确定唯一关闭执行者，DisposeAsync 停止接收并结束容量等待，排队刷新取得执行权后检查关闭状态；释放等待在途刷新、计时器清理及故障通知，重复调用共享结果，不排空缓冲区。派生类通过 DisposeAsyncCore 在等待基类后清理回调依赖；周期和通知异常由异步释放传播，显式操作异常仍归原调用方。直接操作传播异常，周期故障终止该次定时运行并通过 Failed 通知，不永久关闭缓冲器、不重试、不写日志。Failed 使用普通事件调用，订阅者抛错中断后续通知，运行及通知异常保留到异步释放。调用方负责避免在回调与通知中等待自身刷新、异步释放或满载投递，有容量时允许投递；所有者在回调外等待释放，观察异步投递并管理依赖资源。两个构造函数均可传入 TimeProvider clock 控制周期触发。`Zongsoft.Caching.Spooler` 指标源发布接收数、当前队列、回调耗时、满载投递耗时和回调故障数；无监听器时不读取操作时钟，队列使用弱引用注册表按需采集，关闭时注销并清空 reader 委托。FileLogger 拥有其缓冲器，通过 Failed 转发周期故障；仅提供异步释放，停止接收并等待缓冲及直接写入后清理同步资源，不自动排空。测试见 test/unit/Caching/SpoolerTest.cs、SpoolerDiagnosticsTest.cs 及 test/unit/Diagnostics/FileLoggerLifecycleTest.cs；性能工作负载位于 benchmark。

## 网络声明值

[NetworkAddress 和 NetworkProtocol](docs/networking.zh-Hans.md) 提供通用网络地址及协议组合的解析、规范化和相等语义，均实现 `ISpanParsable<T>`（包含 `IParsable<T>`），公开 string 与 `ReadOnlySpan<char>` 重载。NetworkAddress 不设置应用方案白名单，保留地址族、区分大小写的 IPv6 区域及原始路径。NetworkProtocol 接受任意合法上层名称与 tcp、udp、http、http1、http2、http3 承载组合，组合顺序无关，不补全应用协议的默认承载。集合使用必须指定分隔符的 Parse/TryParse 重载，在相同上层名称内归并 HTTP 泛称，保留所有显式版本及未指定承载的名称。先通过 TemplateEvaluator 求值，再解析协议文本；应用简写、绑定路径限制及地址与协议的一致性由消费者负责。二者不执行 zongsoft.tools.binding PI、不探测后端、不选择最高版本、不生成代理配置。EndpointConverter 的 EndPoint 转换及 HandlerAttribute 的元数据契约保持独立。测试为 Communication/NetworkAddressTest 与 NetworkProtocolTest。

## 时间范围

`Range.Timing` 的泛型工厂通过既有 `DateTime` 计算生成 `DateTime`、`DateOnly` 或 `DateTimeOffset` 区间。`DateOnly` 提取日期，`DateTimeOffset` 按每个端点的 `DateTime.Kind` 和本地时区构造，转换前校验 UTC 表示范围；`Day(DateTimeOffset)` 保留实参偏移量。日、月、年末端精度为毫秒，周末端精度为秒，区间包含两端。

`RangeParser.Parse` 直接返回输入的边界切片，识别可选的一层圆括号、单个 `~` 和独立通配符 `*`／`?`，拒绝残缺或嵌套括号、重复分隔符及通配符拼接。`DateTimeRangeParser.Parse<T>` 使用 `OrdinalIgnoreCase` 的冻结字典按字符跨度查找函数枚举，最多三个参数存于栈上；参数读取使用 `int.TryParse`，先校验参数个数、单位、日历日期、时间运算及偏移转换边界，再求值。两个内部解析器均以结果表示格式或边界错误，不使用异常作为解析分支；时间解析器以 null 表示交给普通范围语法处理。公开 `Range<T>.Parse` 在失败时抛出异常，`TryParse` 对这些失败返回 false 并保留默认输出。相关测试位于 `test/unit/Data/RangeTest.cs`。

## 条件表达式

`Condition.Expression` 和 `Criteria.Transform` 分别由 `Condition.Parser`、`CriteriaParser` 解析。`Condition.Parser.cs` 中的 `Constant` 节点保存常量值，`Condition.Literal` 负责常量的解析和格式化。`Condition.Parser.Binding.cs` 生成只读引用清单，解析成功后每项选择一次行为。`Term`、`Field` 和 `Parameter` 的 `ToString()` 仅供诊断，绑定结果的持久化使用 X 格式。绑定结果和集合枚举快照仅属于当次调用。聚合名称必须是标识符词素。直接比较的空值检查适用于两侧，`=` 和 `!=` 在绑定时将左侧空值移到右侧，保留子表达式内部参数的原值。`Operand` 用同一张表定义操作元类型、符号、元数和优先级。解析时，`Operand.TryGetOperator` 按符号和元数反查类型与优先级。格式化时，`Operand.GetOperator` 按类型取得符号、元数和优先级，`Operand.GetSymbol` 返回对应符号。`BinaryOperand` 的相等性和哈希包含运算类型及有序的左右操作元。`&`、`|` 的布尔或整数语义由数据引擎确定。负数常量由数字词法器识别。一元位置的 `!`、`~` 分别对应 `Not`、`BitwiseNot`，`BETWEEN` 的边界仍以 `~` 分隔。`Condition.Parser` 配置词法分析器，`Condition.Utility` 通过 `GetSymbol` 和 `TryGetOperator` 共用条件操作符及别名表，解析器组合 `NOT IN` 和 `NOT EXISTS`。工具类还集中维护关键字、聚合名称双向转换及类型长度规则，供解析和格式化共用。模型转换和绑定通过同一工具类处理忽略规则。`Operand.Count()` 和 `Operand.Count("*")` 的 `Member` 均为空字符串。`#COUNT(Details.*)` 保留成员 `Details.*`，字段引用和原文位置只覆盖 `Details`，内部筛选以该导航为作用域。构造函数和格式化器用 `AggregateOperand.HasWildcard` 判断行计数。只有 `COUNT` 允许单独或路径末段的 `*`，拒绝用反引号引用星号字段。解析器保留 `DISTINCT`，绑定时由 `AggregateOperand` 按 `HasWildcard` 取消行计数的去重。`DataAggregate.HasWildcard` 识别修剪后的空名称、`*` 和一层导航通配符。构造函数保留 `Details.*` 的完整名称，取消行计数的去重，并校验通配符位置和聚合函数。`DataAggregateContextBase.GetValue<T>()` 仅对独立聚合的 `BigInteger` 结果执行目标数值类型的受检查转换，模型填充仍使用驱动读取器。显式单项组合保留 AND 或 OR，等值提取仍排除 OR。修改表达式时同步核对 `Condition.Formatter`、`Condition.Literal` 和 JSON 的 `ConditionConverterFactory`，并运行 `test/unit/Data/ConditionExpressionTest.cs`、`ConditionValueTest.cs`、`CriteriaTest.cs` 和数据驱动的条件测试。

## 查询设置解析

`Range<T>`、`Mixture<T>`、`Paging`、`Sorting` 的公开 string/span 入口共享解析逻辑，显式实现 `IParsable<TSelf>` 和 `ISpanParsable<TSelf>` 的带 provider 方法，沿用当前区域设置。`Mixture<T>` 按括号深度区分顶层多值逗号和时间函数参数逗号，多值采用通用转换器逐项解析，任一非空项失败时保持默认输出。JSON 字符串复用 `Mixture<T>.TryParse`，JSON 数组逐项读取值，保留空字符串、空选择和空范围的 JSON 行为。`Paging.TryParse` 拒绝页数为零及页大小越界的结果文本；`Sorting.TryParse` 对空名称及非法切片返回失败。接口测试按类型放在 `test/unit/Data/RangeTest.cs`、`MixtureTest.cs`、`PagingTest.cs` 和 `SortingTest.cs`；Criteria JSON 路径和日期时间选择测试位于 `test/unit/Data/MixtureTest.cs`。

`Range<T>`、`Mixture<T>` 及其范围工厂、范围条件构建器、Web 绑定器只约束 `T : struct`。范围统一使用 `Comparer<T>.Default`，允许泛型比较、非泛型比较及枚举，相等性使用 `EqualityComparer<T>.Default`。`Condition.In/NotIn` 仅包装值集合，不要求元素实现比较接口。缺少顺序比较能力的类型在范围比较时由默认比较器抛出 `ArgumentException`，范围解析入口在 `TryParse` 中将其转为失败。范围比较契约测试位于 `test/unit/Data/RangeTest.cs`，多值相等性及无序值类型选择测试位于 `test/unit/Data/MixtureTest.cs`。

## 服务注册与解析调用链

- [ServiceCollectionExtension](src/Services/ServiceCollectionExtension.cs) 扫描程序集 DefinedTypes，跳过非类和未闭合的泛型类型：`IServiceRegistration` 支持非公开实现，优先使用公开静态字段或属性供应实例，否则以公开或非公开无参构造创建；无实例供应的抽象注册器不实例化。普通 `ServiceAttribute` 与选项扫描仍要求 Type.IsVisible；通常将实现注册为 Singleton，契约指向同一实例，Members 分支读取静态成员。不要推断成 transient。
- 模块归属来自 [ApplicationModuleAttribute](src/Services/ApplicationModuleAttribute.cs)，可沿点分主程序集约定查找；[ApplicationModule.Services](src/Services/ApplicationModule.cs) 延迟建立命名容器，模块注册优先，再回退共享服务。模块容器不是每次 HTTP 请求的作用域。
- [ServiceProvider](src/Services/ServiceProvider.cs) 对集合结果先收集模块项，再补共享项，按具体类型去重；修改顺序与去重方式会影响 Find 和默认服务选择。
- [ServiceProviderExtension](src/Services/ServiceProviderExtension.cs) 区分别名 Resolve 与匹配器 Find；[ServiceLocator](src/Services/ServiceLocator.cs) 的 `name@provider` 先解析提供者，再调用 `IServiceProvider<T>.GetService(name)`，不是解析模块容器。
- [ServiceInjector](src/Services/ServiceInjector.cs) 处理可写公共字段/属性的服务和选项注入。`ServiceDependency.Provider` 选择模块容器，ServiceName 才是请求具名实例；`~`/`.` 可映射所属模块名。
- 应用自定义 `Module.Current` 及模块树节点由应用提供，Core 不存在通用的 `Module.Current` 单例。不要为了让示例编译新增这种全局 API。

## 配置与验证陷阱

- 修改普通设置（`Settings`）、连接设置（`ConnectionSettings`）、字典接口、`Value` 或配置绑定时，先读[设置契约](docs/settings.zh-Hans.md)，从[配置测试](test/unit/Configuration)中选择对应行为的回归；驱动原生参数通过 `GetOptions()` 生成。
- [XmlStreamConfigurationProvider](src/Configuration/Xml/XmlStreamConfigurationProvider.cs) 将 XML 属性映射为配置键，文本节点则按 `[value]` 集合项处理。写标量配置时核对实际键，不能套用其它 XML Provider 的直觉。
- 连接设置驱动、服务注册、提供者首次创建分属不同阶段。服务出现在容器中不证明配置或底层 SDK 可用。
- 服务测试路由：[ServiceLocatorTest](test/unit/Services/ServiceLocatorTest.cs)、[TaggedServiceTest](test/unit/Services/TaggedServiceTest.cs)。插件装配回归需另验证应用与模块容器、属性注入、配置键和共享实例身份。
- 所有权以实际注册与工厂为准，普通消费者不释放解析到的共享实例；实例被缓存、弱引用或静态复用也不等于自动实现取消/请求隔离。

## 领域路由

- 消息契约变化同时使用 [../messaging/SKILL.md](../messaging/SKILL.md) 检查全部驱动。
- 数据 Schema 或映射变化使用 [../Zongsoft.Data/SKILL.md](../Zongsoft.Data/SKILL.md)。
- 插件装配变化使用 [../Zongsoft.Plugins/SKILL.md](../Zongsoft.Plugins/SKILL.md)。

## 验证

`Zongsoft.Core.slnx` 和默认 Cake `test` 只包含 `test/unit/Zongsoft.Core.Tests.csproj`。终端输入和 Shell 进程测试位于 `test/integration`，通过 `test/integration/Zongsoft.Core.Tests.slnx` 或 Cake `integration-test` 显式执行；Windows Shell 场景只在 Windows 运行。构建主解决方案并运行对应单元测试，集成测试按所改行为单独选择。公共行为变化至少选择一个真实下游实现做定向构建；多目标差异分别验证 net10.0、net11.0。

集成测试通过重定向标准输入管道和隔离子进程验证进程级读取器；受控 `TextReader` 使用显式门闩模拟阻塞的原生输入。Windows Shell 用唯一命名管道控制测试子进程，并持有进程句柄完成期限控制和清理；不将这类场景加入默认单元测试。

## 进程内监测

`Superviser<T>` 使用一份注册字典和一个 `Common.Timer`。[Supervision](src/Components/Superviser.Supervision.cs) 表示一轮监测，兼作观察者和共享凭证。注册键的哈希与比较必须稳定、快速、无副作用且不可重入。首次注册在锁内占位，同键调用共享凭证，初始化失败只撤销本轮注册。业务回调、订阅和凭证释放均在锁外执行。

允许接入已经运行的采集器。订阅返回后开始计时，此前的数据和错误不补发。默认期限为 60 秒，零禁用，负数无效。扫描、报告和同键注册检查过期，查询和枚举不续期。扫描器启动时抑制执行上下文流动。正常报告清零错误次数，错误报告刷新活动时间，默认超过非负上限时结束监测。

`Supervisable<T>` 同时只接受一个观察者。异步操作开始时保存本轮 `Observer`。报告直接转发，允许并发和重入。监测器在锁内更新计数，在锁外调用 `OnError`。终止不等待在途报告，旧凭证与迟到的故障判断不能影响新注册。业务方协调同一实例的关闭和复用，回调只做快速处理。

发布前取消由注册方释放迟到凭证，无配对事件。发布期间取消立即摘除注册，发布方在通知返回后完成清理。正常取消依次释放凭证、通知对象、触发 `Unsupervised`。事件或取消通知失败写入诊断，注册不回滚。单独取消的凭证释放异常在通知后向调用方传播，批量、扫描及延迟清理记录失败并继续。监测器释放后拒绝注册和新增事件处理器，尚未结束的通知保留配对事件。

[范例程序](samples/superviser/Program.cs) 负责释放自有采集器和重连定时器。只为启用重连的故障或失活实例保留名称。重连前核对实例身份，手动取消、关闭、清空和退出都要取消尚未执行的重连。同键冲突时只释放未采用的实例。

[采集器](samples/superviser/MySupervisable.cs) 的 `Open()` 支持先运行后注册。终端的 `open` 和 `resume` 统一调用 `Resume()`，在采样锁内检查当前订阅再启动定时器，防止批量操作拿到旧快照后提前恢复采样。心跳只报告活动，不更新采样时间。按[范例说明](samples/superviser/README.zh-Hans.md)检查暂停时的心跳、失活重连和等待期间取消。[单元测试](test/unit/Components/SuperviserTest.cs) 使用独立的测试对象覆盖注册、并发报告、过期、事件及释放。

## 内存缓存

[MemoryCache](src/Caching/MemoryCache.cs) 复用微软缓存的存储、过期检查和逐出回调。`CreateEntry` 在私有锁内提交条目，与显式删除、清空、事件订阅和释放状态切换互斥。工厂、异步等待和公开事件处理器在锁外执行。`SetEntry` 在提交前检查包含待写入项的数量，允许 `Limited` 处理器清空缓存。工厂或通知期间缓存已释放时跳过提交。

`Remove(key, out value)` 在锁外读取值，在锁内复核引用后按键删除。相同引用或两个空值视为相同，后台过期和压缩独立执行。键的比较和令牌操作可能在锁内运行，必须快速完成，不得重入修改缓存。

每个带依赖的条目使用独立的 `Dependency` 转发 `IChangeToken`。微软缓存直接挂接主动令牌，被动令牌仅检查 `HasChanged`。底层注销和逐出回调共用幂等释放逻辑。凭证字段以依赖实例自身表示已释放，逐出先于注册返回时，由注册方注销迟到的凭证。注销异常通过 `Trace` 报告，不妨碍其他条目清理。

`Dispose()` 在锁内摘除底层缓存并清空事件，锁外先调用 `Clear()` 触发注销，再释放底层缓存。已取得委托快照的通知可以继续执行。共享实例忽略释放。回归测试见 [MemoryCacheTest](test/unit/Caching/MemoryCacheTest.cs)。

## 缓存扫描器

`MemoryCacheScanner` 只定时调用缓存的内部 `Scan()`：用私有缺失键触发底层缓存按 `ScanFrequency` 执行后台过期检查，不插入条目、不刷新业务条目的滑动有效期，也不调用 `Compact(0)` 创建压缩候选列表。底层过期扫描间隔在缓存构造时设置；`Scan()` 仅触发检查并忽略缓存已被并发释放时的 `ObjectDisposedException`，不负责同步 `Options` 的后续修改。

`MemoryCacheScanner` 构造及重启都通过 `CreateTimer` 创建定时器。创建时抑制执行上下文流动，保留调用方已有的抑制状态，不让定时器持有请求上下文。构造时校验周期但不启动；设置周期失败时释放新定时器并保留原始异常。

`Start/Stop/Dispose` 与定时器回调共用扫描器的私有锁。运行期间重复 `Start()` 复用当前定时器并立即重新排期，`Stop()` 释放本轮定时器，重启时创建新定时器。回调在锁内按定时器实例核对所属轮次并取得缓存，随后在锁外触发检查。停止后，尚未取得缓存的旧回调失效，已经取得缓存的回调仍可继续。`Dispose()` 清除引用并停止定时器，不等待已经开始的底层检查或逐出通知，不释放缓存；释放后 `Stop/Dispose` 幂等，`Start` 抛 `ObjectDisposedException`。回归测试见 [MemoryCacheScannerTest](test/unit/Caching/MemoryCacheScannerTest.cs)，覆盖空闲过期、滑动有效期、上下文隔离、定时器复用和释放、迟到回调、并发控制、阻塞和重入释放，以及原始逐出回调竞态。测试需区分定时器访问扫描键与底层异步过期检查，分别验证阻塞期间的终结行为。

## 命名集合

`src/Collections/NamedCollection.cs` 和 `src/Collections/ReadOnlyNamedCollection.cs` 共用 `OrderedDictionary<string, T>` 的构造逻辑。名称由 `nameSelector` 在收录或替换时提取，必须非空、非空白且唯一，默认比较器为 `StringComparer.OrdinalIgnoreCase`。元素留在集合期间应保持名称稳定。只读集合独立保存成员和顺序，保留元素引用。

公开的 `Contains`、`IndexOf` 和 `Remove` 按名称操作。可写集合通过显式接口实现按元素比较的同名操作，尤其要区分 `T` 为 `string` 的情况。相关测试位于 `test/unit/Collections/NamedCollectionTest.cs`。

## 字典变量视图

IVariables、Variables（含 Variables.Environments.cs）和 VariablesExtension 位于 src/Common，命名空间为 Zongsoft.Common。变量契约独立于表达式和模板语法；ProfileExtension 留在 Configuration.Profiles，TemplateEvaluator 留在 Text.Templating，均使用此公共契约。变量行为测试位于 test/unit/Common。

Variables.Wrap 提供 Wrap<TDictionary>(TDictionary dictionary, bool reuse = false) where TDictionary : IDictionary，以及 IDictionary<string, object> 和 IDictionary<object, object> 两个接口重载；VariablesExtension.ToVariables 提供相应三个扩展方法。非泛型 IDictionary 的具体实现优先匹配受约束泛型入口，避免普通 Dictionary 直接调用的重载歧义。公开入口不接受任意 object；同时实现两个泛型接口但未实现非泛型 IDictionary 的类型须显式转换，裸 null 须指定字典类型。内部适配器依次优先使用字符串键泛型接口、对象键泛型接口和非泛型接口，null 抛 ArgumentNullException，参数名为 dictionary。字典本身实现 IVariables 时直接返回，其它字典由私有嵌套适配器包装。默认每次新建适配器，不读取、登记或移除缓存条目；reuse=true 时统一 ConditionalWeakTable<object, IVariables> 按引用身份复用，不同静态接口类型共享视图且不阻止无外部引用对象回收。缓存同步不扩展到源字典。仅字符串键提供变量，其它键忽略且不调用 ToString；查询遵循 Variables 的完整键约定和 OrdinalIgnoreCase；标准 Dictionary、ConcurrentDictionary 使用相同比较器时直接查询，其它来源按枚举顺序返回第一个匹配项，不检查重名，null 值仍查询成功。测试覆盖引用身份、并发复用、关闭复用、GC 生命周期、实时修改和模板集成。详见 [变量文档](docs/variables.zh-Hans.md#字典变量视图)。

## 多来源查询

VariablesExtension.TryGetValue 为 IEnumerable<IVariables> 提供四个重载，布尔 fallback 缺省为 false。启用时按命名空间层级查询：每一级先按来源顺序进行 false 查询，再进入父级直至全局；全部普通查询失败后，才按来源顺序执行 null 命名空间的 true 查询，允许来源自身已声明的默认值。命中 null、空字符串、false 或 0 均终止。模板通过 TemplateEvaluatorOptions.Fallback 控制，默认 false，递归沿用。命名空间没有查询模式保留名。来源集合可重复枚举且查询期间稳定，忽略 null 来源，不缓存或吞掉异常；TemplateEvaluator 独立拒绝 Providers 中的 null。详见 [多来源查询](docs/variables.zh-Hans.md#多来源查询)。

## 环境变量视图

Variables.Environments(EnvironmentVariableTarget target = EnvironmentVariableTarget.Process) 及私有适配器位于 Variables.Environments.cs。每个有效来源共享无可变状态的视图，查询直接调用 Environment.GetEnvironmentVariable(name, target)，不缓存值、不展开、不合并来源。只提供全局命名空间，null/empty 等价；非空命名空间仅在 fallback=true 时回退到全局，本目标没有额外默认值，名称为 null 抛 ArgumentNullException。原生空字符串仍表示成功；Unix/Linux 的 User/Machine 查询为空，无效 target 在工厂抛 ArgumentOutOfRangeException。IVariables 保持名称与命名空间使用 OrdinalIgnoreCase 的原契约；只有 Variables.Environments 返回的视图是明确特例，环境变量名称遵循平台规则，Unix/Linux 调用方负责大小写。字典/Profile 行为不变。Wrap(Environment.GetEnvironmentVariables()) 是字典快照，不具备环境实时视图语义。测试只修改唯一名称的进程环境变量并在 finally 恢复，不修改 User/Machine 或依赖真实环境值。

## 命令选项变量

`Options.Switch(name)` 保留普通开关的容错行为。需要模板或严格校验时使用 `Options.Switch(name, resolver)`，裸开关跳过委托，其他情况按名称委托取值，返回 null 时沿用原选项或声明的默认值。布尔文本统一由 Core 转换器解析。测试覆盖空值、别名、错误和回退。

[CommandLine.CmdletOptionCollection](src/Components/CommandLine.Options.cs) 显式实现 IVariables 的四个查询重载：不带布尔参数等价于 fallback=false。只提供全局变量；false 只查全局显式选项，true 允许从具名回退到全局并在显式值缺失时查询已声明的默认值。选项名称中的点号和连字符映射为下划线，结果须符合 ASCII 标识符 [A-Za-z_][A-Za-z0-9_]*；非法选项连同短名称整体忽略，其它合法短名称仍可查询。查询参数不裁剪、不转换、不拆命名空间，名称为 null 抛 ArgumentNullException，其它非法名称返回 false。CommandOptionDescriptor 和 CommandOptionAttribute 的 HasDefaultValue 保留默认值声明状态，无默认参数的构造保持 false，显式 null 也属于已声明；Describe 仅复制已声明默认值，DefaultValue 不合成类型零值。普通 GetValue/TryGetValue 等选项 API 使用原始选项名并允许已声明默认值回退，缺失时 GetValue 抛未找到异常、TryGetValue 返回 false；可选读取使用 TryGetValue 或带调用方默认值的 GetValue。内部选项字典与描述集合统一使用 OrdinalIgnoreCase。显式值与默认值独立保留，各层重名分别按枚举顺序取首项；null、空字符串、false 和 0 均终止回退。CmdletOptionCollection 使用同文件上下两个 partial 声明，IVariables 实现在文件下部，查询逻辑直接放在带命名空间的显式 TryGetValue 中，无命名空间重载转发该入口。首次有效查询惰性创建 OrdinalIgnoreCase 名称索引，之后直接字典查找；私有只读 VariableEntry 保存 Specified、显式值以及默认值的描述引用。名称映射建立后固定，不跟踪描述集合增删或替换；默认值仍从原描述实时读取。通过 Volatile.Read 与 LazyInitializer 安全发布索引，初始化后只读，不扩展描述集合的并发保证。不复制默认值、不展开模板，集合可直接注册到 TemplateEvaluator.Providers。测试入口为 [CommandLineVariablesTest](test/unit/Components/CommandLineVariablesTest.cs)，使用公开 CommandContext 创建集合。

## Profile 指令与读取

读取机制见 [实现文档](docs/profiles.zh-Hans.md#读取与导入)。ProfileReader 识别紧接注释符的 @name，名称与参数以空格或 Tab 分隔；Argument 去除两端空白，语义由具体指令解释。ProfileReader 的内部嵌套类 Session 固定注册表与选项快照、调度指令并管理活动链及文件通知；ProfileReader 仅解析单个来源。Directives 子命名空间中的 ImportDirective 将完整 Argument 作为单个文件路径，内部空格、Tab 和 | 不分隔文件，不解释或移除引号；导入多个文件使用多条指令。它负责路径、可选/严格缺失和深度选项，经上下文内部读取操作共享会话，不能调用 Profile.Load 重建根会话。未知指令可由回调接管。

ProfileOptions 提供 PreserveBlanks、只读 Directives 集合与 Loading/Loaded；集合提供 Processing/Processed 和指回所属 ProfileOptions 的只读 Options。集合仅由所有者构造，克隆时必须绑定到新所有者。ProfileDirectiveOptions 按只读 Name 对应指令，Behavior 使用 None/Strict/Ignore/Suppress。集合名称忽略大小写，拒绝 null 和重名项，缺省配置采用指令内置默认值。ProfileDirectiveOptions.Import 创建公开嵌套 ImportOptions，MaximumDepth=0 采用默认 64，正数指定上限，负数拒绝；根配置计一层。根读取复制集合并调用每个选项的虚拟 Clone，含可变引用成员的派生类型负责复制这些成员。

Loading/Loaded 均为 Action<ProfileContext>，覆盖根与导入；文件打开及循环、深度检查后触发 Loading，解析和递归导入成功、子文件合并后触发 Loaded。FilePath/Depth/Referer/Profile 只读；匿名路径为空字符串，根 Referer 为 null，前置 Profile 为 null，后置为解析结果，前后使用不同上下文。缺失或被拒绝文件不通知，回调异常终止加载并清理，不回滚已有合并。

Directives.Processing/Directives.Processed 均为 Action<ProfileDirectiveContext>，每条指令一组，成功处理该指令及其递归导入后完成。前置可改 Argument 或设 Handled=true 接管；后置修改不重执行。上下文提供 Name、Argument、Handled、Behavior、Options、Profile、Section、FilePath、LineNumber、Depth。Options 是独立副本，指令实现直接读取它；前置回调可调整本条指令的专用设置（例如导入的 MaximumDepth），不影响会话设置、其它指令或已固定的 Behavior，未显式配置时为普通选项。Ignore 不执行且不通知指令回调；Suppress 在指令回调前拒绝；未知指令 None 未接管时保留注释，Strict 未接管则失败。文件通知与指令通知按递归顺序嵌套，保存保留原始指令注释。Profile 不提供 Variables 或自动变量展开。

[ApplicationManifest](docs/application-manifest.zh-Hans.md) 通过 Directives = { ProfileDirectiveOptions.Import(ProfileDirectiveBehavior.Suppress) } 禁止导入，并转换为 FormatException。Load(Stream) 关闭输入流，Load(TextReader) 保持读取器打开；基于 FileStream 的输入提供路径。Writer 只固定 PreserveBlanks，不复制指令选项、不执行指令或回调。Save() 按来源写回自身及导入子树的修改，显式输出仅处理当前配置；声明及保存规则见 [文档](docs/profiles.zh-Hans.md#声明与保存)。不为测试新增生产入口。

Profile.Directives 为全局线程安全注册表，内部使用 SynchronizedDictionary，默认 Directives.ImportDirective.Instance；Add 拒绝空值和重名，不提供移除或替换，枚举使用快照。每次根加载在克隆选项前复制注册表，递归共享实例引用；后续注册只影响下次加载，执行指令不持锁。ProfileDirectiveBase 提供 Name/Process，实现不得保存调用状态。选项集合不注册实现，Writer 不依赖任何指令实现。

ProfileExtension.ToVariables 为 Profile、ProfileSection、ProfileEntry 提供 IVariables 实时视图。配置读取当前有效集合；章节包含子树并保留完整命名空间；条目仅提供自身，章节和条目视图不随原集合替换而改换对象。章节层级用点连接，章节名称内的点保留，每个点分段须为 ASCII 标识符；条目名称中的点和连字符改为下划线后验证标识符。非法来源不提供变量，查询参数不裁剪或归一化。null/empty 命名空间等价全局命名空间，大小写忽略；fallback=true 才按父命名空间逐级回退，不越出视图范围，值为 null 仍表示找到。仅查询到映射重名的变量时抛 ProfileException，不预先拒绝整个视图。适配器返回原始值，不求值、不缓存结果或复制字典，也不负责并发同步；模板通过显式注册视图求值，Profile 加载与保存仍保留原文。

## 本地搜索

Searcher 仅增强 System.IO.DirectoryInfo，详见 [机制文档](docs/searcher.zh-Hans.md)。Path 用于逻辑命名，Result 为实际目标，大小写按平台固定。搜索不穿过模式中的目录链接，显式起点可为链接；配置逻辑来源规则不变。不要将遍历提前移动到固定前缀，否则会绕过中间目录链接。

Searcher 统一通过 Search 扩展方法搜索；Searcher.Target.Files、Directories、Both 指定结果类型，默认 Both；Both = 0，调用方负责传入有效的 target，Search 不进行枚举值校验。

## XML 处理指令

XML 配置读取及 PI 契约见 [实现文档](docs/xml-configuration.zh-Hans.md)。XmlConfigurationReader 负责单流词法与配置映射，XmlConfigurationSession 管理注册表及选项快照、指令调度、活动导入链和依赖。静态 XmlStreamConfigurationProvider.Read(Stream) 与 Read(Stream, out instructions, filePath) 只解析当前流，不执行指令；文件和流提供程序执行指令并发布按导入位置深度优先展开的 Instructions，只读快照与本次配置字典一起发布。内部 ConfigurationData 承载指令；文件基类清空 Data 时指令视图也为空，不能另存一个会残留的指令列表。来源的 Options 只读，AddOptionFile/AddOptionStream 的配置委托可设置它。流来源 FilePath 仅作来源标识；null 推导 FileStream.Name，其它流为空，不能以显式标识充当导入基准。

XmlConfigurationInstruction 的 Name、Data、Path、FilePath、LineNumber、LinePosition 只读，构造仅供读取器内部使用。Path 是 XML 父元素的限定名称层级，不是 option 路径或命名集合映射键；根外为空，保留顺序及重复。Data 使用 XmlReader.Value，不额外裁剪或解码。PI、声明等跳过节点不更新配置空元素检测的 PreviousNodeType 状态；option 内实际贡献配置的指令标记为有效内容，不能额外生成空项。GetAttributes/TryGetAttributes 可选，复用 XML 属性词法、单次实体解码和空白规范化，OrdinalIgnoreCase 检索且拒绝大小写变体重名，必须消费全部数据。成功缓存只读字典，格式错误为 FormatException，Try 失败输出 null；不吞掉其它异常。属性解析不继承父元素命名空间或 DTD。

XmlConfiguration.Instructions 是线程安全的处理器注册表，元素为 XmlConfigurationInstructionProcessor，默认包含 Instructions.ImportInstructionProcessor.Instance。名称按 OrdinalIgnoreCase 比较，拒绝空项、重名，不允许移除或替换，枚举为快照；共享实例不得保存每次执行状态。来源 XmlConfigurationOptions.Instructions 配置行为及 Processing/Processed，Loading/Loaded 通知根文件和导入文件。每次根加载先复制注册表，再克隆来源选项；递归共享快照，重载重新取快照。指令上下文保留原始 Instruction，Data 可改并使属性解析缓存失效；Options 每条独立克隆，Behavior 在前置回调前固定，Handled 可接管。None 使用默认规则，Ignore 只保留原定义并跳过校验及指令回调，Suppress 在回调前拒绝，未知 Strict 指令未被接管则失败。文件回调在打开及循环/深度校验后开始，Loaded 在合并到引用方之前发生；Configuration 仅含当前文件已读值，不包含引用方配置。

Import 使用必需的 path 和默认 true 的 required；None 按 required 处理，Strict 忽略 required 并要求目标存在。required=false 只忽略打开目标时的 FileNotFoundException/DirectoryNotFoundException。只允许根前、根后或 option 的直接子级；根外导入全部，option 内仅选目标中同规范化路径的块，完全匹配且忽略大小写，不包含另行声明的子路径。未匹配成功返回空；未选选项的 PI 不执行、不收集、不跟随或监听引用，目标 XML 仍须格式良好。文件级递归导入传递筛选条件。每个文件独立字典，成功后按位置合并、后值覆盖；同文件普通 XML 声明重复键仍拒绝，处理器写入不算普通声明。

物理路径相对于实际声明文件目录，FileStream 的实际路径不受诊断标识覆盖；无物理来源的普通流仅可导入绝对路径。虚拟来源复用同一 IFileProvider 并规范化逻辑路径，不退回磁盘。循环只针对活动链，物理身份解析目录和文件链接，重复或菱形依赖重新读取。ImportOptions.MaximumDepth 默认为 64，必须为正，根文件计一层。XmlConfigurationProvider 的私有嵌套类 FileProvider 将有效依赖接入文件基类的重载通知；监听缺失可选文件、无匹配已读文件，刷新及释放订阅，失败沿用基类清空与 OnLoadException 规则。静态读取和流提供程序不关闭调用方流，导入流由会话关闭。Core 不提供 set 或 binding 业务语义；需要最终值的消费者在构建完成后结合 Instructions 和最终配置提取。
## 通信生命周期与派发

ChannelBase 以按需创建的共享完成任务协调一次关闭和释放，不创建内核事件；派生 DisposeAsync(bool) 在关闭结束后执行，不负责启动关闭。关闭异常不回滚状态，重复调用观察原结果；关闭后不得复用实例。IWorker 仅提供 StartAsync、StopAsync、PauseAsync、ResumeAsync；WorkerBase 和 IListener<T> 仅公开 IAsyncDisposable 释放契约，所有者使用 await using 或等待 DisposeAsync。StateChanged.ActionName 仍为 Start、Stop、Pause、Resume。WorkerBase 通过短锁原子协调操作接收与释放标记，扩展点及通知均在锁外执行；启动失败调用 OnStopAsync 清理部分初始化资源，停止失败保持 Stopping，成功收尾前不允许重启。停止开始后调用者取消仅取消等待，派生停止实现负责实际完成与期限。OnStopAsync 停止运行并释放全部自有资源，支持未启动、部分初始化及失败后重试；停止成功后可重新启动。DisposeAsync 永久关闭普通生命周期入口，复用 OnStopAsync 清理，不另设释放钩子。并发释放共享当前尝试，失败后可再次 DisposeAsync 重试，成功后幂等；IsDisposed 表示清理已成功，通知失败不改变清理结果。释放开始后新的 StartAsync、StopAsync、PauseAsync、ResumeAsync 均抛 ObjectDisposedException，已接收操作继续收尾；诊断属性和 ToString 可读。回归测试见 WorkerDisposalTest。

- ChannelBase 的关闭权和释放权各只取得一次，完成结果安全发布给并发及后续调用者；关闭前已取消的令牌阻止操作，开始后的取消只结束当前等待。Closing、Closed 各通知一次，通知或扩展点故障不能跳过剩余清理。派生实现不能在关闭流程使用字段前清空它们。
- ChannelBase 的生命周期回调可以请求重入操作，但不得同步等待包含自身的操作；通知在状态确定后发出，通知故障不能恢复已失效资源或覆盖原始故障。关闭与释放只通过可等待的异步入口执行，不引入同步阻塞桥接。
- WorkerBase 的 Enabled 仅控制是否允许启动；启动后修改仅影响下一次启动，不触发停止，也不影响暂停、恢复、停止或释放，回调中可直接修改该属性。相同的在途动作共享完成结果；停止等待当前动作结束后再检查状态，启动、暂停和恢复遇到其它在途动作直接返回，不排队执行。状态与 Enabled 在接收动作时检查；启动失败清理不完整初始化，尚未释放时停止失败可再次 StopAsync 收尾。生命周期扩展点和 StateChanged不得反向等待所属工作器的生命周期或释放操作；调用方负责避免循环依赖，由回调外的所有者在当前操作结束后协调后续动作。不同工作器之间可按所有权关系依次调用。暂停保留资源与内部状态，恢复继续使用；暂停或恢复失败时实现者负责撤销部分动作，基类恢复原稳定状态。CanPauseAndContinue 为 false 时拒绝暂停和恢复。测试见 WorkerCallbackTest。下游不叠加另一套工作器状态机，不根据是否附加调试器决定异常是否传播。

`start`、`stop`、`pause` 和 `resume` 命令等待对应的异步工作器操作，并传递命令取消标记。`--timeout` 仅限制等待，默认五秒、非正数取五秒、上限三十秒；超时抛出 TimeoutException，不取消工作器操作，不再输出完成结果，后续结果由工作器负责通知。命令等待退出后继续观察任务故障，不持有命令上下文。暂停与恢复命令忽略不适用于当前状态的请求。完成扩展点接收 CommandContext、IWorker 和 TimeSpan timeout，结果处理不再等待状态；恢复结果扩展点为 WorkerResumeCommand.OnResumed。测试见 WorkerCommandTest。

ListenerBase<T> 的 T 是处理器实参，不提供 Packetizer 或 IReceiver；传输解码由实际接收者负责。注入处理器不由监听器释放，无处理器时检查取消后返回成功。HandlerBase<T> 无参数入口传递 null，显式 Parameters 保留引用身份。两种 IPacketizer 接口均只提供 Pack 与 Unpack；Pack 不 Flush，Unpack 失败不消费、成功须推进。帧长度与解码资源释放属于具体传输层，由 Net 的 PacketizerBase<T> 提供 GetLength 与 Release，不扩充 Core 接口。回归入口为 ChannelLifecycleTest、WorkerLifecycleTest 和 ListenerDispatchTest。

[调度会话](src/Components/EventDispatcher.Session.cs) 按特性实例维护投递队列，在登记前拒绝空特性。内置 FeatureProvider 的快照已经按引用去重，调度器直接使用该数组。对其它提供者仍须在登记前去重并复制。会话锁保护准入、队列和前序依赖计数。投递在所属队列全部成为队首后才能执行。中间项退出时不推进后继，队首退出只推进本队列的新队首。

[单次投递](src/Components/EventDispatcher.Delivery.cs) 在原调用流中捕获全部条件，检查已完成的故障和否决，只将尚未完成的条件放入组合等待列表。单个未决条件或与首个未决任务共享同一实例的条件只等待一次。组合等待每次唤醒后按实际完成状态批量移除已许可的条件，不使用任务自定义的相等性。只有存在未决条件时才创建等待取消源。停止与调用方取消通过同一入口检查条件结果，保留已经发生的失败、独立取消和否决。释放时以 `Unregister` 解除调用方令牌登记，避免等待正在运行的回调。组合等待的取消直接参与 `Task.WhenAny`，使本次等待可从未结束的共享条件上移除。停止等待时直接读取已完成任务的异常。对尚未完成的任务，用 ConditionalWeakTable 按任务实例去重，跨投递只挂接一个故障观察器。弱键不延长任务寿命。后台投递、组合等待和迟到异常的观察器均不传递调用方的执行上下文。延期投递识别原始令牌和内部链接令牌的取消。管线替换执行令牌时，仅在执行器抛出携带该令牌的取消异常且原始令牌和执行令牌均已取消时还原调用方令牌。独立取消和管线超时仍报告故障。接收时响应调用方取消保留原始令牌。延期投递以注册表、事件名和序列化快照还原事件。停止等待已允许的投递退出，条件、管线、执行器和通道回调不得反向等待所属调度器或交换器停止或释放。

通信相关变更的验证应覆盖并发关闭／释放、重入、事件与扩展点抛错、独立取消等待、启动失败、停止重试及派生清理恰好一次。ChannelBase 的直接下游包括消息消费者、缓存订阅及 ZeroMQ／Redis 通道；IEventChannel 独立定义可重开的事件通道，FeatureProvider.Default 的 Providers 默认包含 Transaction.Features，并合并当前应用的 IFeatureProvider 服务；FeatureProvider 先按引用固定整个组合的来源快照，再捕获并去重特性，不依赖 Core 服务扫描；运行时条件组合 IFeature 与 Common.IPredication，TransactionContext 在首次捕获时用 Feature.Defer 创建根事务唯一的条件特性，所有子事务共享该引用。首次捕获与根事务发布结果同步，延续上下文在决议后首次捕获时直接取得已知结果。根事务在会话终结后、执行事务通知前发布条件结果；EventDispatcher 传入事件上下文及其 Parameters，每次调度每项条件只求值一次，求值使用 CancellationToken.None，事件取消仅作用于结果等待，false 放弃事件而非跳过特性，未知运行时特性明确报错；EventDispatcher 接受单个 IFeatureProvider，默认使用 FeatureProvider.Default，显式指定时由该提供者负责全部来源；EventExchanger 内部固定投递执行器，EventDispatcher.Pipeline 仅停止时可设置，启动时固定会话管线，环境允许后才进入策略；管线在多次调用及启停间复用，由装配方管理资源；WorkerBase 包括事件交换器、事件调度器、消息守护器、诊断工作器、ZeroMQ、OPC 和 Hangfire 服务；ListenerBase 包括 MQTT 服务。修改 HandlerBase 时在全仓搜索派生类型和参数访问，核对允许 null 的调用链。先阅读下游就近约定，验证实际受影响项目，不为测试扩大生产可见性。

## 数据服务写入事件过滤器

DataServiceBase<TModel>.EventFilterBase 是公开抽象嵌套类，放在 DataServiceBase.EventFilter.cs；服务须显式挂载，构造函数以 params DataAccessMethod[] methods 指定五类写入操作；空数组抛出 ArgumentException，null 数组抛出 ArgumentNullException，非写入操作抛出 ArgumentOutOfRangeException，参数名均为 methods。校验后复制并去重到私有只读 HashSet，按访问操作种类匹配，不按 DataServiceMethod 的方法名称匹配。未启用操作完全跳过，读取操作不能启用。过滤器无每次操作的共享可变状态。

OnFilteringAsync 仅对启用操作准备数据：更新/删除调用可重写的 PrepareReturning 请求当前上下文的 Newer/Older 简单字段；批量新增/增改物化字典，导入物化模型，不修改调用方 Returning 或 Parameters。OnFilteredAsync 只处理正影响行数；更新/删除还要求当前返回行，完整主键的确定非空等值条件选择单条，其它条件选择集合。集合回调保留 IEnumerable<IDataDictionary<TModel>> 契约，不依赖数组长度或运行时类型。前四类提供两种 OnInserted/Updated/Deleted/UpsertedAsync 回调，导入仅集合；默认回调为空，业务派生类通过原事件注册表发布，不直接调用描述器 HandleAsync 绕过过滤和交换。取消、回调异常与异步完成由调用链观察。公开用法见 docs/data-service-events.zh-Hans.md，通用回归入口为 test/unit/Data/DataServiceEventFilterTest.cs。

## 数据字典序列化

DataDictionaryConverterFactory 根据声明或实现的 IDataDictionary<T> 契约选择泛型转换器，将 JSON 对象还原为 IDataDictionary<T>；非泛型 IDataDictionary 保持原有转换器。两者均保持字段缺失与显式 null 的区别，不为缺失字段创建模型默认值。事件实参采用 IDataDictionary<T> 时，Events.Marshaler.Unmarshal 及事务延期快照使用同一转换规则。回归入口为 test/unit/Serialization/DataDictionarySerializationTest.cs。

## 事件注册表扩展

EventRegistryBase 接受已有注册表时，共享根注册表的 Name、Events 和 Filters；事件描述器存入根集合后以声明它的注册表作为资源定位来源，重复登记同一实例不改变来源；Title 与 Description 在读取时按 CurrentUICulture 查找 {Name}.Title（回退 {Name}）和 {Name}.Description，非 null 显式值覆盖资源。RaiseAsync 委托根注册表执行上下文创建、过滤器、处理器和交换流程。多层扩展直接归一到根注册表。领域扩展不重复加入应用模块集合；消费者和远程接收仍从所属模块的根注册表查找事件。事件集合在启动期装配，不新增并发写入保证。扩展实例上的上下文和过滤方法重写不参与根注册表的发布流程。回归入口为 test/unit/Components/EventRegistryExtensionTest.cs。

两个构造函数均在事件和过滤器集合就绪后执行自动发现：读取具体注册表类型的公开实例非索引属性元数据，从属性声明类型（含继承成员）中读取声明类型可赋值给 EventDescriptor 的 public static readonly 字段（含泛型描述器及其派生类），通过 Event(...) 统一登记；不调用实例属性 getter、不读取事件组的静态属性、不扫描未暴露的嵌套类型。按注册表类型缓存字段元数据，每个实例仍向自己的集合登记。空描述符沿用 ArgumentNullException；同一实例重复登记忽略，不同实例的同名声明（不区分大小写）仍由集合抛出 ArgumentException，保持原有描述符和处理器。按名称创建描述符的重载也经过相同入口，因此再次创建同名描述符仍为冲突。回归入口为 test/unit/Components/EventRegistryDiscoveryTest.cs。

## 事件参数签名与处理器选择

EventDescriptor<TArgument> 继承 EventDescriptor，构造时固定声明 typeof(TArgument)，支持 IPredication<TArgument> 首参数构造；类型化 HandleAsync 直接转发基类泛型入口，不独立实现断言或处理器循环。Event<TArgument> 返回泛型描述器。EventDescriptor 在构造时复制允许的封闭参数类型，缓存 TypeAlias 签名并拒绝重复类型或签名。HandlerCollection 在 Add 时为每个声明类型绑定 IHandler<T> 委托：精确匹配优先，其次唯一最具体可赋值契约，歧义立即报错。集合按实例引用去重，锁只保护集合操作和委托快照，不在锁内执行处理器。派发调用泛型契约，不经过 HandlerBase 的对象转换入口。

RaiseAsync 以 typeof(TArgument) 选择声明；EventContext 持有描述器与类型，GetArgumentValue 由泛型上下文重写，支持非泛型派生上下文。远程接收和延期快照通过缓存的泛型桥接调用根注册表的 GetContext<TArgument>，保留覆盖点及过滤顺序。Marshaler 的 Signature 只在当前描述器允许列表中解析；消息主题、事件查询和订阅仍以名称为键。EventBinder 以描述器、目标实例及成员保存独立绑定；EventLocatorBase 实现需提供声明类型。回归入口为 GenericEventDescriptorTest、EventSignaturesTest、EventDispatcherTest、TransactionEventDispatchTest、Plugins 的 EventSignaturePluginTest 和 ZeroMQ 的 ZeroQueueEventChannelTest。

EventExchanger.Filtering 使用现有 EventFiltering，在运行状态及通道数量检查之后、DispatchAsync 之前执行；不改动本地注册表分发或接收路径。配置只表达远程范围，不根据通道或 Handler 数量推断数据服务发布需求。过滤规则启动前装配，禁止并发修改；空规则和无匹配默认放行，白名单末尾需显式排除全部。EventPublicationTest 覆盖无通道、白名单拒绝、默认放行及本地接收独立性。

## 标识契约

Identifier 的公开协议见 [标识](docs/identifiers.zh-Hans.md)。解析使用 ReadOnlySpan<char>、私有状态枚举与 ref struct 上下文，由静态 Do…(ref context) 方法处理类别、冒号后的键类型、键值、Code、展示字段和扩展属性；类型表达式复用 TypeAlias。普通词素直接读取输入切片，仅转义词素使用栈缓冲或池化数组解码；键类型声明使用最多七项的内联缓冲，键值逐项转换，不建立临时文本集合。Formatting.Register 的默认分隔符为短横线，完整格式仍使用逗号。解析入口必须验证终止状态，string/span、泛型、JSON 与 TypeConverter 共用解析核心。转换器集中在 `Components/Identifier.Converter.cs`，不另建业务登记目录。

Code 是独立的业务编号，非泛型字段只读、泛型属性支持 init，不从 Value 或 Alias 推导，不与 Properties 同名项同步；构造、泛型和接口桥接保持 Code。公开文本使用 `Name:<keyTypes>values#Code?Label|Alias(Description){properties}`，描述括号必须闭合，元数据按固定顺序省略。相等与哈希只包含类别和类型化键，Name 忽略大小写，字符串键区分大小写。Name 类别验证拒绝空标识；零键值是否合法由业务判断。单键泛型解析按可赋值关系接受实际键类型，不进行数值换型；复合键分量类型保持匹配。泛型接口不要求键实现 IEquatable<T>，桥接保持 setter 与元数据；只读对象拒绝赋值。不得为了迁移同一调用方而猜测类别、丢弃键类型或以静默 setter 接受错误身份。

Identifier 构造函数提供三组元数据入口：label、description、properties；(code, alias)、label、description、properties；(code, alias, label)、description、properties。extra 元组紧跟键值，未提供的字段使用 null，末尾参数均可省略；非泛型和各泛型版本遵循相同规则，复合键支持分量及元组形式。TryGetValue 负责完整键及按零基序号的分量读取，Validate 负责类别和业务条件判断；With 按原键分量类型转换并返回新标识，保留其他分量与元数据、共享 Properties。空标识不能使用 With，模型应自行初始化已知类别及键值。泛型标识的 Value、Code、Label、Alias、Description、Properties 支持 init 与原生 with；类别由构造函数确定，Value 使用完整类型化键。初始化外部 Properties 字典时复制一次，其他属性初始化及结构复制共享内部字典，保持元数据与序列化协议。

泛型 Identifier 按分量数放在 Components/Identifier`1.cs 至 Identifier`7.cs；泛型参数只描述键类型。IIdentifiable 的二至七参数接口继承完整元组键接口并默认双向桥接，再由单参数接口桥接非泛型接口。安全类别使用 Users.Identifiers.User、Roles.Identifiers.Role 和 Privilege.IdentifierName 常量；Claims 用户回填固定用户类别，其他模型从已有 Identifier.Name 读取类别，不从 CLR 类型推导名称。

## 身份认证

Passworder.VerifyAsync(identifier, password) 校验指定用户并返回 bool；AuthenticateAsync(namespace, identity, password) 一次查询读取真实用户键、启用状态和密码摘要，成功返回真实标识，密码不匹配返回空标识。账号不存在或禁用保留对应 AuthenticationException 原因码。IAuthenticator 与泛型接口通过 AuthenticateAsync 返回认证票证，IssueAsync(ticket, ...) 签发 ClaimsIdentity；Authentication.AuthenticateAsync 继续负责尝试控制之外的流程编排、质询及凭证注册。IdentityAuthenticatorBase 保留尝试检查、成功清理及失败登记顺序。密码摘要只保存在实现内部。
