# 09: 迁移 Db2 Provider 到共享内省 module

**What to build:** Db2 Provider 改用共享内省 module，保留其 `SYSCAT` 查询、表名参数按位置绑定、名称折叠、字母 action 码表等引擎事实；对外 Schema model 不变，重复私有实现删除。

**Blocked by:** 01 (共享内省 module 与 MySQL 迁移)

**Status:** ready-for-agent

- [ ] Db2 Provider 显式实现 `IDatabaseProvider` 全部成员，并将 SQL 与引擎事实组成 introspection 类型交入共享 module
- [ ] Db2 内省 SQL、表名参数按位置绑定（每个 `?` 配一个参数）与引擎事实留在 Db2 项目
- [ ] 已迁入共享 module 的重复私有实现从 Db2 Provider 删除
- [ ] `IDatabaseProvider`、`SharpDb.Abstractions`、Core 不改；Policy 与只读连接方式不变
- [ ] Db2 既有测试与契约套件保持通过（手动 Db2 容器未运行或 Docker 不可用时按现有规则跳过）
