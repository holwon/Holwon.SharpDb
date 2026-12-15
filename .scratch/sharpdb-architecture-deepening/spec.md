Labels: ready-for-agent

# sharpdb-architecture-deepening: Provider 共享内省、Tool 失败 seam 与占位符绑定

## Problem Statement

SharpDb 当前有四类结构性摩擦，各自对维护者或 AI 客户端造成可见后果：

1. **内省实现复制七份。** 七个 Provider 各自实现几乎相同的查对象、列/主键/外键/索引读取、外键与索引分组、Action 文本解码、注释归一与连接打开失败释放脚手架。Provider 实现合计 3693 行，其中约 1500 行是引擎无关重复：修复一个映射缺陷要改七处，新增一种数据库还要再抄一遍；映射与分组的真实入口藏在重复的调用代码里，现有单元测试只覆盖零散纯函数。
2. **Schema Tool 的失败会穿透成 SDK 泛化文案。** `QueryTools` 把 `DbException`、驱动 `InvalidOperationException` 与超时翻译成 `IsError` 结果；`SchemaTools` 没有捕获。数据库在调用中失败时，异常穿透到 SDK，AI 客户端只收到固定的泛化句，看不到原因与可操作信息，违背 ADR 0010。两个 Tool 类还各复制一份连接串检查与打开连接逻辑，日志只存在于 `QueryTools`。
3. **Db2 的位置参数绑定依赖隐式顺序。** 占位符的扫描、改写与绑定分散在三个 module：扫描负责找未绑定名，改写把 `@name` 改成 `?` 并丢弃名字，绑定按调用方参数字典的枚举顺序添加命名参数。Db2 驱动只按位置绑定 `?`，多参数顺序与 SQL 中占位符出现顺序不一致时会错绑，同一占位符出现多次会变成多个 `?` 却只有一个参数值。共享契约只覆盖单参数，这个 seam 没有行为测试兜底。
4. **共享 schema 断言复制四份。** SQLite、MySQL、MariaDB、PostgreSQL 四个测试项目各保存同一组 7 个测试方法（覆盖 8 条断言），逐行比对只剩类名与注释不同（每份约 158 行）；共享预期一变要改四到六个文件，副本会独立漂移。容器夹具与 collection 也随引擎复制。

候选 5（集中 Host 装配与 Provider 注册）经评估后搁置：`StartupContractTests` 的七个类型名属于规格断言；`QueryTool.For` 与 `McpSurfaceTests` 使用各自的测试配置与 stub，共享生产装配会把七个 Driver 带入测试项目。

## Solution

1. **Provider 侧共享 implementation。** 新建内部 implementation 项目 `SharpDb.Provider.Shared`，由七个 Provider 项目引用。Provider 仍显式实现 `IDatabaseProvider`（成员不变），每个引擎只交内省 SQL 与引擎事实；共享 module 拥有内省编排、行分组、标准 action 词表、文本归一与连接打开失败释放。
2. **Tool 执行 seam。** Core 的 MCP 表面引入一个共享 Tool 执行 module，四个 Tool 共用每次调用的连接生命周期、失败翻译（超时、`DbException`、驱动 `InvalidOperationException`，排除 `ObjectDisposedException`）、日志与结果封装。Schema Tools 的失败改为 `IsError` 结果，并补齐失败路径测试。
3. **占位符与绑定合一。** Core 的执行层把占位符扫描、未绑定检查、方言改写与有序参数绑定合并为 `StatementBinding`，一次扫描同时产出最终语句与按出现顺序排列的参数。解析器方言与占位符处理收拢为 Core 内一份按方言声明；Db2 的有序绑定不再依赖调用方字典顺序，并补多参数与重复占位符的契约测试。
4. **共享 schema 测试 suite。** 把四份共享 schema 断言提为 `SharpDb.Provider.Contract` 内的共享抽象 suite，由 SQLite、MySQL、MariaDB、PostgreSQL 四个测试项目各继承一次；容器夹具与引擎专属断言留在原项目。
5. **决策记录。** 新增 ADR 0021；直接更新 ADR 0015 与 ADR 0019，不保留修订记录。

## User Stories

