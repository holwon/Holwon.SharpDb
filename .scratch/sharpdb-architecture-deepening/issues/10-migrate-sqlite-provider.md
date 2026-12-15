# 10: 迁移 SQLite Provider 到共享内省 module

**What to build:** SQLite Provider 改用共享内省 module，保留其基于 PRAGMA 的内省、列与主键合并读取、外键名字合成与隐式引用列、默认值与自增判定等引擎事实；对外 Schema model 不变，重复私有实现删除。

**Blocked by:** 01 (共享内省 module 与 MySQL 迁移)

**Status:** resolved

- [x] SQLite Provider 显式实现 `IDatabaseProvider` 全部成员，并将 SQL 与引擎事实组成 introspection 类型交入共享 module
- [x] SQLite 内省 SQL 与引擎事实留在 SQLite 项目（PRAGMA、列与主键合并、外键合成等差异保留）
- [x] 已迁入共享 module 的重复私有实现从 SQLite Provider 删除
- [x] `IDatabaseProvider`、`SharpDb.Abstractions`、Core 不改；Policy 与只读连接方式（连接串 `Mode=ReadOnly`）不变
- [x] SQLite 既有测试（含无需 Docker 的临时文件数据库测试）与契约套件保持通过

## Comments

**2026-12-15 · resolved · commit `789fddd`（实现）+ `2c025b8`（合并）+ `5288612`（审查修复）**

SQLite Provider 接入共享内省 module，显式实现 `IDatabaseProvider` 全部成员；保留基于 PRAGMA 的内省、列与主键合并的自定义读取、外键名字合成与隐式引用列、两步索引读取、默认值与自增判定等引擎事实及内省 SQL 在 SQLite 项目，重复私有实现删除；`IDatabaseProvider`、`SharpDb.Abstractions`、Core、Policy 与只读连接方式（连接串 `Mode=ReadOnly`）未改。
