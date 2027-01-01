---
name: zongsoft-data
description: 开发、重构、测试或审查 Zongsoft.Data ORM 数据引擎及其数据库驱动，并创建、编辑或校验 `.mapping` XML 数据映射文件。当 Codex 需要处理数据模式(Schema)的解析与表达式、驱动扩展点、语句构建/绑定/插槽、数据连接与连接故障保护、数据导入、驱动单元测试及 Podman 数据库测试环境，或依据 `Zongsoft.Data.xsd` 建模实体和命令时使用。
---

# Zongsoft.Data 数据引擎

开始工作前先阅读 [AGENTS.md](AGENTS.md)；涉及数据库驱动时再阅读 [drivers/AGENTS.md](drivers/AGENTS.md)。本技能保存数据引擎中需要跨文件理解的契约和已确认实现事实，README 负责用户用法。

## 基本原则

- 先判断问题属于数据引擎通用能力还是特定数据库行为。不要为了单一驱动的小需求轻易扩充 `IDataDriver` 等通用接口。
- 优先通过已有的专用扩展点解决驱动差异；只有多个驱动共享相同语义时才考虑提升到公共抽象。
- 修改文本文件时保持 CRLF 换行，修改代码和 XML 时使用 Tab 缩进。
- 保留工作区中与当前任务无关的用户修改，不要重置或覆盖脏工作树。

## 插件、容器与首次数据访问