### AI 客户端（MCP 客户端）

1. As an AI agent calling `list_tables` when the database fails mid-call, I want the failure returned as an error result carrying the database's own message, so that I can diagnose the problem instead of reading a generic SDK sentence.
2. As an AI agent calling `describe_table` when the catalog query is denied, I want the same readable error result as `execute_query`, so that schema tools behave consistently across the surface.
3. As an AI agent calling `list_databases` on a dropped connection, I want the failure logged and reported with the `Database error:` prefix, so that logs and payload agree.
4. As an AI agent, I want schema tool error messages to redact file paths without altering the engine's own wording, so that I can act on the message and no machine path leaks (ADR 0010).
5. As an AI agent, I want a table that does not exist to keep its dedicated message rather than becoming a database error, so that the answer stays specific.
6. As an AI agent on Db2, I want two parameters in a statement to bind to the placeholders in SQL order regardless of key order in my parameters object, so that the query returns the right rows.
7. As an AI agent on Db2, I want a placeholder repeated in one statement to receive the supplied value at each occurrence, so that I do not get a binding error or wrong rows.
8. As an AI agent on Db2, I want a placeholder written inside a string literal, a quoted identifier, or a comment to stay untouched data or prose, so that the rewrite does not corrupt my statement.
9. As an AI agent, I want an unbound placeholder refused by name before any connection opens, so that I can add the missing value (ADR 0010).
10. As an AI agent on Oracle, I want `@name` translated to `:name` exactly as today, so that Oracle queries are unaffected.
11. As an AI agent on MySQL, MariaDB, SQLite, PostgreSQL and SQL Server, I want my statements passed through byte-for-byte with named binding as today, so that nothing changes for those engines.
12. As an AI agent, I want a statement with no placeholder returned unchanged, so that the rewrite stays invisible.
13. As an AI agent, I want timeouts reported as timeouts instead of a driver's wording, so that the message stays consistent.
14. As an AI agent, I want provider introspection (`list_tables`, `describe_table`, `list_databases`) to return the same Schema model output as before, so that the refactor is invisible in payloads.

### 维护者

15. As a maintainer, I want engine-independent introspection orchestration in one shared module, so that a mapping fix reaches all seven Providers at once.
16. As a maintainer adding a new database type, I want to write only the engine's SQL and engine facts, so that I do not copy introspection pipeline code.
17. As a maintainer, I want `IDatabaseProvider` to keep its members unchanged, so that existing Providers, tests and the single seam remain valid (ADR 0003).
18. As a maintainer, I want each engine's introspection SQL to stay inside its Provider, so that MariaDB keeps its independent SQL (ADR 0018).
19. As a maintainer, I want the shared Provider implementation to live in an internal project referenced only by Providers, so that `SharpDb.Abstractions` stays a contract and Schema model project and Core stays database-agnostic (ADR 0004).
20. As a maintainer, I want shared types kept internal with visibility for Providers and tests, so that the shared library does not become a public contract.
21. As a maintainer, I want connection-open failure disposal in the shared module, so that every engine disposes a failed connection the same way.
22. As a maintainer, I want engine facts (name folding, declared type text, referential action codes, row mapping) in a per-engine introspection module, so that the differences stay easy to find.
23. As a maintainer, I want one shared Tool execution module to own connection lifecycle, failure translation, logging and result wrapping, so that all four tools report failures the same way.
24. As a maintainer, I want `ObjectDisposedException` to remain outside the failure translation, so that a wiring defect surfaces loudly instead of becoming a user-facing database failure.
25. As a maintainer, I want the Tool classes to stay thin payload mappers, so that reading one Tool tells me its contract and payload shape without re-learning error handling.
26. As a maintainer, I want placeholder scanning, unbound check, marker rewrite and ordered binding in one module, so that the same scan decides both rewrite positions and parameter order.
27. As a maintainer, I want parser dialect and placeholder handling derived from one Core-side dialect declaration, so that adding a dialect is a single edit in Core.
28. As a maintainer, I want `SqlDialect` to remain Policy data in Abstractions with no statement-rewrite member on `IDatabaseProvider`, so that ADR 0013 holds.
29. As a maintainer, I want the shared schema assertions for the four capable engines in one abstract suite, so that a shared expectation changes once.
30. As a maintainer, I want container fixtures to remain per engine, so that Testcontainers types and engine startup details stay out of the shared contract project.
31. As a maintainer, I want the four engine test projects to keep their engine-specific assertions, so that local behaviours stay pinned where they belong.
32. As a maintainer, I want the Db2 multi-parameter and repeated-placeholder behaviour verified against a real Db2 container, so that the positional binding fix is measured rather than inferred.

