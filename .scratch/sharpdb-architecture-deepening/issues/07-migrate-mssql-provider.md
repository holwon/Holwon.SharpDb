# 07: 迁移 SQL Server Provider 到共享内省 module

**What to build:** SQL Server Provider 改用共享内省 module，保留其声明类型重组、注释读取、外键 action 描述映射等引擎事实；对外 Schema model 不变，重复私有实现删除。

**Blocked by:** 01 (共享内省 module 与 MySQL 迁移)

**Status:** resolved

- [x] SQL Server Provider 显式实现 `IDatabaseProvider` 全部成员，并将 SQL 与引擎事实组成 introspection 类型交入共享 module
- [x] SQL Server 内省 SQL 与引擎事实留在 SQL Server 项目
- [x] 已迁入共享 module 的重复私有实现从 SQL Server Provider 删除
- [x] `IDatabaseProvider`、`SharpDb.Abstractions`、Core 不改；Policy 与只读连接方式不变
- [x] SQL Server 既有测试与契约套件保持通过（Docker 不可用时按现有规则跳过）

## Comments

**2026-12-15 · resolved · commit `471c333`（实现）+ `799adee`（合并）+ `5288612`（审查修复）**

SQL Server Provider 接入共享内省 module，显式实现 `IDatabaseProvider` 全部成员；保留声明类型重组、注释读取、外键 action 描述映射等引擎事实及内省 SQL 在 SQL Server 项目，重复私有实现删除；`IDatabaseProvider`、`SharpDb.Abstractions`、Core、Policy 与只读连接方式未改。
