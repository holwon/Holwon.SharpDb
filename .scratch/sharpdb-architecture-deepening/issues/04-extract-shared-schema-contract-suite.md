# 04: 提取共享 schema 契约 suite

**What to build:** SQLite、MySQL、MariaDB、PostgreSQL 四个测试项目共享同一套 schema 与查询断言，不再各自保存副本：`SharpDb.Provider.Contract` 内提供共享抽象 suite，四个引擎测试项目各继承一次；引擎专属断言与容器夹具留在各自项目，Oracle、SQL Server、Db2 不受影响。

**Blocked by:** None (can start immediately)

**Status:** ready-for-agent

- [ ] `SharpDb.Provider.Contract` 新增抽象共享 suite，容纳四份副本共有的 7 个测试方法覆盖的 8 条断言（外键 `ON UPDATE`、空字符串与空 blob、NULL 参数、非 ASCII 文本、`EXPLAIN` 返回计划、错误消息点名对象等）
- [ ] SQLite、MySQL、MariaDB、PostgreSQL 四个引擎测试项目各用一个薄子类继承该 suite；四份重复的 `SharedSchemaTests` 副本删除
- [ ] 各引擎 collection、容器夹具与引擎专属断言（如错误消息差异）留在各自测试项目
- [ ] Oracle、SQL Server、Db2 测试项目不继承该 suite，其既有测试不变
- [ ] 共享 schema 种子与 `IContractDatabase` 契约不变
- [ ] 四个引擎测试套件按现有规则通过或跳过（Docker 不可用时跳过）；解决方案可编译
