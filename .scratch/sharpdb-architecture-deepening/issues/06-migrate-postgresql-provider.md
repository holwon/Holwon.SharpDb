# 06: 迁移 PostgreSQL Provider 到共享内省 module

**What to build:** PostgreSQL Provider 改用共享内省 module，保留其按 OID 查对象、声明类型、注释、identity 与默认值判定等引擎事实；对外 Schema model 不变，重复私有实现删除。

**Blocked by:** 01 (共享内省 module 与 MySQL 迁移)

**Status:** ready-for-agent

- [ ] PostgreSQL Provider 显式实现 `IDatabaseProvider` 全部成员，并将 SQL 与引擎事实组成 introspection 类型交入共享 module
- [ ] PostgreSQL 内省 SQL 与引擎事实留在 PostgreSQL 项目
- [ ] 已迁入共享 module 的重复私有实现从 PostgreSQL Provider 删除
- [ ] `IDatabaseProvider`、`SharpDb.Abstractions`、Core 不改；Policy 与只读连接方式不变
- [ ] PostgreSQL 既有测试与契约套件保持通过（Docker 不可用时按现有规则跳过）
