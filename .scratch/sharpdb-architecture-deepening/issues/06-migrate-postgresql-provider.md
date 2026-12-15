# 06: 迁移 PostgreSQL Provider 到共享内省 module

**What to build:** PostgreSQL Provider 改用共享内省 module，保留其按 OID 查对象、声明类型、注释、identity 与默认值判定等引擎事实；对外 Schema model 不变，重复私有实现删除。

**Blocked by:** 01 (共享内省 module 与 MySQL 迁移)

**Status:** resolved

- [x] PostgreSQL Provider 显式实现 `IDatabaseProvider` 全部成员，并将 SQL 与引擎事实组成 introspection 类型交入共享 module
- [x] PostgreSQL 内省 SQL 与引擎事实留在 PostgreSQL 项目
- [x] 已迁入共享 module 的重复私有实现从 PostgreSQL Provider 删除
- [x] `IDatabaseProvider`、`SharpDb.Abstractions`、Core 不改；Policy 与只读连接方式不变
- [x] PostgreSQL 既有测试与契约套件保持通过（Docker 不可用时按现有规则跳过）

## Comments

**2026-12-15 · resolved · commit `01eedc2`（实现）+ `bb2b6c4`（合并）+ `5288612`（审查修复）**

PostgreSQL Provider 接入共享内省 module，显式实现 `IDatabaseProvider` 全部成员；保留按 OID 查对象、声明类型、注释、identity 与默认值判定等引擎事实及内省 SQL 在 PostgreSQL 项目，重复私有实现删除；`IDatabaseProvider`、`SharpDb.Abstractions`、Core、Policy 与只读连接方式未改。
