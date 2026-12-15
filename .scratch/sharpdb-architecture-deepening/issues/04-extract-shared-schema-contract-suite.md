# 04: 提取共享 schema 契约 suite

**What to build:** SQLite、MySQL、MariaDB、PostgreSQL 四个测试项目共享同一套 schema 与查询断言，不再各自保存副本：`SharpDb.Provider.Contract` 内提供共享抽象 suite，四个引擎测试项目各继承一次；引擎专属断言与容器夹具留在各自项目，Oracle、SQL Server、Db2 不受影响。

**Blocked by:** None (can start immediately)

**Status:** resolved

- [x] `SharpDb.Provider.Contract` 新增抽象共享 suite，容纳四份副本共有的 7 个测试方法（覆盖 8 条断言）（外键 `ON UPDATE`、空字符串与空 blob、NULL 参数、非 ASCII 文本、`EXPLAIN` 返回计划、错误消息点名对象等）
- [x] SQLite、MySQL、MariaDB、PostgreSQL 四个引擎测试项目各用一个薄子类继承该 suite；四份重复的 `SharedSchemaTests` 副本删除
- [x] 各引擎 collection、容器夹具与引擎专属断言（如错误消息差异）留在各自测试项目
- [x] Oracle、SQL Server、Db2 测试项目不继承该 suite，其既有测试不变
- [x] 共享 schema 种子与 `IContractDatabase` 契约不变
- [x] 四个引擎测试套件按现有规则通过或跳过（Docker 不可用时跳过）；解决方案可编译

## Comments

**2026-12-15 · resolved · commit `c6e849d`（实现）+ `1864047`（合并）+ `5288612`（审查修复）**

`SharpDb.Provider.Contract` 新增 `SharedSchemaContractSuite` 抽象 suite，含 7 个测试方法、覆盖 8 条断言；SQLite、MySQL、MariaDB、PostgreSQL 四个引擎测试项目各以薄子类继承一次，四份重复的 `SharedSchemaTests` 副本删除；各引擎 collection、容器夹具与引擎专属断言保留，共享 schema 种子与 `IContractDatabase` 契约不变，DB2/Oracle/MsSql 测试项目未受影响。