### 测试作者与未来读者

33. As a test author, I want to exercise the shared introspection module with a fake `DbDataReader`, so that mapping and grouping edge cases are verified without a database.
34. As a test author, I want all Provider behaviour asserted through `IDatabaseProvider` and `IContractDatabase`, so that the refactor is checked at the highest existing seam.
35. As a test author, I want Tool failure paths asserted through the in-process MCP surface, so that the `CallToolResult` an AI client receives is the assertion target.
36. As a test author, I want `StatementBinding` tested at its interface for scan, unbound refusal, rewrite, ordering and repeated placeholders, so that the old helper-level tests are replaced rather than layered.
37. As a future reader, I want ADR 0021 to record why the shared implementation is a separate internal project and which alternatives were rejected, so that the structure is not simplified back into Abstractions or an abstract base class.
38. As a future reader, I want ADR 0015 and ADR 0019 to describe `StatementBinding` and ordered Db2 binding directly, so that the docs match the code without obsolete amendments.
39. As a future reader, I want no new domain term invented for these internal modules, so that `GLOSSARY.md` stays a glossary of the domain.

## Implementation Decisions

### 范围

- 本次实现四个候选：候选 1（Provider 共享内省 module）、候选 2（Tool 失败与连接 seam）、候选 3（`StatementBinding`）、候选 4（共享 schema 测试 suite）。
- 候选 5（集中 Host 装配与 Provider 注册）搁置，不进入本次实现。
- 不新增领域术语，`GLOSSARY.md` 保持不变。

### 候选 1：Provider 侧共享 implementation

- 新建内部 implementation 项目 `SharpDb.Provider.Shared`，由七个 Provider 项目引用。它只引用 `SharpDb.Abstractions` 与 BCL 的 `System.Data.Common`，不引用 Core、Host 或任何 Driver；`IsPackable` 保持仓库默认的 false。
- 共享项目的类型保持 `internal`，通过 `InternalsVisibleTo` 开放给七个 Provider 程序集与新的共享测试程序集。
- 采用组合式分工：每个 Provider 继续显式实现 `IDatabaseProvider`，保留 `Type`、`Policy`、`CreateReadOnlyConnectionAsync` 与三个内省入口。每个引擎增加一个 introspection 类型，保存该引擎的内省 SQL 与引擎事实（对象查找与列行映射、名称折叠、声明类型文本、referential action 码表、表名参数绑定方式）。Provider 把这份事实交给共享内省 module。
- 共享 module 拥有：列表与数据库读取循环、找对象、列/主键/外键/索引四项读取、外键与索引分组、标准 action 文本词表、注释与空文本归一、连接打开失败释放、Schema model 组装。
- `IDatabaseProvider` 的成员与语义保持不变；各引擎 SQL 继续归各自 Provider（ADR 0018）；Core 不引用 Driver、Provider 或共享项目（ADR 0004）。
- 被拒绝的方案记录在 ADR 0021：放进 `SharpDb.Abstractions`、抽象基类模板方法、只共享静态 helper、源文件链接。

### 候选 2：Tool 执行 module

- Core 的 MCP 表面设一个共享 Tool 执行 module，四个 Tool 都经它处理每次调用：打开并释放连接、执行操作、失败翻译、warning 日志、`CallToolResult` 封装。
- 失败翻译统一覆盖：`QueryTimedOutException` 转超时文案；`DbException` 加 `Database error: ` 前缀并做路径脱敏；`InvalidOperationException`（排除 `ObjectDisposedException`）按数据库失败返回。
- Guard 拒绝与未绑定占位符的拒绝发生在打开连接之前，同样经共享失败路径产出并记录日志；`describe_table` 的表不存在保持专用业务失败文案。
- Tool 类只负责从 Provider 或执行结果构造 payload；连接打开、释放、连接串前置检查与日志不在 Tool 类里各存一份。
- `ObjectDisposedException` 保持不捕获，让本仓库自身的释放缺陷直接暴露。
- ADR 0010 对所有四个 Tool 生效：业务失败以 `IsError` 结果返回，异常不穿过 Tool 边界。