- [DataAccessorProvider](src/DataAccessorProvider.cs) 由宿主服务容器按单例装配，沿用基类服务契约。优先使用逻辑名称对应的模块容器注入。显式映射优先，其次按访问器名查找，缺名时取所属集合的默认映射。默认连接回退不改变模块名。
- `DataAccessorProvider.TryGetAccessor` 只选择精确名称及其 `#` 分组，独立访问器通过 `Create` 创建并由调用者释放。缓存按名称与映射实例引用保留当前连接设置、模块服务和过滤器对应的访问器。环境事务只登记一个会话，复用时核对来源实例、驱动和访问模式。
- 命名命令通过 `IDataExecuteOptions.Strict` 启用严格绑定，默认关闭。选项构建器将 `Strict` 复制到执行选项，`Parameters` 只保存自定义参数。严格模式下，执行上下文保留参数对象供绑定与输出回填使用。未提供输入时使用声明的默认值，显式空值以数据库空值绑定，严格绑定拒绝声明不可空的空输入。
- 命令的逻辑参数名和物理参数名分别按忽略大小写的规则匹配。`ExecutionStatement.GetParameterName` 从构建器预置参数之后的声明起点解析 `?` 对应的物理参数名。预置参数不接受未声明的输入。非集合输入在绑定时保留需要回填的参数对象，避免执行后再次枚举一次性序列。参数枚举和释放抛出同一异常实例时保留一次。
- SQL Server、PostgreSQL、SQLite 和 DuckDB 按需使用 [DataUtility.ConvertValue](../Zongsoft.Core/src/Data/DataUtility.cs) 转换参数或导入值。驱动用 `value is null or DBNull` 识别空值，并按提供程序要求写入。方言特有的精度、时区和时长规则保留在驱动中。
- [DataEnvironment.Registration](src/DataEnvironment.cs) 在最终容器中注册同一份 Mapping.LoaderCollection 和 IServiceProvider<Mapping>，文件加载器读取宿主 ApplicationPath。独立 [MetadataFileLoader](src/Metadata/Profiles/MetadataFileLoader.cs) 默认递归搜索 AppContext.BaseDirectory。schema.name 指定映射，container.name 指定命名空间。首次完整装配之前不解析跨来源的关联。
- 驱动清单分别注册数据驱动与连接设置驱动；两者之一缺失都会影响首次查询。README 的[真实插件用例](README.zh-Hans.md#plugin-quickstart)以 Discussions 模块说明公共接口与数据服务的消费方式，不代表全新部署已经通过集成验证。
- 手工调试部署要核对最终 SDK/原生依赖。SQLitePCLRaw.bundle_e_sqlite3 使用 SQLite 包，项目和部署清单统一指定该包，检查输出中每个架构只有一个 e_sqlite3 来源。Windows x64 SQLite 在插件内仅保留嵌套 runtimes 时可能找不到 e_sqlite3，隔离验证采用匹配架构原生 DLL 与托管包装器同目录。不要把构建输出复制成功作为原生库可加载的证明。

## 数据对象与探查器

`src/DataExplorer.cs` 在访问器 Mapping 内区分实体与命名命令。枚举不连接数据库或探查结果，按名称获取命令时保留映射声明，只补充首个结果集。表和视图不扫描业务库。保留 IDataSource.GetSchemaAsync 的原生模式用途。

MetadataFileResolver 在当前实体的成员读取完成后校验每个 key/member，必须匹配本定义的单值属性。无效时抛 MetadataFileException，附文件、实体、序号和成员名。分文件定义分别校验后再合并，不能借助其它文件补齐。按 XML 顺序调用 IDataEntity.SetKey，编程式 SetKey 仍忽略无效成员。实体和模型单值属性的 IsPrimaryKey 均只读。模型通过 ModelAttribute.Key 或 ModelDescriptor.Key 声明有序主键。服务模型按实体映射的主键顺序投影，缺少任一成员时不提供主键。核对复合键时使用与属性声明顺序不同的键，验证位置绑定、替换和清除。DataExplorer 与 DataSourceSelector 共用默认驱动及脚本匹配规则，按全部配置源选定驱动后再查探查器，不能跳到其他驱动。Probers 在首次访问时捕获驱动能力，命令探查不创建执行会话、不消耗权重。匿名脚本不参与命名查询或枚举。

每个已配置驱动对应一个探查器。驱动可通过 Features 注册 IProberFeature，缺少该特性时只保留参数声明和变化性，结果未知。原生元数据请求通过 DataConnectorManager 取得独立连接，按读取器、命令、连接顺序释放。禁止扫描或改写脚本、执行脚本取样或调用待描述的存储过程。未知结果返回 null，明确无表格结果返回空集。严格绑定与普通绑定将 Length、Precision、Scale、Nullable 复制到 ParameterExpression，克隆时保留这些值。DataDriverBase 根据表达式初始化 DbParameter，精度和标度的零值以及 Nullable 的 false 均有效。映射加载器和 Zongsoft.Data.xsd 同步维护可空的精度、标度和可空性。

字段参数优先采用目标字段的声明，缺少字段标记时使用简单模式成员。实体的精度和标度均为零时不设置两者，精度非零时保留零标度。只把命令参数的正长度写入 Size，防止实体的默认长度截断输入。已声明类型优先于实参，只有未指定和普通 DataType.Object 可按新值反复推断。克隆保留声明、推断状态和 IsChanged。未赋值的字段由 StatementBinder 读取，显式空值视为已赋值。

DataReaderExtension.GetFieldsAsync 按顺序转换当前结果集，不移动或关闭读取器。DataSession 在构造时从 Source.Features 获取 Func<DbColumn, Field>，创建读取器和借用读取器时传入该委托。显式转换方法优先，转换返回 null 时调用 ToField()。通过 GetColumnSchemaAsync 读取提供程序元数据，不支持时回退到列名、CLR 类型与可用的原生类型名。运行时字段不回写映射或 Procedure。

原生探查通过 ResolveParameters 校验驱动返回的占位符后按顺序匹配声明，逻辑名忽略大小写。显式声明优先，Object 可补探查类型，只有类型相容时才补齐缺省的 Length、Precision、Scale、Nullable。保留 0、false、显式 null 及未设置默认值的区别。命名命令必须使用原映射直接绑定，不得依赖探查补出的别名。验证普通与严格绑定时，从 ProbeAsync、Script 一直检查到实际命令的参数名、顺序和值。

- SQLite 通过 sqlite3_set_authorizer 限制预编译并在 finally 解除回调。用 sqlite3_complete 核对单条语句后的注释，拒绝含额外分号的尾部。对照 SQLiteExpressionVisitor 检查声明类型、长度、精度和标度。SQLiteProberFeature 共用声明类型映射，运行时对无法区分宽度的 TINYINT 及被标记为 BLOB 的表达式返回 Object。
- DuckDB 通过 DuckDBPreparedStatementType 区分查询与状态信息。明确无表格结果时返回空集合，写入的单列 BIGINT、未知语句类型和 DuckDBType.Invalid 返回未知，不能按 Count 或 Success 等列名判断。读取 DECIMAL 后释放逻辑类型句柄。
- PostgreSQL 将完整声明交给 Npgsql，通过 SchemaOnly 获取字段。脚本、过程和会话读取器共享原生类型映射，保留数组信息。探查与执行统一通过 PostgreSqlSetter 设置参数，二次赋值保留原生数组类型，避免将数组转换成标量。
- SQL Server 区分参数推断异常和首个结果集不确定的错误。按 system_type_id 解释长度，忽略 text、ntext、image 的指针长度。
- TDengine 的只读文本命令按占位符顺序绑定查询参数。Influx 按原始大小写构造参数字典。ClickHouse 由调用方声明类型和约束。MySQL 在构建文本命令时检查声明，拒绝混用命名参数和裸问号。四个驱动均不注册 IProberFeature，实际查询的字段在 OnFetchingAsync 读取。

验证 DataExplorerTest、ExecutionParameterTest、ParameterExpressionTest、DataMutationResultTest 及驱动的 ProberTest、ParameterBindingTest。SQLite 与 DuckDB 使用本地预编译，测试探查和显式执行分开。SQL Server 和 PostgreSQL 真实服务测试遵循驱动测试规则。

## 数据模式(Schema)

访问器持有绑定当前映射的 SchemaParser。上下文构造和执行前均按引用核对已解析模式的根实体，允许分组查询省略模式。实体成员标记和模型填充器按实体引用弱缓存，校验器按每次操作上下文匹配。

数据模式是数据引擎的核心 DSL：数据访问方法的 `schema` 文本参数描述要读取或写入的字段形状，引擎解析后生成 SQL。重构 Schema 子系统前先通读本节。

### 架构分层

Schema 代码分两层，改动前先确认所属层：

- **核心库**（`Zongsoft.Core/src/Data/`）——接口、模式树与通用解析器：
  - `ISchema`：解析后的模式对象（`Name`、`Text`、`ModelType`、`IsEmpty`、`IsReadOnly`，方法 `Clear/Contains/Find/Include/Exclude`）。
  - `ISchema<TMember>`：泛型成员版本，新增 `Members` 集合。
  - `Schema<TMember>`：唯一的模式树通用实现，负责深层路径查找、增删合并和空父节点裁剪。
  - `ISchemaParser` / `ISchemaParser<TEntry>`：解析器接口，`Parse(name, expression, modelType)`。
  - `SchemaParserBase<TMember>`：文本 → 成员树的状态机解析器（词法/语法分析），通过子类重写的 `Resolve(SchemaEntryToken)` 把元素名解析为成员；`ShouldExpand(TMember)` 决定终止成员是否自动展开默认子成员；`Parse(expression, data, members)` 是受保护入口，`TryParse` 用于容错场景。
  - `ISchemaMember` / `SchemaMemberBase`：只读成员契约及基类；`Property` 为空时 `Ignored` 为真，表示模型投影成员不参与数据库持久化。
  - `SchemaMemberCollection<T>`：以成员名（不区分大小写）为键的集合。
- **引擎库**（`Zongsoft.Data/src/`）——实现与元数据绑定：
  - `SchemaParser`：`SchemaParserBase<SchemaMember>` 的实现；先解析实体属性元数据，显式名称未映射时查找模型上的同名公共实例属性或字段，并通过受保护的 `OnUnrecognized` 虚方法提供低频扩展；仅对映射导航属性重写 `ShouldExpand` 返回真。
  - `Schema`：绑定 `IDataEntity` 的 `Schema<SchemaMember>` 特化实现。
  - `SchemaMember`：映射成员持有 `Token` 和 `Ancestors`；计算成员只持有模型字段或属性，其 `Property` 为空且 `Ignored` 为真。

### 解析流程

1. `DataAccessorBase` 的每个数据访问方法（`SelectAsync/InsertAsync/UpdateAsync/UpsertAsync/DeleteAsync`）在创建上下文时调用 `this.Schema.Parse(name, schemaText, modelType)` 把文本解析为 `ISchema`；空文本默认解析为 `"*"`（`SchemaParser.Parse` 中处理）。
2. `SchemaParser.Parse` 从解析器绑定的 `this.Mapping.Entities[name]` 取实体，用 `new SchemaData(entity, modelType)` 作为回调数据，调用 `SchemaParserBase.Parse`。
3. `Resolve(token)` 先按元素名在实体元数据中查找属性：
   - 父级为导航属性时切换到外部实体（`complex.Foreign`），并沿 `ForeignProperty` 链继续切换（导航跳板）。
   - 目标类型（`ModelType`）非标量时用 `entity.GetTokens(modelType)`（按模型成员裁剪）查找；标量类型时按 `entity.Properties` 查找。
   - 支持继承实体：沿 `GetBaseEntity()` 逐级向上查找，`*` 会展开所有继承层的简单属性。
   - 显式名称未找到映射时，基类调用 `OnUnrecognized`；派生解析器不处理则默认从当前模型类型查找同名公共实例属性或字段，找到后作为忽略持久化的计算成员，仍未找到才抛出 `DataArgumentException`。
   - `*` 只展开映射中的简单属性，不自动加入模型计算成员。
   - 映射成员始终优先于同名模型成员。
4. 解析结果写入 `SchemaMemberCollection<SchemaMember>`；已存在同名的成员会复用并追加子成员（`Include` 语义），排除用 `Exclude` 移除。
5. 语句构建器消费 `context.Schema.Members`：
   - `SelectStatementBuilder`：为映射简单成员生成 `SELECT` 字段，复杂成员生成 `JOIN`（`?`/`!`）或独立子查询（`*`，经 `statement.Slaves` 惰性加载，`DataSelectExecutor.PopulateSlavesAsync` 填充）；忽略成员不生成数据库字段，计算属性所需的映射字段必须在 schema 中显式声明。
   - 普通查询的一对一导航在投影中补齐外表主键，用于区分空关联与其他所选字段均为 null 的实体；补键只修改语句，不修改可复用的 Schema。分组查询仅投影分组键、聚合项和显式导航字段，不自动补导航主键，也不扩充分组键。导航对象根据所投影字段的非空值组装；调用方需要在聚合结果中区分存在但业务字段均为 null 的关联时，应显式选择可由分组确定的关联键。独立的一对多子查询仍遵守普通查询的补键规则。
   - `InsertStatementBuilder` / `UpdateStatementBuilder` / `UpsertStatementBuilder`：按模式决定写入成员与级联子表（一对多子记录按 UPSERT 语义），跳过忽略成员。
   - `DeleteStatementBuilder`：按模式生成级联删除子表语句，跳过忽略成员。
   - 模式成员的正数 `Limit` 和 `Sortings` 应用到对应子查询；`Limit <= 0` 表示不限。

### 表达式语法要点

语法（详见 `README.zh-Hans.md` 的「数据模式」章节）：

```text
schema ::= { * | ! | exclusion | inclusion } [,...n]
path ::= identifier {"." identifier}
exclusion ::= "!" path
inclusion ::= path [limit] [sorting] ["{" schema "}"] | path ".*"
limit ::= ":"(number | "*")
sorting ::= "(" { ["~"|"-"|"+"]identifier } [,...n] ")"
```

要点与已知行为：

- `*` 只展开简单属性（不含导航属性）；`!` 单独使用时清除当前层级全部成员，`!名称` 或 `!导航.成员` 移除指定成员。连续的 `!*` 以及 `!路径.*` 均为非法语法。
- 点路径与花括号生成同一成员树并可混用，例如 `Department.Manager{Name}`；句点两侧允许空白，首尾点、连续点、`Path.*.Name` 和 `Path.!Name` 非法。斜杠只用于 `ISchema` 对象的路径 API，不属于文本 DSL。
- 映射导航属性作为终止成员时自动展开其简单属性，因此 `Department`、`Department.*`、`Department{*}` 等价；解析结果不保留点路径、花括号或通配符来源。
- `!Navigation` 与 `Navigation{!}` 都移除整个导航；命名排除会逐段解析并验证，未知的根段、中间段或末段均抛出 `DataArgumentException`，合法但尚未包含的路径不修改成员树。
- 限量：冒号后只接受无符号数字或 `*`；正数表示一对多成员最多加载的记录数，`0`、`*` 以及对象模型中的任何负值均表示不限。
- 排序：`~` 或 `-` 前缀表示倒序，`+` 或无前缀表示正序；`+Name` 与 `Name` 完全等价。每一项均可指定前缀，同名排序以最后一次声明的方向和位置为准；规范化输出使用 `~` 表示倒序并省略正序的 `+`。
- 限量或排序会终止点路径；终止导航仍自动展开简单属性，但修饰符之后继续写句点属于非法语法。
- 空白：标识符内部不允许空白；成员之间、`*` 之后、标识符与 `{`/`(`/`:`/`,`/`}` 之间允许空白；冒号之后与排序字段内部不允许空白（排序字段之间的逗号后允许空白）。
- 标识符不能以数字开头；成员名不区分大小写。
- 解析错误统一抛出 `DataArgumentException`（消息前缀 `SyntaxError:`/`ParsingError:`）。
- 映射元数据和模型反射查找位于 `SchemaParser`；`SchemaParserBase` 只在普通解析未命中时调用与元数据无关的 `OnUnrecognized` 回调。
- 为兼容现有 HTTP Schema，连续逗号产生的空段及首尾逗号继续被容忍。

### 重构注意事项

- 保持「`SchemaParserBase`（通用文本解析）→ `SchemaParser`（元数据解析）→ 语句构建器（SQL 生成）」的分层，不要把元数据逻辑下沉到基类。
- 状态机位于 `SchemaParserBase.StateContext`（包括普通成员、点路径、排除、限量与排序状态），重构词法或语法时先跑 `Zongsoft.Core/test/unit/Data/SchemaTest.cs` 中的回归用例。
- `complexProperty` 的 `immutable` 在 XSD 和加载器中均缺省为 `false`。`command` 的 `mutability` 在 XSD 中可省略。省略时加载器使用 `Delete|Insert|Update`，只读命令须声明 `none`。
- 通配符只展开映射中的简单属性，不自动枚举模型计算成员，也不要在解析后的 Schema 中保留 `*` 来源。
- `Schema.Text` 保留原始表达式，`Schema.ToString()` 输出当前成员树的规范化花括号文本；空的映射导航输出 `{}` 以避免再次解析时被当作裸导航自动展开。
- `SchemaMember.Ignored` 是唯一的持久化判别属性，由 `Property == null` 推导；不要再引入与它重叠的成员种类枚举。
- 派生解析器的 `OnUnrecognized` 只负责返回特殊绑定的模型字段或属性，不应直接生成 SQL；派生类不处理时由默认反射逻辑继续查找。
- 模式解析属于高频路径（每次数据访问都解析），缓存或编译模式时应评估 `SchemaParserBase` 的状态机分配。

## 删除引用检查

- DeleteStatementBuilder 按显式 Schema 准备级联删除，并在两种多表能力分支之前检查整个导航树的 immutable；完整构建后输出一个 StatementGroup，组内保留原语句顺序。DeleteStatement 在构造时注册共享组合，依次应用 StatementExecutionFeature.Mutability.Delete 和私有嵌套 RestrictionFeature，由通用 DataExecutorUtility 驱动；DataProvider 不判断删除类型。
- DeleteStatement.RestrictionFeature 在每个执行单元中按 context.Accessor.Mapping.Entities 建立一次临时反向索引，检查声明该特性的每个 DeleteStatement.Tables 中的目标（包括从属语句）。检查复用该删除语句的 From、Where、参数和插槽，并按关联 links 与两端 constraints 生成 EXISTS 查询；使用映射的实际表名、字段名及复合关联键。不得退化为逐主键调用公开 ExistsAsync，也不应用引用实体的数据服务筛选或校验器。
- 检查使用当前删除的写入会话和事务，关联各端须可由该数据源查询。所有检查先于第一条删除，待级联删除的引用记录仍会阻止目标删除；Schema、SuppressValidator 和导航 immutable 不关闭 Restricts。命名 SQL、Import 或数据库外部写入不由该检查拦截。
- 引用存在时抛出 DataConstraintException(ForeignKey)，Principal 为待删表，Foreigner 为引用表，直接锚点字段使用物理列名，多级锚点保留属性路径，Name 为引用实体限定名加导航名。批量检查不承诺返回单条冲突键值。数据库执行失败沿用驱动错误传播及会话回滚；外层事务的终结由其调用者负责。
- 不为此提高隔离级别、加锁或增加新增/更新/导入的引用存在性检查。数据库外键及事务负责并发一致性和原子性；Restricts 用于复用应用层删除规则。

## 驱动与语句扩展点

`IDataDriver` 当前公开 `Binder`、`Builder` 和 `Slotter`：

- 使用 `IStatementBuilder.BuildAsync` 按序准备数据库方言语句，在原字段/条件验证点等待，保持前后局部操作次序。CreateStatement、表达式组装与 SQL 文本输出是纯本地同步操作；不要提前枚举全部字段进行验证。
- `IBatchStatement` 表示写入语句的分批能力，声明按行排列的字段和值，以及 `BatchSize`、`ParameterLimit` 约束。`InsertStatement` 和 `UpsertStatement` 实现此接口，各方言的新增、增改构建器通过 `CreateStatement` 设置约束。执行器和按行参数绑定仅依赖这一能力接口；驱动和通用语句构建器不承担分批策略。级联增改复用当前增改构建器；更新构建器通过 `CreateUpsertStatementBuilder` 提供对应方言的级联增改构建器。
- 使用 `IStatementBinder` 在命令参数创建完成后绑定数据。`StatementExtension.BindAsync(...)` 根据当前数据访问上下文取得 `context.Source.Driver.Binder`，没有驱动绑定器时回退到 `StatementBinder.Default`。
- 需要在通用绑定完成后整理命令时，继承 `StatementBinder` 并重写绑定完成回调；不要把单一驱动的命令整理需求加入 `IDataDriver`。
- TDengine DELETE 会由表达式访问器把条件参数安全内联到 SQL，但参数对象仍会由通用命令创建过程生成。`TDengineStatementBinder` 必须等参数绑定完成后再清除这些已不被 SQL 引用的参数；不要在命令创建或绑定之前清空参数。
- 保持 `IStatementSlotEvaluator` 只负责评估单个 `StatementSlot`。`StatementSlotter` 是静态协调类，它通过 `context.Source.Driver.Slotter` 获取当前评估器并替换命令文本中的插槽。

在 `DataDriverBase` 中通过 `CreateBinder()`、`CreateSlotter()`、`CreateVisitor()` 和 `CreateImporter()` 提供驱动实现。除非需求确实具有通用语义，否则优先重写这些工厂或对应实现类。

## 命令拦截

- `Zongsoft.Data.plugin` 将 `/Workbench/Data/Interceptors` 映射到 `DataEnvironment.Interceptors`。每次命令执行时，按全局、访问器的顺序合并快照，同一实例仅进入一次。后续增删不改变本次命令的回调顺序。无登记时跳过上下文创建、计时与列信息读取。
- 内置执行器使用 `DataSession.BuildCommand` 并在成功和失败路径统一等待 `ReleaseReaderAsync`。绑定完成后进入 `OnExecutingAsync`。仅在该阶段允许通过 `OnReady` 登记回调。连接与事务就绪后按登记顺序同步调用这些回调，再执行提供程序命令。外部执行器通过 `DataSession.Build` 创建的命令在执行返回或读取器关闭时结束拦截。记录异步读行、切换结果集、读取字段及获取架构时的首个错误。切换成功时重置当前结果集的读尽状态，累计行数保持不变。
- `DataSession.Interception.cs` 按成功进入的前缀逆序终结。前置失败停止进入，读取或回填失败走 `OnErrorAsync`。逆序通知等待全部处理器，保留原始故障与各通知故障。成功终结通知失败时不重复通知错误。错误回调使用不可取消的令牌。
- 查询由执行器识别业务结果集。越过分页计数后、首行之前调用 `FetchAsync`。流式查询在释放读取器时通知读取结束。写命令只交付首个结果集，退出 Reading 后调用 `FetchedAsync`，再重新进入 Reading 排空剩余结果，回调中的查询可能已触发缓冲。存在拦截器时，缓冲前按结果集保存原生列架构。释放读取器和回填输出参数后通知命令终结。统计只围绕提供程序执行、读取、切换与关闭计时，缓冲回放不重复计时。不要为统计额外拉取一行。
- 回归覆盖 `DataEngineTest.Interception.cs`、`DataConnectorLifecycleTest.cs` 与 SQLite 内存库的 `InterceptionTest.cs`，同时检查延迟枚举、取消、回填、并发、聚合异常和会话释放。

## 语句执行特性

- IStatementBase.Features 保存语句特性，StatementBase 提供独立集合，不继承驱动或数据源的特性。构建器在执行开始前完成特性注册及参与当前单元检查的语句树组装，执行期间不得修改已经收集的特性声明。
- DataExecutorUtility.ExecuteAsync 是特性协调入口，DataProvider 对构建器逐项输出调用它；普通操作保持流式处理。StatementGroup 将已准备的多条语句声明为一个执行单元，嵌套分组和从属语句参与同一单元的特性发现。分组不生成 SQL、不引入事务，不提前枚举其它执行单元。
- DataExecutorUtility.Unwrap 只按顺序展开 StatementGroup 的成员及组后从属语句，供关联参数绑定和查询导航装配使用；关联更新经协调器展开分组后匹配目标键。不得在此递归展开普通语句的 Slaves，以免越过父子数据作用域和从属执行条件。
- 按深度优先、组内顺序发现 IStatementExecutionFeature，以实例引用合并声明语句，每个实例在单元内各回调一次。先按发现顺序等待全部 OnExecutingAsync，再执行实际语句，成功后按相反顺序等待 OnExecutedAsync。回调接收只读声明列表，并非实际执行列表；从属语句的继续条件仍由原执行器决定。
- 同一契约注册多个独立特性时使用 StatementExecutionFeature，执行前顺序调用、成功后逆序调用；不得重复 Set 覆盖已有必要特性。组合内部按给定实例顺序调用，不对嵌套组合去重。
- OnExecutedAsync 表示整个执行单元的执行器成功返回，不表示事务提交、延迟查询枚举结束或每条计划语句都执行过。失败或取消直接传播且停止后续回调，成功回调不是 finally；资源由创建方通过作用域释放。实例可并发共享，操作状态保留在调用局部。
- DataExecutorUtility 统一驱动特性，DataExecutor 和 DataMutateExecutor 的公开入口委托该协调器；已准备的内置执行路径直接调用内部 ExecuteCoreAsync，保留执行器工厂和 OnExecuteAsync 虚方法。协调器直接返回写入回调的布尔结果，由调用方决定从属执行；不将回调包装成临时执行器。
- 协调器以 AsyncLocal 保存当前调用链的上下文及已准备语句集合，以引用身份判断已准备声明，作用域只保存上下文、父级与语句集合，在 finally 中还原父级。回调和执行器必须等待所调度的工作完成；作用域不用于脱离当前调用的后台任务。不能将单次操作状态保存到共享特性或执行器。
- 运行中追加的语句在实际进入协调器时建立独立嵌套单元，执行前检查不能追溯到已执行的父语句。DataMutateExecutor.SetLinkedParameters 生成的序号关联回写、DataUpdateExecutor 的关联从属执行及独立 SequenceRetriever 均走此入口；未被继续执行的动态语句不应用特性。自定义 IDataExecutor 自行调度动态语句时，也应通过 DataExecutorUtility.ExecuteAsync 进入。延迟查询中的实际读取与从属填充仍由查询结果枚举控制。
- UpdateStatement、UpsertStatement、DeleteStatement 声明 StatementExecutionFeature.Mutability，以语句的实际操作及目标表检查实体 immutable；Update/Delete 检查 Tables 中全部写入目标。外层上下文的 Method/Entity 不代替目标判定。实体允许读取和新增，禁止更新、增改及删除；导航 immutable 的禁止写入规则由构建器检查。

## 验证、绑定与导入字段

IStatementBinder.BindAsync 等待序列取值、IDataValueBinder.BindAsync 和 OnBoundAsync；字段替代结果通过 DataValidatorResult.HasValue 判断，Value 为 null 仍是有效替代值。参数写回的时机、字段顺序和默认值处理保持由原语句及 Schema 决定。

DataImporterBase.Member.GetValueAsync 返回 MemberValue（Target、Value）：Target 是序列或验证器回写后的当前行对象，Value 是按数据库字段类型、长度及可空规则转换后的值。驱动须在每次等待后先更新当前行 target，再使用 Value，才能保留结构体重新装箱的结果；不扩大为改写调用方原集合。序列命中时保留原先直接返回序列值、不再执行后续验证的顺序。纯反射读取/写入保持同步。

## 异步执行与结果所有权

DataAccessorBase 在进入提供程序前处理中断和失败，通过 GetFeature<IAsyncDisposable>() 取得独立会话的回滚入口。已接受决议的会话和环境会话不提供该入口。上下文在取得 Provider 前遇到访问器处置时抛出 ObjectDisposedException，已取得 Provider 的操作继续使用该实例。Select 的前置处理有独立的异步作用域。泛型命令首次推进时在同一异步方法中完成前置、执行和后置处理，返回后再从枚举方环境开始读取延迟结果。

DataProvider 的 Executing、Executed、Error 按注册顺序逐项等待。ExecuteAsync 和 ImportAsync 直接调用 OnExecutingAsync，保留同步覆写写入的 AsyncLocal。前置失败只回滚尚未终结的独立会话。分批执行结束时还原输入。成功时提交会话后通知 Executed。执行失败先请求回滚，再以 CancellationToken.None 等待 IDataDriver.OnErrorAsync 与 Error。处理器可标记已处理或替换异常。处理器另抛异常时，按转换后的错误、通知错误的顺序聚合，同一异常实例只传播一次。已处理的异常不触发 Executed。

DataAccessor 的数据库执行重写、事件和过滤器只保留异步入口。序列键的实体/字段/依赖文本由 ParseSequenceKey 本地解析，缺少依赖值时等待字段验证器；无上下文不能调用验证器。IDataSequencer 仅异步；内部 ISequenceBase 的强制同步成员抛 NotSupportedException。普通字典和反射对象的依赖值均参与键生成，@ 后内容仅作为依赖值。

DataProvider 对 IEnumerable 和 IAsyncEnumerable 批量新增/增改输入按最多 256 行准备一个类型化批次，逐批执行语句，共用同一上下文、会话和事务，全部完成后才提交。输入仅枚举一次，支持值类型装箱，批次等待传递取消令牌；分批流程结束或失败均还原上下文的原始输入。输入分批是 DataProvider 的私有执行逻辑；Utility.EnumerateAsync 统一枚举输入，值类型异步源通过 Core 的 Cast 适配，写入与 DataImporterBase.GetRecordsAsync 共用这一入口。

DataMutateExecutor 根据实际语句的字段值和参数集合进一步分批，包括级联语句。StatementBatch 保留每行对应的值表达式、参数名和语句公共参数，逐批绑定对应的数据项，完成或异常退出后还原语句集合。同步计数和语句分批共用 Utility.ReadBatch。未拆分的输入由 StatementBinder 在绑定后释放。绑定与枚举器释放同时失败时保留两个故障，删除引用检查亦须同时保留约束和命令释放异常。读满一批时将输入枚举器留给下一批，提前退出由调用方释放。输入耗尽或读取失败时清空引用并释放，读取失败与释放失败同时发生时保留两者。DataSelectExecutor 的新增/增改入口共用序号查询实现，保留各自受保护虚方法。DataMutateExecutor 使用同一读取循环收集返回行并回填序号，自己创建的输入枚举器在成功、失败或取消时释放，读取器仍由调用方释放。序号读取与回填发生在当前写入完成后、从属参数绑定之前；不使用单元成功回调替代这一时机。序号回填和 RETURNING 只针对当前执行批次，总影响行数累加；从属语句在父语句各批次完成后继续执行。参数预算扣除公共参数，再按单行最大参数数计算；单行超过预算时拒绝执行。

SQL Server 的参数预算为 2098，预留 SqlClient 调用 sp_executesql 的两个参数；MySQL、PostgreSQL 为 65535，SQLite 为 32766。TDengine 每条语句处理一行，以当前行标签计算子表；重复输出同一语句时复用 Subtable 插槽。普通关系型插入使用多行 VALUES，忽略约束和增改仍使用各驱动的既有方言。DataImporterBase 的具体导入器负责其原生批量接口的有界缓存及事务限制。

查询和命名命令的结果集只提供 IAsyncEnumerable。查询和只读命令在每次枚举时创建独立 DbCommand。可写命令在一次操作内使用同一个 Reading 读完结果，后置回调和结果消费者复用缓存。每次读取前主动检查取消令牌，不能依赖提供程序的 ReadAsync 在已有缓冲行时响应取消。失败、提前结束和自然结束均等待读取器、连接租约与命令释放。关联查询保存父记录的参数快照；IEnumerable/集合/数组导航在父记录输出前异步物化，IAsyncEnumerable 导航保持异步消费。字段读取与模型反射只处理已读取的本地值。命名命令的输出参数在读取器关闭后回写原 Parameter 对象。

## 驱动异步边界

### 写入返回值与关联更新

DataProvider 使用默认执行器时，直接将当前上下文的 `Source.Driver.Executor` 交给协调器；`DataProvider.Executor` 保留全局替换或装饰入口，其默认转发器用于手工调用及装饰器转发。`IDataDriver.Executor` 由 DataDriverBase 的 `CreateExecutor()` 创建，默认使用公共 DataExecutor.Instance。公共 DataExecutor 负责语句分派、通用命令执行与从属语句遍历，各类专用执行器通过受保护工厂延迟创建并安全共享。专用执行器返回的布尔值表示是否继续遍历从属语句；false 表示已处理或无需处理，不触发通用执行器回退。执行器不得保存单次操作的上下文、会话或语句状态。

`Features` 目录及命名空间承载特性接口和实现。同一特性的接口与通用实现放在以实现类命名的同一个文件中，接口在前、实现在后；只有接口的特性保留独立文件。FeatureCollection 的 Get/Set 按精确契约类型管理共享实例，本地未注册时继承父集合，Set(null) 移除本地覆盖；集合只在初始化时配置，不负责释放实例。Count 和枚举仅包含本地注册，枚举项为契约类型与实例的键值对；所有注册变更统一通过 Set 完成，不改变父集合。集合不判断具体特性的能力，也不维护名称、版本或兼容描述。

ITransactionFeature.Suppressed 声明事务抑制行为，TransactionFeature 的构造参数 suppressed 默认为 false，属性只读，Instance 为默认实例。DataSession 仅在 Suppressed 为 true 时禁用事务，未注册或为 false 时保持默认事务行为；数据源可注册默认实例覆盖驱动的抑制声明。MySQL 返回值模拟同样检查该属性。

驱动可按精确类型 `Zongsoft.Common.IValidator<DbTransaction>` 登记提交前验证。DataSession 接受提交并等全部活动租约归还后，仅从 `IDataDriver.Features` 取验证器，对已创建的事务验证一次。数据源的特性集合不参与查找。验证和终结均使用 CancellationToken.None。验证返回 false 或抛出异常时保留 Commit 阶段故障，执行显式回滚。确认回滚后状态为 Aborted，回滚失败时为 Undetermined 并追加 Rollback 故障。参与者 Phase 仍为已接受的 Commit。实际调用提供程序的 CommitAsync 后发生异常时不再尝试回滚。

对服务端整笔回滚后仍能继续接受命令的提供程序，驱动按精确类型 `Func<DbTransaction, DbException, bool>` 登记中止判定。返回 true 表示本次提供程序错误已使事务失效。该特性要求支持保存点。会话在归还租约前保留首个失效原因，在再次借出或提交时重抛。启用此判定的事务连接使用活动计数拒绝与未结束的引擎命令重叠的操作。驱动通过操作上下文的 `Func<bool, CancellationToken, ValueTask<DataSession.ConnectionLease>>` 特性借用与操作绑定的原生租约。只有返回值特性的普通写入回调携带相同的操作上下文，允许在租约内复用连接。普通 Build、其他命令及原生借用请求都没有此权限，继承异步上下文也不授予权限。

MySQL 共享导入在准备输入前登记活动，在释放输入和写入流之后借用连接。准备期间拒绝显式根终结，不占用连接。环境事务内的独立导入在准备输入前借出独立连接，允许输入回调终结环境事务。已登记导入的加载和已借用连接的返回值写入可以在终结等待期间继续。经提供程序导入和直接调用 DataImporterBase 时都由 DataSession.ImportAsync 在 GetMembers 前保存事务抑制与约束选项。提供程序通过 IDataImporter 分派，基类在当前调用流中复用已登记的导入。共享导入的成员发现、验证、输入枚举及释放受会话和根事务的循环等待保护，独立导入不进入该作用域。使用会话租约的内置导入器通过 context.GetFeature<DataImportOptions>() 读取策略副本，并用同一上下文提供的租约工厂申请连接。导入租约工厂直接绑定当前 DataImportContext 实例。缺少任一特性时在写入前失败。派生上下文须将未知请求转交基类。会话按实际连接归属检查本次导入的租约请求，嵌套导入使用各自的上下文。调用结束后会话清除已捕获的设置。引擎和驱动必须配套升级。SQL Server 与 ClickHouse 在环境事务内显式指定独立导入时先借出连接再枚举输入。数据源禁用事务时拒绝未指定独立执行的环境导入。DuckDB 追加器与参数化写入共用同一次捕获的约束策略。共享导入入口及借出时均检查失效原因。临时文件使用 DeleteOnClose，复位后的流通过 MySqlBulkLoader.SourceStream 提供。输入、写入流、文件与租约的清理故障按顺序保留。

SQL Server、PostgreSQL、ClickHouse 和 DuckDB 导入器各自在驱动内管理输入的释放。若释放也失败，按操作和释放的顺序聚合不同的异常实例。PostgreSQL 释放输入成功后才完成二进制复制，关闭复制流时保留已有故障。DuckDB 成功写入目标表后单独执行 DROP TABLE，保留 INSERT 的影响行数。DuckDB 追加器关闭时刷新缓冲区。如果刷新也失败，保留输入阶段的完整异常或异常组，再追加刷新异常。SQL Server 在整批交给写入器期间保留输入，最后不足一批时先释放输入再交付。

操作上下文提供 `Action<DataSession.ConnectionLease, DbException>` 供驱动在操作专属租约内报告数据库错误，并通过 `Func<DataSession.ConnectionLease, DbDataReader, DbDataReader>` 为原生读取器复用会话读取保护。驱动只包围提供程序调用，不能把输入、验证器和填充回调的错误提交给中止判定。

只在本连接的提供程序调用处判定失效，包括已绑定会话主连接的命令准备、执行命令、访问 `HasRows`、读取、切换结果集和关闭读取器。标量通过读取器取得首行首列，关闭前显式遍历剩余结果，避免转换失败时丢失后续语句错误。释放资源时传入的业务异常不参与判定，外部连接和独立租约的故障不影响会话事务。

MySQL 驱动按 InnoDB 默认配置识别 `1213` 和 `1206`，保留 `1205` 的语句级超时语义。仅执行引擎命令时无需发送探测请求。原生租约在借出前设置保存点，复用或提交前以 `RELEASE SAVEPOINT` 核实事务连续性。再次借出或仍有借用者时，驱动通过 `Func<DbTransaction, string, ValueTask>` 在一次请求中依次释放和重建保存点。未登记此操作的驱动分开执行。提交始终单独执行。保存点操作发出后等待其完成，在登记借用者之前重新检查取消。保存点缺失或检查失败会阻止后续借用和提交，沿用提交前失败的回滚与状态规则。显式或隐式回滚均不验证保存点。原生连接内的操作限制见 [MySQL 驱动说明](drivers/mysql/README.zh-Hans.md)。`DeadlockTest`、`ImportLeaseTest` 和 `ReturningLeaseTest` 使用真实 MySqlConnector 与本机协议回环，覆盖并发提交、提前处置读取器、导入和返回值操作的原生租约。交付验证时，核对实际加载的 Core、Data 与 MySQL 驱动程序集是否与各自的 Release 包一致。

PostgreSQL 失败事务的 COMMIT 可返回 ROLLBACK 标签。使用 Npgsql 11.0.0 时也要验证事务能否提交。PostgreSqlDriver 通过原连接和事务执行一次 `SELECT 1`，每次实际提交增加一次往返。失败事务会返回 25P02，回退至保存点后已恢复的事务可以继续提交。连接的 Open 状态和历史语句异常均不能代替提交前验证。真实数据库回归入口为 PostgreSql.Tests 的 CommitValidationTest。

DuckDB.NET 2.0.1 下访问缺失表会使事务失效。DuckDB 驱动在原生事务和连接上执行一次 `SELECT 1` 检查事务能否继续执行，覆盖直接通过租约执行和命令错误已被处理的路径。可写脚本仍须逐个读取结果集，限制批次的结果集数量和大小。整数 SUM 可能返回 Int128，验证聚合的有符号、无符号转换与溢出。

环境事务外的连接共享规则如下。IConnectionSharingFeature.CanShare(IDataSource) 判断多个活动读取器是否可共用连接。ConnectionSharingFeature 与接口放在同一个文件中，提供默认返回 false 的虚方法及共享 Instance。DataSession 在初始化时获取当前数据源的特性并保存判断结果，未注册或返回 false 时不共享活动读取器连接；判断在分配同步资源及加入环境事务前完成。DataSource 仅继承驱动的特性，不解析数据库专用连接选项。MsSqlDriver 注册继承 ConnectionSharingFeature 的私有嵌套类 MultipleActiveResultSetsFeature，按当前数据源的连接字符串，经与 CreateConnection 相同的 MsSqlConnectionSettingsDriver.GetSettings(...).GetOptions() 流程读取 MultipleActiveResultSets；实例不保存数据源状态。事务和连接共享特性均通过 Get 获取，包含父集合的声明。

IReturningFeature.Supports 按实际语句的操作类型和 ReturningKind 声明能力，构建器据此生成 INSERT/UPDATE/UPSERT/DELETE 投影，忽略不支持的值种类。新增及增改的内建序号取值同样按实际操作的新值能力生成返回字段，否则使用驱动的序号查询。DataMutateExecutor 在有返回投影的写入语句上调用特性；ExecuteAsync 的普通写入回调绕过特性分派，至多调用一次，保留参数绑定、计数和执行器钩子；结果填充回调复用 OnMutatedAsync，不拥有读取器。特性等待所有回调，并释放自己创建的读取器、命令和租约。返回布尔值仍只控制从属语句执行，不表示是否回退。实例不得保存单次操作状态；当前上下文的操作类型不一定等于级联语句的操作类型，能力判定使用实际语句。

ReturningFeature 默认直接等待普通写入回调，使用原生 SQL 返回投影；支持新增新值、更新及增改新旧值和删除旧值。SQLite、DuckDB 使用 older:false，不声明更新或增改旧值。MySqlDriver 注册仅支持 UPDATE/DELETE 的 MySqlReturningFeature，由该特性实现模拟返回值，使用公共 DataExecutor.Instance。IMultitableFeature 只声明 CanUpdate、CanDelete，MultitableFeature 保存不可变能力值；SQL 生成仍属于原有构建器和访问器。

单表关联更新由 UpdateStatement 的内部嵌套类 Link 保存内部返回字段与外键对应关系，DataUpdateExecutor 收集完整键元组、排除含空分量的关联并去重，以最多 128 个元组、900 个总参数的保守预算分批执行。各批次的后续关联键先合并再执行下一层，避免共享目标跨批重复更新。内部关联字段与公开返回列分开收集，不生成临时表。SQLite、DuckDB 使用新值关联键，构建时拒绝修改关联锚点；其他原生驱动使用旧值。

DataReturning 按操作上下文合并 Options.Returning 和上下文 Returning 的请求列，但为双方维护独立 RowCollection 投影和值数组。上下文请求必须由当前 IReturningFeature 支持且为主实体简单属性；调用方请求的不支持种类沿用既有行为。Prepare 在构建及写入前验证必需能力；Populate 仅收集无导航 Schema 的主实体语句；Validate 在整个语句树完成后、会话提交前校验必需返回行及列，数据库空值有效，缺失列无效。会话提交成功后分别 AddRange，失败或取消时 Discard 本次缓冲并清零影响行数，保留调用方以前的结果。上下文只交付本次结果，不以 options 参数存储内部状态。执行期间保持两份请求及列定义不变。环境事务的提交仍由调用方决定，操作级成功不代表环境事务已提交。导入没有 Returning 契约。DataSession.ImportAsync 在导入失败或取消时清零 Count，覆盖直接调用和提供程序分派。DataProvider 在后续提交失败时也清零 Count，避免异常已处理时后置过滤器误发成功事件。

MySQL 更新、删除模拟在同一会话连接租约与事务中运行：检查映射主键及事务能力，核实参与表的 InnoDB 引擎，创建带完整主键索引的空临时表，再以 INSERT ... SELECT DISTINCT ... FOR UPDATE 保存目标键、所需旧值及内部关联字段，随后核实锁定后的表元数据。查询参数只绑定一次并保存结果，写入参数在锁定后绑定。原生写入使用快照键集合，不重用原筛选条件。更新后核对主键匹配数量，通过联接快照与目标表直接读取新旧值；删除后直接读取快照。在 finally 中还原语句，依次释放读取器和当前命令，以不可取消的清理命令删除临时表并释放清理命令。主故障和各项清理故障按顺序保留，租约归还后才允许提供者提交。该流程不保存客户端 DataTable，不使用独立 Connector 连接或活动读取器的备用连接。显式返回值的关联更新采用通用单表关联流程。

DuckDB 的标准 Appender 必须匹配全部物理列；选择字段导入通过连接级临时表接收所选字段，再以 INSERT ... SELECT 写入目标表，保留未指定列默认值，ConstraintIgnored 使用 INSERT OR IGNORE。DbType.Object 的自定义类型使用参数化逐行写入。默认借用环境事务；无环境事务或显式抑制时，由导入器拥有独立连接与批次事务，失败等待回滚。

- 八个驱动的错误转换使用 OnErrorAsync，导入统一通过 GetRecordsAsync 消费数据，并按字段顺序等待 Member.GetValueAsync；每次返回后先更新 Target，再使用 Value。
- MySQL 异常转换所需索引元数据通过 GetSchemaAsync 读取，按标识符直接筛选行并按 ORDINAL_POSITION 排序，不拼接 DataTable.Select 表达式。临时导入文件的准备、写入和加载共用清理范围，写入与流释放可等待。SQL Server 的 GetBatchesAsync 先准备第一批再取得连接租约，后续批次在上次 SqlBulkCopy 写入完成后准备；每批最多 1024 行，列映射和类型只解析一次，同一 DataTable 清空后复用。输入枚举器及表由异步迭代器释放，累计计数仅在全部成功后写回上下文。默认共用会话事务；显式抑制环境事务且使用无事务独立连接时，失败前完成的批次保留。SqlBulkCopy 的同步 Dispose 只清理批量对象，不释放调用方拥有的连接。PostgreSQL BinaryImport 的 StartRow、Write、Complete、Dispose 均等待异步接口。
- SQLite 底层 Open 和命令执行受 Microsoft.Data.Sqlite 的同步限制；SqliteConnector.OpenAsync 等待 PRAGMA 完成后通知 Open，PRAGMA 缓存策略保持按连接字符串使用。DuckDB 命令读取和释放向提供程序异步入口转发，标准 Appender 的本地写入及释放仍同步。不要以 Task.Run 或阻塞等待包装这些限制。
- TDengine 使用社区维护的 TDengine.Connector.Async 3.2.1.8，默认且只接受 WebSocket。SDK 的 ADO.NET 类型仍以同步客户端执行；TDengineDriver 内部 Connection、Command、Reader 直接调用 ITDengineClientAsync、IStmtAsync、IRowsAsync。命令拥有预备语句，读取器拥有结果集，连接拥有客户端；改变命令文本只标记重新准备，旧语句在下一次异步执行或释放时清理。重复释放等待同一清理任务，同步执行/读取和未完成清理时的同步释放明确拒绝。Database 与 ServerVersion 在 OpenAsync 中异步读取并缓存，ChangeDatabaseAsync 更新数据库名称；属性读取不发起网络请求。
- TDengine 导入通过 DataSession.Connector.ConnectAsync 打开独立 SDK 客户端，保持按子表聚合和每批最多 1000 行的原生语句提交；所有准备、绑定、提交与释放均等待并传递取消。事务仍明确不受支持。
- ClickHouse 的批量写入使用 ClickHouseClient.InsertBinaryAsync，采用租约连接的设置及当前数据库，Compression 同时控制批量压缩。ClickHouse 的变更语句和 InfluxDB 的操作支持范围须单独确认。InfluxDB 的映射新增和导入通过 `InfluxUtility.SetValue` 组装数据点。查询使用 `QueryBatches` 返回的列定义映射字段，避免遗漏首行为空的列。InfluxDataReader 只异步读取与释放，取消令牌传入源枚举器；InfluxDB3.Client 1.10.0 的 QueryTimeout 和 WriteTimeout 共用连接设置 Timeout。客户端仅提供同步 Dispose，其本地客户端释放保留该 SDK 边界。

## 数据连接与故障保护

连接路径统一为：

```text
DataSession
  → DataConnectorManager.GetConnector(IDataSource)
  → DataConnector
  → DbConnection.OpenAsync
```

- `DataSession.Connector` 是驱动层建立独立连接的公共入口。普通命令和数据导入都应通过该 Connector 打开连接，不要直接重复实现连接保护。
- `DataConnectorManager` 是公共静态管理器，使用 `ConditionalWeakTable<IDataSource, DataConnector>` 为每个数据源共享 Connector。
- `DataConnector` 是公共类，但熔断器、状态、选项和状态变更事件均为内部实现，不要通过 `IDataDriver`、`DataSession` 或 Feature 暴露熔断器。
- Connector 使用信号量串行化同一数据源的物理连接建立。首次失败会打开内部熔断器，等待者及后续请求在恢复时间到达前快速抛出 `DataConnectionException`，避免连接池和线程池被失败连接风暴耗尽。
- `DataConnector.Failed` 只在真实物理连接失败时通知业务层，熔断期间的快速拒绝不会重复触发，避免形成通知或日志风暴。事件参数 `DataConnectionFailureEventArgs` 提供数据源、连续失败次数、下次重试时间和 `ExceptionHandled`；业务订阅者可将 `ExceptionHandled` 设为 `true` 以接管默认处理。处理器签名为 `Func<object, DataConnectionFailureEventArgs, CancellationToken, ValueTask>`，依注册顺序逐个等待；故障通知使用 CancellationToken.None，处理器异常逐个隔离，仍传播连接异常。业务订阅者保留当前环境事务，默认日志使用 TransactionContext.SuppressAsync 隔离。物理连接和熔断状态更新受连接器信号量保护，释放信号量后才等待 Failed 订阅者及默认日志。不同失败的通知可重叠，每次连接须等待自己的通知完成。同一调用链不能重新打开当前会话或再次向同一连接器排队。可以复用立即可用的其他会话连接，只有无反向依赖时才可等待排队中的其他会话终结。重叠通知各自仍持有会话活动，跨会话回滚由外层协调。当前操作的重试及回滚交由外层调用者在连接操作结束后发起。熔断器的快速拒绝优先于连接器排队检查，其他数据源及正常并发请求不受重入检查限制。
- 未被业务层处理的连接失败默认调用 `Zongsoft.Diagnostics.Logging.GetLogging<DataConnector>().ErrorAsync(...)` 写入错误日志，并等待日志完成；日志异常仍隔离。日志消息从资源文件读取，并可包含数据源名、驱动名、服务器地址、数据库名、用户名、连续失败次数和重试时间；不要记录完整连接字符串、密码或其他凭据。
- `DataConnectionException` 提供 `SourceName`、`DriverName`、`RetryAt` 和 `RetryAfter`。首次物理连接失败且清理成功时抛出提供程序原始异常；熔断后的快速拒绝才抛出该异常。
- 熔断配置从数据源 `Properties` 读取：`CircuitBreaker.FailureThreshold`、`CircuitBreaker.Duration`、`CircuitBreaker.MaximumDuration` 和 `CircuitBreaker.Jitter`。
- 类型化连接设置（`ConnectionSettingsBase<TDriver, TOptions>`）按驱动描述器区分主参数和扩展属性集（`Properties`）；有效复合路径属于主参数，未知项属于扩展参数。完整 `Value` 包含两者，原生选项由 `GetOptions()` 生成。熔断配置写入设置文本或 `settings.Properties`，不得写入提供程序的原生连接字符串；校验主参数修改后扩展项仍可经 `Value` 重建。具体写入约束及默认值语义见 [Core 设置契约](../Zongsoft.Core/docs/settings.zh-Hans.md)。
- SQLite 和 DuckDB 当前也经过相同 Connector、信号量和熔断路径，并没有自动跳过。现有基准显示：DuckDB 没有可见退化；SQLite 默认池化连接在 16 路并发打开时每连接增加约 3 微秒，顺序打开没有稳定差异。该绝对成本不足以支持增加禁用机制，因此保持统一保护；Connector 实现或典型负载发生明显变化后再重新测量。不要在核心中硬编码驱动名称。

驱动导入器需要独立连接时，使用：

```csharp
await using var connection = await context.Session.Connector.ConnectAsync(cancellation);
```

对于提供原生连接函数的驱动，使用 Connector 对应的泛型异步重载。内部 StateChanged 只承载本地状态通知，保持同步。

IDataSource.GetSchemaAsync 负责元数据获取；DataSource 串行保护同一数据源的缓存访问，连接建立、GetSchemaAsync 和释放均被等待。获取失败返回 null，刷新失败不覆盖已有缓存；调用令牌取消时传播取消异常，连接释放异常按标准 finally 语义传播。

SQLite 仅按扩展码区分主键、ROWID、唯一约束和外键，其他约束不猜测类型。MySQL 以错误码分类，重复键消息不能解析时仍保留唯一约束类型和原异常。驱动的 OnErrorAsync 在事务提交出现 DbException 时接收空操作上下文，只接受保留原异常的 DataAccessException，不能忽略提交故障。

PostgreSQL 异常转换以 PostgresException.SqlState 为依据：23505 返回 DataConstraintException，23503 返回 DataConflictException，22001 返回 DataArgumentException；其它错误原样返回，转换结果保留原异常。名称来自结构化字段，不解析 Message/Detail，冲突 Value 保持 null。唯一约束通过同一数据源的 Connector 建立独立连接，参数化查询 pg_catalog 并严格匹配 Schema、表和索引；按索引键顺序返回字段，排除 INCLUDE 列，表达式索引返回空字段。元数据不可用时保留已知唯一约束信息，调用令牌取消仍传播；连接、命令和读取器均异步释放。

## 会话与资源所有权

[DataSession 生命周期](src/Common/DataSession.Lifetime.cs) 由首次决议、活动数和共享任务控制。`Reserve` 在会话锁内检查连接归属并登记活动。`RequestCompletionAsync` 在同一把锁内接受首次决议。首次提交预取消时保留活动状态，重复终结请求复用已有任务。等待、数据库操作和日志都在锁外执行。

[命令](src/Common/DataSession.Command.cs) 在准备、执行或打开读取器时经由同一会话取得连接。环境事务拒绝驱动预先绑定和调用方指定的外部连接。已开始终结时，只有已登记的导入或复合写入可凭原操作身份继续。独立会话终结后只允许延迟的只读查询另开连接。

[读取器](src/Common/DataSession.Reader.cs) 与[连接租约](src/Common/DataSession.Lease.cs) 共用根事务活动登记。只有物理租约和枚举都结束后才注销。分页回调保留调用链保护，释放读取互斥，允许在同一会话中触发[按需缓冲](src/Common/DataSession.Buffer.cs)。从属查询在打开时解析成员路径和关联列序号，每行只保存关联值。缓冲失败时拒绝后续命令与提交，禁用物理事务时仍需检查会话是否失效。

DataSession 和 ConnectionLease 仅通过 DisposeAsync 释放。会话连接依次等待 OpenAsync 和 BeginTransactionAsync。共享租约计入活动。会话、当前范围或任一祖先事务的 IsCompletionRequested 阻止新的普通活动，DataAccessContext 不得在根事务终结期间另建会话绕过决议。终结任务等待最后共享租约归还，再依次完成数据库操作、事务释放、连接释放和同步资源释放。先归还租约再等待终结，避免循环等待。接受决议时仍有活动才创建异步通知信号。最后一个共享活动归还时发出信号并等待会话完成，终结始终由接受决议的异步流程执行，事务故障由终结入口处理。独立租约自行释放连接，外部租约不释放借用的连接或事务。命令记录最后一次由会话绑定的连接。复用命令时，原独立读取器遗留的连接不能当作调用方借入的连接重新打开。诊断只观察共享活动清空信号，30 秒后仍有活动时记录一次警告。活动计数包含排队、连接准备及租约使用。警告不参与终结，不设置会话终结标记，不强制归还资源。不可共享连接时，事务写入读取器不得改用独立连接。

DataSession.Completion 返回 EnlistmentResult。已确认回滚为 Aborted，未获得数据库确认时为 Undetermined。提交前验证失败必须回滚，回滚也失败时保留两个异常。实际提交失败不能补发回滚。资源清理和映射故障分别记录，不得改变已确认状态。

SessionReader 将共享读取和首次处置互斥。同步架构查询使用 Reading 保护，异步架构查询与字段读取共用 ReadCoreAsync 的任务交接和故障处理。列数检查和基础架构回退均在读取保护内完成。共享读取期间拒绝第二次读取和调用方的处置请求，不创建处置任务或归还租约。打开、排空和释放读取器时，在租约保护内调用驱动判定事务是否失效，退出保护后再归还租约。失败或取消也要退出读取保护。共享读取器向扩展点返回的任务也用于标记读取状态。已完成任务视为空闲，由发起读取的处理器观察，下次读取或关闭时替换。收回时原子地阻止新读取，在收回方的执行上下文中等待并观察尚未完成的原任务，再释放资源。只有收回与任务发布或内部读取范围重叠时才建立一次性交接信号。读取结果交给操作，重复处置只共享清理结果。处理器和遗留读取均成功时报告提前退出，处理器失败时保留原异常，遗留读取的失败或取消及清理故障按顺序追加。没有拦截器时独立读取直接返回提供程序任务，调用方须串行读取和释放。

DataSession.GuardReturning 保护引擎分派及直接调用 ReturningFeature.ExecuteAsync 的整个特性执行过程，包括普通写入、结果填充和特性清理。仅运行时类型恰为 ReturningFeature 时由特性自身进入保护。派生类可能重新实现接口，因此与其他自定义特性一样由引擎在分派前进入保护。禁止数据库事务仍允许 Session.Build 取得共享读取器。引擎传入的模拟回填委托按实际读取器开启 GuardReader，对共享 SessionReader 通过 FinishReadAsync 等待遗留读取。MySQL 返回值查询使用借用原生租约的 SessionReader，只关闭读取器，租约保留至临时表清理完成。未包装的原生读取器由填充回调自行等待读取完成。若提供程序尚未返回任务，借用方和收回方共用一次性交接机制。借用方只等待读取，不关闭读取器。特性负责释放自己创建的读取器和命令。DataSession.GuardReader 保护写入返回行的扩展点，退出时撤销本次登记。继承回调上下文不授予并发读取权限。框架内部通过 Reading 取得读取权限，直接调用提供程序读取，在作用域结束时清除活动标记并归还读取权限。Reading 仅用于独立异步方法，不能复制到并行操作或保存为字段。组合进入读取器、会话及根事务作用域只写一次执行上下文。退出时撤销登记并归还读取权限，异步方法返回时由运行时恢复调用方的执行上下文。流式枚举一次只读取和填充一行，保护不能跨越 yield return。池化迭代方法的 ValueTask 只消费一次。集合成员在同一范围内连续物化，逐行检查取消。

DataSession.AcquireLeaseAsync 仅供引擎内部调用。驱动从当前导入或写入上下文的 GetFeature 获取租约工厂，确保租约归属于本次操作。导入保护与 AcquireLeaseAsync 共用连接选择条件，在调用驱动导入器前进入，在会话提交或回滚前退出。

[DataSourceSelector](src/Common/DataSourceSelector.cs) 在环境事务内选择 Write 或 All。[DataSession.GetSession](src/Common/DataSession.cs) 以根事务为弱键，在同一个私有槽位内串行完成首次登记和来源兼容性检查。会话独立于业务参数。驱动测试通过 [DataSessionTestExtensions](test/DataSessionTestExtensions.cs) 取得已登记的会话，不向业务代码暴露会话。禁止在声明 Suppressed 的环境会话中执行写命令或常规导入。独立导入在上下文构造时确定归属，不占根会话。

用 EnlistmentContext.Enter 覆盖共享活动及每个未结束的查询。显式终结须先释放活动，兜底回滚主动收回读取器。环境事务内的新命令在借用前通过 [SessionReader](src/Common/DataSession.Reader.cs) 将当前行和剩余结果交给 [BufferedReader](src/Common/DataSession.Buffer.cs)，释放物理租约并保持逻辑枚举活动。从属查询与外层查询必须复用同一事务，分页由业务层控制。

已绑定主连接的 SessionCommand.PrepareAsync 通过会话取得活动租约并观察本次准备错误，未绑定、独立及外部连接直接转发。SessionCommand 负责转发命令的 DisposeAsync，SessionReader 负责转发 ReadAsync/NextResultAsync 和 DisposeAsync；CloseAsync 与 DisposeAsync 共享读取器终结结果，先释放读取器，再归还其拥有的租约。命令、读取器和租约的重复释放共享结果。流式查询和命名命令的迭代器拥有读取器和命令，退出时依次释放读取器、提取适用的输出参数、释放命令，前一步失败也要继续清理。初始化失败由创建方清理。DataDriverBase 在同步构造命令的参数失败时释放尚未绑定连接的原生命令。绑定完成交给会话后，执行和释放均走异步接口。单个异常按原异常传播，多个故障按发生顺序聚合。写入后的返回值查询、非流式命名命令、聚合查询、存在性检查与通用命令同样保留执行与清理异常。批量输入、语句枚举和序号回填失败时仍要释放枚举器。标量命令保留本次打开或读取时产生的故障组，命名命令只转换执行错误。关闭期间主动切换结果集失败仍属执行错误，处置本身的错误保留为清理故障。命名命令在执行、读取及填充边界区分异常来源。即时命令使用 CommandFailure 保存本次抛出异常、引擎合并的异常组及原始执行错误的引用，独立会话回滚后只转换匹配的执行错误并保持原位置。取消、提供程序自带的聚合异常、命令构造和填充器异常不占用后续结果集的转换机会。Error 处理器重抛当前引擎故障组的直接成员时保留原组。单独的读取器、命令、输出参数和语句枚举清理故障仍通知 Error，跳过驱动转换。语句迭代器的 finally 可能在最后一次 MoveNextAsync 或 DisposeAsync 中执行。收回未完成读取及清理当前资源时按异常实例排重。只展开当前命令或读取器在该操作中创建的故障组，按实例核对，保留其他操作或提供程序聚合异常的实例和结构。作用域内持有的租约使用 await using；需要转移所有权的资源仅在准备失败时释放，准备、执行、读取或独立连接打开失败且释放也失败时，按原故障在前的顺序聚合。会话和读取器的终结器仍须尝试释放全部自有资源，并汇总各项终结故障。ADO.NET 必须实现的同步执行、读取、Prepare 和枚举成员抛出 NotSupportedException；同步 Close/Dispose 仅在异步清理成功结束后无操作。已读取行的本地字段访问保持同步。

DataExecuteExecutor 对非标量命令以 ResultType 为 null 表示非查询。object 结果默认取首列原值。Mutability 为 None 时延迟读取，否则在同一个 Reading 中缓存首个结果集，逐行读完后续结果集并检查取消，回填输出、释放资源后才发布缓存。SQLite 的可写标量和非查询、DuckDB 的可写标量由驱动在原命令租约内显式读完全部结果。DuckDB 只在普通标量路径使用 SingleResult 和 SingleRow。单结果驱动读完后应允许 NextResultAsync 返回 false。独立会话随后提交，环境会话由根事务终结。会话终结后禁止可写读取器另取连接。严格模式在创建上下文时复用 Parameter[]，其他输入物化一次。ForEachParameter 直接遍历数组，其他序列通过枚举器访问。调用方须保持数组元素及参数稳定，直至结果枚举和输出回填结束。参数输入、校验和输出回填同时发生遍历与释放失败时，保留遍历错误在前。

命名命令的 IStatementExecutionFeature 前置与后置回调可能访问其它连接。DataExecutorUtility 将回调故障记入当前命令的 ExecutionFailure，保留原异常。命名命令组中的通用准备语句同样区分构造、执行和释放，只有执行阶段的数据库错误交给驱动转换。语句影响行数大于零时才执行其从属语句。仅在发现首个执行特性时创建特性登记集合。

即时命令由 DataProvider 在操作级回滚成功后调用一次驱动转换，再通知 Error。通知失败时保留传给处理器的完整错误组，不展开其内部异常。若回滚本身失败，执行与回滚故障直接聚合传播，不进入操作级错误处理。失败时清空未成功的命令结果。ExecutionFailure 按实例识别本次命令执行与清理或错误转换形成的故障组。转换首项 DbException，保留清理错误和提供程序聚合异常的原有结构。Error 主动替换为新的 AggregateException 时，以 DataException 包装。延迟只读命令在打开或读取失败后先释放资源，再转换原始 DbException。延迟读取或复合故障的转换返回空时保留原错误，转换抛错追加到清理故障之后。延迟枚举失败不重放操作级事件或再次请求会话决议。

## 驱动测试

按依赖顺序构建 Core、Data 和相应驱动的 Debug 解决方案，分别验证 net10.0 和 net11.0。设置 `ZONGSOFT_DATA_TESTS=1` 后，SQLite 运行命名命令绑定、事务、可写命令和导入测试，DuckDB 运行原生租约和事务失效测试。PostgreSQL 可通过离线 `DriverFeatureTest` 核实提交验证器登记。

每个驱动独立与 Core、Data 组成一组。按目标框架检查实际包标识与版本、Data 对 Core 及驱动对 Core、Data 的直接依赖。每项依赖必须包含编译和运行时资产，版本范围不可浮动，并以引用项目 `VersionOverride` 指定的版本为包含式下限。测试宿主和第三方依赖来自对应的 Debug 输出。在隔离目录中核对实际加载的程序集路径与包内 DLL 的 SHA-256。运行 DuckDB 和 PostgreSQL 的 `LoadedPackageAssembliesMatch` 时，通过 `ZONGSOFT_DATA_TEST_PACKAGE_HASHES` 按 Core、Data、驱动的顺序传入三个大写十六进制哈希，以逗号分隔。测试跳过、缺少关键用例或哈希不符均视为失败。

按依赖顺序生成 Release 包，在独立的空包缓存中验证各项目声明的依赖下限。验证本地构建产物时，核对还原包与原包的 SHA-256。Data、各驱动、Web 和 Plugins.Web 的 Debug 配置引用本地程序集，仅用于编译和测试，不生成 NuGet 包。

Core 必须提供 `IDataExecuteOptions.Strict` 及其实现，Data 必须在提交前调用驱动登记的验证器。已分发的包应保持内容不变，契约变化时使用新版本并调整受影响项目的依赖下限。

先在驱动目录中查找测试项目及容器声明：

```powershell
rg --files Zongsoft.Data/drivers | rg -- "-pod\.yaml$|Tests\.csproj$"
```

- SQLite 和 DuckDB 是进程内数据库，运行其单元测试不需要启动数据库服务器容器。
- 其他驱动测试目录的 `*-pod.yaml` 描述 Podman 数据库依赖。先检查已有服务与运行授权；用户允许启用测试容器时才按 YAML 启动缺失服务，并等待数据库真正可连接。Running 不等于 Ready，不停止或删除非本次创建的资源。
- Windows 上使用各驱动测试目录的 `*-pod.start.cmd` 和 `*-pod.stop.cmd`。先检查 `zongsoft.data.test.<驱动目录名>` 与本机回环端口，启动遇到同名 Pod 时失败并保留原实例。六个容器驱动共用 [Start-TestPod.cmd](drivers/Start-TestPod.cmd) 创建 Pod、按需复制 `script/init.sql`，再通过 `podman exec` 在容器内执行 `script/init.sh`。只运行 `podman kube play` 不会完成建库。初始化脚本超时为 120 秒，复制或初始化失败时清理本次创建的 Pod 并返回非零。
- MySQL 须支持本地导入和创建触发器，PostgreSQL 保留测试时区并使用 `ON_ERROR_STOP`。两者用 TCP 探测最终服务。SQL Server 用 `sqlcmd -b` 执行初始化，保留读已提交快照和筛选索引所需的会话选项。三者均以测试账号核对目标表。
- [TDengine 初始化](drivers/tdengine/test/script/init.sh)须同时等待 taosAdapter 的 `/-/ping` 和 `SHOW DNODES` 返回就绪节点。执行 [init.sql](drivers/tdengine/test/script/init.sql) 后检查 SQL 错误和实际超级表，不能只依据 `taos` 的退出码。
- 六个容器驱动的测试项目链接 [Global.cs](drivers/Global.cs) 和 [TestPod.cs](drivers/TestPod.cs)。显式设置 `ZONGSOFT_DATA_TESTS=1`，夹具优先使用 `ZONGSOFT_<驱动目录名大写>_TEST_CONNECTION_STRING`（如 `ZONGSOFT_POSTGRES_TEST_CONNECTION_STRING`）。只允许已初始化的可丢弃测试数据库。没有连接覆盖时从本机测试容器读取临时凭据，关闭数据库测试时不调用 Podman。
- 五个关系型驱动通过链接共享的 `DeleteRestrictionTestBase` 统一验证引用限制、显式级联、多级与跳跃锚点、自关联、关系过滤、不可变性和数据库失败回滚；驱动测试类只提供方言和数据库失败适配。`DriverFeatureTestBase` 统一验证离线执行特性回调、失败与取消传播，以及执行前拒绝时不访问数据库。
- 本机容器不豁免凭据规则。真实用户名、密码及完整连接串不写入源码、文档、测试输出摘要或提交记录；通过本地环境配置注入，使用唯一测试数据库/表或键前缀，清理仅限本次测试数据。
- 先运行与改动直接相关的测试，再运行对应驱动项目的完整测试。使用 `--blame-hang` 和合理的 `--blame-hang-timeout` 防止连接失败测试无限挂起。
- 多目标框架项目按 `net10.0`、`net11.0` 分别还原和测试。发生 NU1605 时先检查项目的 `VersionOverride`、`Directory.Packages.props` 中对应目标框架的第三方包版本和数据库提供程序的传递依赖约束。
- MSSQL 测试项目的 Microsoft.Extensions.Caching.Memory 版本由中央包按目标框架管理。

连接故障韧性测试至少验证：

1. 使用不可达端点和较小连接池触发一次真实物理连接失败。
2. 首次失败且清理成功时保留提供程序原始异常，下一次请求得到 `DataConnectionException`。
3. 并发执行查询、新增和数据导入，并在明确时限内全部快速拒绝。
4. 并发完成后运行线程池哨兵任务，确认进程仍能调度工作。
5. 将 `CircuitBreaker.Duration` 等设置写入连接字符串，并断言未知设置已进入 `settings.Properties`。

## 条件操作元

导航目标通过 Core 的 `DataEntityPropertyUtility.GetTarget` 解析，模型和字典填充及普通查询的单值导航补键共用最终实体。直接关联的外键、约束及从查询根表仍使用 `Foreign`。

`GetAssociations` 枚举每级导航。创建关联时逐级复用已有来源并返回末端。相对锚点使用所属来源的路径，跳跃中间表与逻辑终点分开命名。仅在当前展开链检测锚点循环。每条链接重新从主来源出发，从查询参数重名时，隐藏列与参数使用同一个唯一名称。多表更新沿实际父关联定位，附加匹配条件使用末端导航的外键。单表更新和关联集合更新拒绝跨跳跃写入。更新和删除逐级检查不可变属性。核对 `JoinClauseTest`、`TableIdentifierExtensionTest`、`SelectStatementBuilderTest` 和 `UpdateStatementBuilderTest`。

`StatementExtension` 将绑定的条件翻译成查询表达式。`OperandConverter` 转换更新值，两条路径共用 `StatementExtension` 的一元和二元转换方法，按字段、常量、转换及子表达式类型调用 `OperatorExtension.GetOperator`。`HAVING` 将分组投影别名解析为带来源的原字段，分页总数查询与当页查询共用该条件。布尔 `&`、`|` 对应 `AndAlso`、`OrElse`，整数对应 `And`、`Or`，`^` 对应 `Xor`。仅字符串加法生成 `Functions.Concat`，ClickHouse 方言映射为 `concat`。保留比较中的逻辑运算及混合位运算的括号，运行 `test/OperandTest.cs` 核对查询和更新的一致性。MsSql 对标量和谓词分别处理逻辑非，ClickHouse 使用位运算函数，Influx 拒绝按位取反。SQLite 和 DuckDB 用内存库验证执行结果，TDengine 测试镜像为 `tdengine/tsdb:3.4.4.2`，驱动保留谓词上的 `NOT`，拒绝布尔标量逻辑运算。按位取反和异或使用公共访问器生成的 `~` 和 `^`，需要 TDengine 服务端 3.4.5.0 或更高版本。函数、转换和聚合入口与 `OperandConverter` 共用。关联聚合与存在判断共用子查询构造，关联键和约束须在正确的主从表上取字段。子查询复用宿主参数集合。当前实体的独立计数使用 `COUNT(*)`，分组投影使用 `COUNT(0)`。`AggregateExpression.GetNavigation` 从 `DataAggregate` 识别一层直接导航计数，默认别名由 `GetAlias` 生成。`JoinClause.JoinAggregate` 为独立计数和集合字段聚合创建内关联。聚合关联的锚点路径不得经过集合或跳跃关联。分组中仅计行数的导航按全部外键预聚合，按导航在 `SourceCollection` 复用左关联。从表约束进入内层 WHERE，主表约束进入 ON，主查询条件和验证器留在外层。预汇总计数使用 `DataAggregate.Count("*")` 的默认别名。外层通过 `JoinClause.CreateField` 引用该计数表达式的 `Alias`，并用 `COALESCE(SUM(...), 0)` 补零。同一导航涉及集合字段时，`SelectStatementBuilder.GenerateNavigationAggregate` 通过 `GetAggregateJoin` 对每个导航按最终分组键汇总一次，行计数和字段聚合共用。按全部键逐一匹配相等或双空值，外层 MAX 取回组值，只有计数补零。筛选条件和验证器只处理一次，`GenerateFilteredSource` 用公共表共享主记录，TDengine 用派生表。TDengine 通过 `ExpressionVisitorBase.WritePositionalParameter` 在输出参数时登记位置，`ISelectStatementBase` 的查询、聚合和存在判断按出现顺序绑定，重复引用逐次绑定。保留查询参数原名，锚点按名称回填。标签筛选与普通筛选一同交给 `BindRowAsync`，写入和手工命令保留原前缀规则。独立聚合的 BigInteger 结果由 `DataAggregateContextBase.GetValue<T>()` 按目标数值类型检查转换。

普通函数和类型转换用 `ExpressionVisitorBase.VisitArgument` 为标量子查询加括号。公共访问器使用方言类型名生成 `CAST`，MySQL 区分转换目标与字段类型，SQL Server 保留带样式参数的 `CONVERT`。逻辑组合用 `IsPredicate` 检查两侧。SQL Server 对已知整数字段先转换再求平均值。ClickHouse 对非计数聚合使用 `OrNull`。内外层共用 `GenerateGroupingKey`，按 `JoinClause.GetAggregateName` 复用聚合关联，`VisitSource` 统一输出 FROM 和 JOIN 的来源。

ClickHouse.Driver 1.7.0 的 HTTP 参数默认使用表单传输。查询参数按值保留十进制小数位，带偏移的时刻使用 UTC 的 DateTime64(7)。ClickHouseExpressionVisitor 逐次记录外关联和 CAST，在最外层查询、聚合或存在判断末尾分别设置 join_use_nulls、cast_keep_nullable。按可空键回连的汇总用 isNotDistinctFrom，关联标量 COUNT 在参与运算前补零。精确中位数用 quantileExactInclusiveOrNull，样本方差和标准差的非有限结果转为空值。ScalarPopulatorProvider 将原始标量类型交给实现 IDataPopulatorProvider 的 Getter 判断。ClickHouse 的 Getter 对布尔、数值及其可空类型返回自身作为 IDataPopulator，与模型成员共用转换规则。字符和枚举标量由默认填充器处理。ClickHouseGetter 在 GetFieldReaderMode 中统一解包可空类型。`FieldReader<T>` 按泛型类型缓存读取模式和底层类型。`FieldReaderMode.Array` 直接返回类型匹配的数组，数据库空值返回 `null`，其他类型抛出 `InvalidCastException`。直接读取枚举时只接受类型匹配的值，模型成员中的枚举由 ModelMemberEmitter 按底层整数类型读取。用 [GetterTest](drivers/clickhouse/test/GetterTest.cs) 离线核对类型分派、空值与溢出，用 [QueryTest](drivers/clickhouse/test/QueryTest.cs) 覆盖关联聚合、分页、函数和命名 SQL。

修改 ClickHouse 字段读取路径时，按[字段读取基准](drivers/clickhouse/benchmark/README.zh-Hans.md)使用 Release 产物验证逐次判断、驱动的缓存模式和缓存读取委托三种实现。分开记录单字段与混合行的耗时和分配，首次泛型初始化另用新进程测量。

`SelectStatement.CreateCount` 为分页复用查询范围，按分组行计数，无键汇总的结果总数为一。`SELECT DISTINCT` 保留完整投影并对去重后的派生表计数。SQL Server 未指定排序时按去重投影的列序号排序。ClickHouse、InfluxDB 和 TDengine 的构建器将分页转为限制，执行器在请求分页且语句为限制模式时先单独取总数。延迟枚举中的两条查询均走只读读取器租约，总数读取器及命令释放成功后才打开当页读取器。其他驱动分别为总数与当页输出 WITH，执行器读取第二个结果集。核对 `test/SelectStatementBuilderTest.cs` 和 SQLite、DuckDB、ClickHouse 共用的 `test/NavigationAggregateTest.cs`。八个驱动均链接 `test/ExpressionVisitorTestBase.cs`，同类 SQL 生成问题在共享测试中覆盖，方言限制和特殊输出在驱动测试中单独断言。

`GetAggregateExpression` 通过 `AggregateOperand.HasWildcard` 识别 `#COUNT(*)` 和 `#COUNT(Details.*)`，使用 `Expression.Literal("*")`，跳过星号的字段解析。普通筛选用独立子查询统计本实体行数，关联计数沿用一层关联的键、约束及内部筛选，不设置存在判断的行数限制。分组筛选直接统计当前组，拒绝关联聚合及聚合内部的过滤条件。核对表达式时检查 `drivers/sqlite/test/ConditionExpressionTest.cs` 的内存数据库结果及原条件是否保持稳定。

## 数据映射

### 工作流程

以 `Zongsoft.Data.xsd` 作为 schema 权威。项目中的 `.mapping` 文件只用于推断命名和建模约定；不要复制不符合 schema 的历史误写属性。

1. 找到最近的 `Zongsoft.Data.xsd` 和相关的同级 `.mapping` 文件。
2. 根据项目或模块确定容器命名空间。使用 `container name="Security"`、`name="Things"` 等；只有在既有项目已经这样做时才使用空名称。
3. 先建模实体：主键、标量属性，然后是复合/导航属性。
4. 只有普通实体 CRUD 无法表达的自定义 SQL 或存储过程操作才添加命令。
5. 在可用时使用 XML 校验器按 XSD 校验结构；否则也要按 XSD 规则进行人工核对。

### 文件结构

从以下带命名空间的结构开始：

```xml
<?xml version="1.0" encoding="utf-8" ?>

<schema xmlns="http://schemas.zongsoft.com/data">
	<container name="ModuleName">
		<entity name="EntityName" table="Module_TableName">
			<key>
				<member name="EntityId" />
			</key>

			<property name="EntityId" type="uint" nullable="false" sequence="#" />
			<property name="Name" type="varchar" length="100" nullable="false" />
			<property name="Creation" type="datetime" nullable="false" default="now()" />
		</entity>
	</container>
</schema>
```

顶层允许的内容是 `schema/container/entity` 和 `schema/container/command`。同一容器内的实体名和命令名必须唯一。

### 实体

为每个数据聚合或表模型使用一个 `entity`。

- `name` 必填，是代码中使用的实体名。
- `table` 可选；当数据库表名与实体名一致时省略。对于 `Security_Role` 这类带前缀的表使用它。
- `driver` 可选；只用于驱动特定实体，例如 `driver="MySQL"`、`driver="TDengine"`。
- `immutable="true"` 表示实体支持读取和新增，但不支持更新和删除。
- `inherits` 由 XSD 支持，用于指定父实体名；如果父实体在其他容器或命名空间中，使用完整限定名。

在属性之前定义 `<key>`，该元素表示对应实体的主键；主键成员字段通过 `<member>` 来指向对应的字段名。

```xml
<key>
	<member name="TenantId" />
	<member name="BranchId" />
	<member name="Key" />
</key>
```

### 标量属性

使用 `property` 定义标量列。必填属性是 `name` 和 `type`；项目文件中几乎总是显式指定 `nullable`，所以要有意识地设置它。

- 使用常见字段类型：`uint`、`ulong`、`ushort`、`byte`、`short`、`int`、`bool`、`varchar`、`nvarchar`、`string`、`datetime`、`timestamp`、`date`、`decimal`、`double`、`binary`。
- 字符串或二进制字段使用 `length`。`decimal`、`money`、`currency` 使用 `precision` 和 `scale`。
- 只有数据库列名与属性名不同时才使用 `field`。
- 使用 `default` 表示默认值，例如 `true`、`false`、`_`、`0`、`now()`、`today()`。
- `nullable` 与 `immutable` 独立加载。增改语句没有显式更新项时，方言也必须排除不可变字段和序列字段，不能用插入值覆盖它们。
- 对只在新增时设置的值使用 `immutable="true"`，例如所有者 ID 和创建元数据。
- 只有字段确实要参与排序或查询排序时才使用 `sortable="true"`。
- `hint` 只用于驱动特定行为，例如时序映射使用 `hint="tag"` 和 `hint="timestamp"`。

序号约定：

- `sequence="*"` 使用数据库内置序号器。
- `sequence="#"` 为该属性使用外部序号器。
- `sequence="#(TenantId,BranchId)"` 根据列出的属性创建有作用域的子级序号。
- `sequence="Security.Role:RoleId"` 引用另一个实体/属性的序号。

```xml
<property name="OrderId" type="ulong" nullable="false" sequence="#" />
<property name="AttachmentId" type="ulong" nullable="false" sequence="#(OrderId)" />
<property name="TenantId" type="uint" nullable="false" immutable="true" sortable="true" />
<property name="Amount" type="decimal" precision="18" scale="2" nullable="false" default="0" />
```

### 复合属性

使用 `complexProperty` 定义导航属性。必填属性是 `name` 和 `port`。

- `port` 通常命名目标实体。
- `port="JoinEntity:TargetNavigation"` 引用中间实体直接声明的一个属性。每级单独声明跳跃，单值属性结束路径。`TableIdentifierExtension.Reduce` 复用 `Foreign`、`ForeignProperty`，普通路径仍可查找父实体成员。
- `multiplicity` 默认为 `?`（零或一）。使用 `!` 表示恰好一个，使用 `*` 表示集合。
- 复合属性 `immutable` 缺省为 `false`；`true` 表示只读导航，禁止通过该导航新增、更新、增改和删除关联记录。实体自身的不可变性也适用于级联删除目标。
- `behaviors="principal"` 标记目标为主控端，参与单表级联删除语句的组织；它不自动开启级联更新或删除。`restricts` 表示当前实体存在匹配引用时，禁止直接或级联删除目标；多个标志使用逗号分隔，如 `principal,restricts`。

链接把目标端口连接到当前实体锚点：

- `<link port="TenantId" />` 表示目标端口和当前锚点使用同名属性。
- `<link port="MemberId" anchor="UserId" />` 表示把目标 `MemberId` 映射到当前 `UserId`。
- 组合关系使用多个 `link`。

```xml
<complexProperty name="Branch" port="Branch">
	<link port="TenantId" />
	<link port="BranchId" />
</complexProperty>

<complexProperty name="Roles" port="Member:Role" multiplicity="*">
	<link port="MemberId" anchor="UserId" />

	<constraints>
		<constraint name="MemberType" value="0" />
	</constraints>
</complexProperty>
```

使用 `constraints` 为关系添加常量过滤条件。`actor` 可选；出现时，使用 `Principal` 表示当前/主控端，使用 `Foreign` 表示外链/目标端。

```xml
<constraints>
	<constraint name="Target" actor="Foreign" value="Device" />
</constraints>
```

### 命令

使用 `command` 定义命名 SQL 或存储过程操作。命令应放在其操作实体所在的同一容器内。

- `name` 必填。
- `alias` 可用于指定存储过程、函数或视图名称。
- `type` 可以是 `text` 或 `procedure`；样例项目中省略的命令都是 SQL 文本。
- `mutability` 声明命令对数据的读写特性，也是读写分离场景中的数据源路由依据。`DataSourceSelector.GetMode` 按 `Command.Mutability` 选择读写模式。`none` 选择可读数据源，`insert`、`update`、`delete`、`upsert` 选择可写数据源，不会分析 SQL 脚本来推断。未声明 `mutability` 时加载器按 `Delete|Insert|Update` 处理。只读命令须写 `mutability="none"`。加载器对 `type`/`mutability` 的解析不区分大小写，但为通过 XSD 校验应统一使用小写。
- 添加 `parameter` 子节点，必填 `name` 和 `type`；`direction` 使用 `input`（默认）、`output`、`both`、`return`（加载器也接受 `in`、`out`、`result` 等简写，但 XSD 校验只认标准写法）。
- 添加一个或多个 `script` 子节点，必填 `driver`；为提升可读性并避免转义问题，将 SQL 包在 CDATA 中。也可以不写 `script`，而在映射文件同目录提供名为 `{命令名}-{驱动名}.sql` 的脚本文件（加载器自动装载）。

```xml
<command name="SetDeviceMetricMappedCode" mutability="update">
	<parameter name="Prefix" type="string" direction="input" />
	<parameter name="DeviceId" type="uint" direction="input" />
	<script driver="MySql">
		<![CDATA[
		UPDATE Things_Metric m
		INNER JOIN Things_DeviceMetric dm ON dm.MetricId = m.MetricId
		SET m.MappedCode = CONCAT(@Prefix, m.MetricCode)
		WHERE dm.DeviceId = @DeviceId;
		]]>
	</script>
</command>
```

### 审查清单

完成 `.mapping` 修改前：

- 保持 XML 命名空间精确为 `http://schemas.zongsoft.com/data`。
- 编辑项目映射文件或 XML 示例时使用 Tab 缩进。
- 确认每个主键成员都有对应的标量属性。
- 对主键、必填字段和使用序号的属性设置 `nullable="false"`。
- 文本字段添加 `length`，小数字段添加 `precision` 和 `scale`。
- 优先沿用周边模块已有的 `varchar`/`nvarchar` 约定。
- 确保每个 `complexProperty` 至少有一个 `link`，并且 anchor/port 都指向真实属性。
- 集合导航使用 `multiplicity="*"`；只有必需的单值导航才使用 `!`。
- 驱动名称与附近文件保持一致（历史上同时出现过 `MySql`、`MySQL` 等，按本地项目写法匹配）。
- 不要引入 `Zongsoft.Data.xsd` 之外的属性，即使附近旧文件中出现过。
