# 01: 共享内省 module 与 MySQL 迁移

**What to build:** 七个 Provider 共用的内部内省实现落地在 `SharpDb.Provider.Shared`，并由 MySQL Provider 作为第一个使用者端到端接入：`list_tables`、`describe_table`、`list_databases` 仍通过 `IDatabaseProvider` 返回与今天相同的 Schema model，而内省编排、行分组、action 词表、文本归一与连接打开失败释放已从 MySQL Provider 移到共享 module。新增共享测试项目用假 `DbDataReader` 验证这些共享行为。`SharpDb.Abstractions`、Core、Host 均不改。

**Blocked by:** None (can start immediately)

**Status:** resolved

- [x] 新建内部项目 `SharpDb.Provider.Shared`，只引用 `SharpDb.Abstractions` 与 `System.Data.Common`，不引用 Core、Host 或任何 Driver，`IsPackable` 保持 false
- [x] 共享项目类型保持 `internal`，通过 `InternalsVisibleTo` 开放给七个 Provider 程序集与共享测试项目
- [x] 共享 module 以组合方式接受每个引擎交入的内省 SQL 与引擎事实（对象查找与列行映射、名称折叠、声明类型文本、referential action 码表、表名参数绑定方式）
- [x] 共享 module 拥有：列表与数据库读取循环、找对象、列/主键/外键/索引四项读取、外键与索引分组、标准 action 文本词表、注释与空文本归一、连接打开失败释放、Schema model 组装
- [x] MySQL Provider 继续显式实现 `IDatabaseProvider` 全部成员；`IDatabaseProvider` 与 `SharpDb.Abstractions` 不改；MySQL 的内省 SQL 留在 MySQL 项目；新增 MySQL 的 introspection 类型承载 SQL 与引擎事实
- [x] MySQL Provider 删除已迁入共享 module 的重复私有实现
- [x] 新建共享测试项目并在解决方案中登记，用假 `DbDataReader` 覆盖列行映射、外键与索引分组、action 词表解码、注释与空文本归一、连接打开失败释放连接
- [x] MySQL 既有测试与契约套件保持通过（Docker 不可用时按现有规则跳过）；解决方案可编译
- [x] ADR 0021 与 ADR 0003/0004/0018 的不变量保持成立

## Comments

**2026-12-15 · resolved · commit `fd5d6a2`（实现）+ `b236ec2`（合并）+ `5288612`（审查修复）**

新建内部项目 `SharpDb.Provider.Shared`（仅引用 `SharpDb.Abstractions` 与 `System.Data.Common`，`IsPackable=false`，类型 `internal` 并通过 `InternalsVisibleTo` 开放给七个 Provider 与共享测试项目）。组合式内省 module 承接列表与数据库读取循环、对象查找、列/主键/外键/索引读取与分组、标准 action 词表、注释与空文本归一、连接打开失败释放及 Schema model 组装；MySQL 作为首个使用者迁移，内省 SQL 留在 MySQL 项目，重复私有实现删除。新增基于假 `DbDataReader` 的共享测试项目并登记进解决方案。ADR 0021 与 ADR 0003/0004/0018 的不变量保持成立。