### 候选 3：StatementBinding

- Core 的执行层设 `StatementBinding` module，同一次词法扫描完成：找未绑定占位符、按方言改写 marker、按占位符出现顺序生成参数列表。
- 占位符语义保持：字符串字面量、引号标识符与注释里的 `@name` 不动；未绑定检查按名字忽略大小写；`t@dblink` 里的 `@dblink` 仍按占位符处理并走未绑定拒绝路径；无占位符语句原样返回。
- 方言行为：Oracle 把 `@name` 改写为 `:name`，命名绑定；Db2 把 `@name` 改写为 `?`，参数值按占位符出现顺序排列，同名占位符每出现一次就展开一个值；其余方言（Generic 覆盖 MySQL、MariaDB、SQLite；PostgreSql；MsSql）语句逐字节原样，命名绑定保持现状。
- 绑定顺序由扫描结果与调用方传入的值决定，与参数字典枚举顺序无关。
- 解析器方言与占位符处理合并为 Core 内一份按方言声明的数据；`ReadOnlyGuard` 的解析器方言映射与 `StatementBinding` 的改写和绑定共用它。`SqlDialect` 枚举留在 Abstractions 作为 Policy 数据，Abstractions 不引用 parser。
- 原 `ParameterPlaceholders` 与 `PlaceholderTranslation` 两个 module 被 `StatementBinding` 吸收；它们直接的单元测试由 `StatementBinding` interface 上的测试替代。
- `IDatabaseProvider` 不增加改写语句的成员；Provider 仍只贡献方言值（ADR 0013、ADR 0015）。

### 候选 4：共享 schema 测试 suite

- 把 SQLite、MySQL、MariaDB、PostgreSQL 四份近乎相同的 `SharedSchemaTests` 提取为 `SharpDb.Provider.Contract` 内的共享抽象 suite，由这四个引擎测试项目各继承一次。
- 共享 suite 断言四个引擎都能满足、而 Oracle 不能满足的那组行为：外键 `ON UPDATE`、空字符串与空 blob、NULL 参数、非 ASCII 文本、`EXPLAIN` 返回计划、错误消息点名对象等。Oracle、SQL Server、Db2 不继承这个 suite；SQL Server 与 Db2 的语法能力差异继续留在各自引擎测试。
- 容器夹具（Testcontainers 与手动 Docker 管理）、各引擎 collection 与引擎专属断言留在原项目；本次不提取容器夹具基类。
- 共享 schema 种子与 `IContractDatabase` 契约保持不变。

### 文档

- 新增 ADR 0021，记录 Provider 侧共享 implementation 项目、分工、不变量与被拒绝的方案。
- 直接更新 ADR 0015 与 ADR 0019，使它们描述 `StatementBinding`、有序绑定与当前所有方言的实际行为；按用户要求不保留修订记录。
- README、`GLOSSARY.md`、use-cases 文档不改。

## Testing Decisions

### 好测试的判准

- 只断言外部可观察行为：Tool 返回的 `CallToolResult` 与 payload、Provider 返回的 `TableInfo` / `TableSchema` / `QueryResult`、错误文案与错误标记；不断言内部 SQL 或私有方法调用。
- 依赖引擎物理语义的行为跑在真实数据库契约套件上；纯映射、分组与占位符逻辑用无数据库的单元测试，断言输入到输出的结果。
- 测试覆盖本次改动会破坏的边界：映射与分组顺序、重复与外键 action、失败翻译的文案与前缀、占位符顺序与重复展开、改写跳过引号与注释。

### 测试 seam 与模块

