# 05: 迁移 MariaDB Provider 到共享内省 module

**What to build:** MariaDB Provider 改用 `SharpDb.Provider.Shared` 提供内省编排、行分组、action 词表、文本归一与连接打开失败释放；MariaDB 自己的内省 SQL 与引擎事实留在 MariaDB 项目（ADR 0018），对外仍返回与今天相同的 Schema model，重复私有实现删除。

**Blocked by:** 01 (共享内省 module 与 MySQL 迁移)

**Status:** ready-for-agent

- [ ] MariaDB Provider 显式实现 `IDatabaseProvider` 全部成员，并将 SQL 与引擎事实组成 introspection 类型交入共享 module
- [ ] MariaDB 的内省 SQL 留在 MariaDB 项目，不与 MySQL 共用
- [ ] 已迁入共享 module 的重复私有实现从 MariaDB Provider 删除
- [ ] `IDatabaseProvider`、`SharpDb.Abstractions`、Core 不改；MariaDB 的只读连接方式与 Policy 不变
- [ ] MariaDB 既有测试与契约套件保持通过（Docker 不可用时按现有规则跳过）
