# 09: 迁移 Db2 Provider 到共享内省 module

**What to build:** Db2 Provider 改用共享内省 module，保留其 `SYSCAT` 查询、表名参数按位置绑定、名称折叠、字母 action 码表等引擎事实；对外 Schema model 不变，重复私有实现删除。

**Blocked by:** 01 (共享内省 module 与 MySQL 迁移)

**Status:** resolved

- [x] Db2 Provider 显式实现 `IDatabaseProvider` 全部成员，并将 SQL 与引擎事实组成 introspection 类型交入共享 module
- [x] Db2 内省 SQL、表名参数按位置绑定（每个 `?` 配一个参数）与引擎事实留在 Db2 项目
- [x] 已迁入共享 module 的重复私有实现从 Db2 Provider 删除
- [x] `IDatabaseProvider`、`SharpDb.Abstractions`、Core 不改；Policy 与只读连接方式不变
- [x] Db2 既有测试与契约套件保持通过（手动 Db2 容器未运行或 Docker 不可用时按现有规则跳过）

## Comments

**2026-12-15 · resolved · commit `3d8e388`（实现）+ `d0e20e0`（合并）+ `5288612`（审查修复）**

Db2 Provider 接入共享内省 module，显式实现 `IDatabaseProvider` 全部成员；保留 `SYSCAT` 查询、表名参数按位置绑定、名称折叠、字母 action 码表等引擎事实及内省 SQL 在 Db2 项目，重复私有实现删除；`IDatabaseProvider`、`SharpDb.Abstractions`、Core、Policy 与只读连接方式未改。

基线说明：Db2 查询契约套件 19/19 通过；`SharpDb.Provider.Db2.Tests` 中存在 12 个既有的 `DeclaredType` `InvalidCastException`（`GetInt32`）失败，这些问题在 `main` 上原样存在，与本次迁移无关，本次迁移未引入新的失败。
