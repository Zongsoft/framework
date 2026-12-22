## 概述

本目录遵循 [../AGENTS.md](../AGENTS.md)。每个子目录是独立数据库驱动，负责提供程序连接、SQL 方言、绑定、导入和驱动插件产物。

## 工作边界

- 先判断行为是通用引擎契约还是单一数据库差异；单一差异不得下沉到公共接口。
- 沿用目标驱动现有 StatementBuilder、Visitor、Binder、Slotter 和 Importer 扩展方式。
- 通用第三方包版本由根 `Directory.Packages.props` 管理。各驱动在 `.csproj` 的 Release 包引用中用 `VersionOverride` 分别声明 `Zongsoft.Core` 和 `Zongsoft.Data` 的最低兼容版本。驱动专用包和数据库提供程序包也使用 `VersionOverride`。按目标框架分析传递依赖冲突。
- 驱动插件、部署文件、连接设置和 README 必须与实现保持一致。
- SQLite、DuckDB 为进程内数据库；其它驱动测试通常需要对应 `*-pod.yaml` 或外部数据库，运行前动态确认。

- 数据库扩展点使用异步契约，逐行导入须传递 MemberValue.Target；提供程序同步边界和 TDengine 私有适配器的所有权见 [数据引擎技能](../SKILL.md#驱动异步边界)。

- 输入枚举器、写入器和复制流按各驱动的所有权顺序释放。覆盖输入失败、释放失败和两者同时发生的用例，保留原始异常及其顺序，同一异常实例只记录一次。

## 验证

- 构建目标驱动的 `.slnx`，再运行其 `test` 项目；不要默认运行所有数据库集成测试。
- 仅运行离线配置或 SDK 替身测试时使用明确的类过滤器；同一测试项目还包含真实数据库用例，不能无过滤器运行。
- 数据库服务 Running 不等于 Ready，应先探测连接，并为失败测试设置合理超时。使用容器的六个驱动通过 `*-pod.start.cmd` 调用[公共启动脚本](Start-TestPod.cmd)，初始化逻辑放在各自的 `test/script/init.sh`。不要直接替换同名 Pod，具体约束见[数据引擎技能](../SKILL.md)。
- 真实数据库测试须显式设置 `ZONGSOFT_DATA_TESTS=1`，并分别记录 net10.0、net11.0 结果；未开启开关的提前返回不能作为数据库通过证据。跳过数按测试结果条目的 NotExecuted 统计，不能只读取 TRX 汇总 Counters.notExecuted。
- 变更通用行为时先验证 Data/Core，再抽取至少一个相关驱动做回归。