1. **`IDatabaseProvider` + `IContractDatabase`（既有最高 seam，契约不变）**
   - `ProviderContractSuite` 与 `QueryContractSuite` 继续对七个引擎运行，验证候选 1 重构后内省输出与查询结果不回归。
   - `QueryContractSuite` 新增两类断言：语句含两个参数且参数对象键顺序与 SQL 顺序不同时结果正确；同一占位符在语句中出现两次时结果正确。只有所有引擎共同满足的断言放共享 suite，引擎特性差异留在各自项目。
   - 共享 schema 测试套件放在 `SharpDb.Provider.Contract`，由 SQLite、MySQL、MariaDB、PostgreSQL 继承；沿用现有 `ProviderContractSuite` / `QueryContractSuite` 的抽象 suite 模式。
2. **MCP Tool 表面（既有最高 seam，接口不变）**
   - 通过 in-process `McpClient` 与可注入失败的 `StubDatabaseProvider` 覆盖四个 Tool：连接失败或目录查询抛 `DbException`、驱动抛 `InvalidOperationException` 时返回 `IsError` 且带 `Database error:` 前缀；路径脱敏；超时文案；`ObjectDisposedException` 不被吞掉。
   - 先例：`McpSurfaceTests` 的工具列举、payload 形状与错误结果断言。
3. **`SharpDb.Provider.Shared` 内部 interface（新增内部 seam）**
   - 新测试项目 `SharpDb.Provider.Shared.Tests` 通过 `InternalsVisibleTo` 访问共享 module，用假 `DbDataReader` 覆盖列行映射、外键与索引分组、action 词表解码、注释与空文本归一、连接打开失败时释放连接。
   - 先例：`Core.Tests` 的纯函数测试与 `StubDatabaseProvider` 的测试替身风格。
4. **`StatementBinding` interface（替换既有内部 seam）**
   - `Core.Tests` 中把 `ParameterPlaceholdersTests` 与 `PlaceholderTranslationTests` 替换为围绕 `StatementBinding` 的测试：扫描跳过字符串、引号标识符与注释；未绑定拒绝（忽略大小写）；Oracle 冒号改写；Db2 `?` 与出现顺序；同名占位符展开；其余方言原样；无占位符原样返回。
   - 不再保留针对被吸收的两个旧 module 的独立测试。
5. **真实 Db2 验证**
   - 用现有 Db2 契约套件（手动 Docker 容器，不可用时跳过）验证多参数与重复占位符修复。本机 Docker 可用但 Db2 容器当前未运行；实施时启动容器运行。若容器不可用，单元测试覆盖 `StatementBinding` 的顺序与展开逻辑，真实 Db2 断言保留为可跳过契约测试。

## Out of Scope

- 候选 5：集中 Host 装配与 Provider 注册。
- 抽取 Testcontainers 容器夹具基类。
- 把共享 schema suite 扩给 Oracle、SQL Server 或 Db2，或改写它们的引擎能力测试。
- 修改 Guard 的许可清单、Policy 的 denied functions、`SqlDialect` 枚举值或 parser 版本。
- 新增数据库类型、升级 Driver 或 NuGet 包、修改分发形态、包 ID 或命令名。
- 修改 Tool description、README、`GLOSSARY.md` 或 use-cases 文档。
- 引入新的第三方依赖或分析器。
- 性能基准或性能优化。

## Further Notes

- ADR 0021 为本次新增；ADR 0015 与 ADR 0019 已直接更新，未保留修订记录。
- Db2 多参数错绑目前由驱动按位置绑定的事实与当前命名参数绑定代码推断，尚未在真实 Db2 上实测。实施时先启动 Db2 容器，用新契约断言确认改动前后的行为。
- 候选 5 的搁置理由：`StartupContractTests` 的七类型名清单属于规格断言；`QueryTool.For` 与 `McpSurfaceTests` 使用测试专用配置、stub 与 in-process 传输，与生产装配共享会把七个 Driver 带入测试项目。
- 本轮四个候选的决策来自 grilling 第 1 轮：组合式共享实现、共享 module 吸收全部引擎无关内省机械、统一 Tool 失败路径、合并占位符扫描改写绑定并统一 Core 方言声明、只提取共享测试 suite。
