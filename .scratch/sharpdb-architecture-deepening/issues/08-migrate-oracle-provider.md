# 08: 迁移 Oracle Provider 到共享内省 module

**What to build:** Oracle Provider 改用共享内省 module，保留其名称折叠、声明类型、默认值、外键 action 规则（包括缺少 `ON UPDATE`）等引擎事实；对外 Schema model 不变，重复私有实现删除。

**Blocked by:** 01 (共享内省 module 与 MySQL 迁移)

**Status:** ready-for-agent

- [ ] Oracle Provider 显式实现 `IDatabaseProvider` 全部成员，并将 SQL 与引擎事实组成 introspection 类型交入共享 module
- [ ] Oracle 内省 SQL 与引擎事实留在 Oracle 项目
- [ ] 已迁入共享 module 的重复私有实现从 Oracle Provider 删除
- [ ] `IDatabaseProvider`、`SharpDb.Abstractions`、Core 不改；Policy 与只读连接方式不变
- [ ] Oracle 既有测试与契约套件保持通过（Docker 不可用时按现有规则跳过）
