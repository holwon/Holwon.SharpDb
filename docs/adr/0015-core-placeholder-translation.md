# Core 按方言扫描、改写并绑定占位符

用户 SQL 里的 `@name` 在执行前由 Core 的 `StatementBinding` 统一处理：同一次词法扫描完成未绑定占位符检查、marker 改写与按出现顺序排列的参数列表。Provider 只通过 `ReadOnlyPolicy.Dialect` 贡献方言值，`IDatabaseProvider` 没有“改写语句”成员。

反直觉之处在于：把占位符拼进 SQL 看起来是 Provider 的事——只有 Provider 知道自己的引擎怎么写占位符。但 **Provider 不在执行路径上**：它是 `IDatabaseProvider`，看不到用户语句，也碰不到 Core 建的命令。要在 Provider 里做这件事，就得往接口加成员，那正是 ADR 0003/0013 反对的形态。分工因此是：**Provider 贡献方言这个值，Core 用这个值决定改写与绑定**，与 ADR 0013 的“策略是数据、算法在 Core”同形。

## 各引擎的写法

| 方言 | 引擎 | 交给 Driver 的语句 | 参数绑定 |
|---|---|---|---|
| `Oracle` | Oracle | `@name` → `:name` | 命名参数 `:name` |
| `Db2` | Db2 LUW | `@name` → `?` | 位置参数，按占位符出现顺序排列；同一名字出现多次就展开成多个值 |
| 其余 | MySQL、MariaDB、SQLite、PostgreSQL、SQL Server | 逐字节原样 | 命名参数 `@name` |

实测：`SELECT @id FROM dual` 在 Oracle 上报 `ORA-00936`（缺失表达式），`BindByName` 无论 true/false 都一样；Oracle 的占位符**是 `:name`**，这是语法而非绑定选项，`@` 在 Oracle SQL 里根本不是占位符标记。Db2 驱动（`Net.IBM.Data.Db2`）只接受 `?` 位置参数，`:name` 与 `@name` 在绑定阶段都报 `SQL0313N`（ADR 0019）。

## 词法扫描

扫描器跳过字符串字面量、引号标识符与注释，所以：

- 字符串字面量里的 `@id` 是**数据**，不动。
- 引号标识符里的 `@id` 是**名字**，不动。
- 注释里的 `@id` 是**散文**，不动。
- `t@dblink` 里的 `@dblink` 仍被识别为占位符 → 走“未绑定占位符”的拒绝路径。**拒绝是对的**：dblink 会去摸另一个数据库，违背 `use-cases.md` 的意图。

一次扫描同时产出改写后的语句与占位符序列：未绑定检查按名字匹配（忽略大小写），Db2 的有序参数列表直接由该序列查调用方传入的值得到，重复名字按出现次数展开。绑定不再依赖调用方参数字典的枚举顺序。

## 方言声明

`SqlDialect` 枚举住在 `SharpDb.Abstractions`，作为 Provider 贡献的策略数据（ADR 0013）；Core 内的 `DialectDeclaration` 用一份按方言声明的数据同时决定解析器方言与占位符处理方式，`ReadOnlyGuard` 与 `StatementBinding` 共用它。声明里 Oracle 与 Db2 映射到 `GenericDialect`（本仓库锁的 `SqlParserCS 0.6.5` 没有这两种方言）：实测通用方言能读 Oracle 常用只读 SQL 的绝大多数，代价是一批**误拒**（功能损失，安全无损，ADR 0005）。不升级到 `0.6.6-release0000`——实测其 `OracleDialect` 不修 `MINUS`/`CONNECT BY`/`(+)` 且带回归。

## 代价与边界

- Oracle 与 Db2 之外，语句逐字节原样交给 Driver。
- 无占位符的语句原样返回，不重新分配字符串。
- 这是 Core 唯一一处因新引擎而改的执行路径逻辑；除 `SqlDialect` 枚举与 Core 内方言声明外，新增引擎不需要改别的执行路径代码。
