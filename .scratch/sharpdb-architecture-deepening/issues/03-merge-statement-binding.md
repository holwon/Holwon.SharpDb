# 03: 合并占位符扫描、改写与有序绑定为 StatementBinding

**What to build:** Core 用 `StatementBinding` 在同一次词法扫描中完成未绑定占位符检查、按方言改写 marker 与按占位符出现顺序生成参数列表。Oracle 仍改写为 `:name`，Db2 仍改写为 `?` 且参数按出现顺序（同名占位符按出现次数展开），其余方言语句逐字节原样；解析器方言与占位符处理由 Core 内一份按方言声明驱动。真实 Db2 上多参数乱序与重复占位符返回正确结果。

**Blocked by:** None (can start immediately)

**Status:** resolved

- [x] Core 执行层新增 `StatementBinding` module，一次词法扫描产出最终语句与按出现顺序排列的参数列表；未绑定占位符检查、marker 改写与参数顺序都由这次扫描决定
- [x] 占位符语义保持：字符串字面量、引号标识符与注释里的 `@name` 不动；未绑定检查忽略大小写；`t@dblink` 里的 `@dblink` 仍按占位符处理并走未绑定拒绝；无占位符语句原样返回
- [x] 方言行为：Oracle `@name` 改写为 `:name` 命名绑定；Db2 `@name` 改写为 `?`，参数按出现顺序排列，同名占位符每出现一次展开一个值；Generic（MySQL、MariaDB、SQLite）、PostgreSql、MsSql 语句逐字节原样、命名绑定不变
- [x] 解析器方言与占位符处理合并为 Core 内一份按方言声明的数据，`ReadOnlyGuard` 与 `StatementBinding` 共用；`SqlDialect` 枚举留在 `SharpDb.Abstractions`，`IDatabaseProvider` 不新增成员
- [x] 原 `ParameterPlaceholders` 与 `PlaceholderTranslation` 两个 module 被吸收，针对它们的旧单元测试替换为围绕 `StatementBinding` interface 的测试（扫描跳过引号与注释、未绑定拒绝、Oracle 冒号、Db2 顺序与展开、其他方言原样、无占位符原样）
- [x] `QueryContractSuite` 新增共享断言：两个参数在参数对象键序与 SQL 顺序不同时返回正确结果；同一占位符在语句中出现两次时返回正确结果
- [x] 启动真实 Db2 容器（不可用时按现有规则跳过）确认修复前多参数与重复占位符暴露错绑、修复后通过，并记录实测结果
- [x] 现有 Core 与各引擎查询契约测试保持通过

## Comments

**2026-12-15 · resolved · commit `3a17542`（实现）+ `b8d80e0`（合并）+ `5288612`（审查修复）**

Core 执行层新增 `StatementBinding`，一次词法扫描同时完成未绑定占位符检查、按方言改写 marker 与按占位符出现顺序生成参数列表；解析器方言与占位符处理合并为 Core 内一份按方言声明，与 `ReadOnlyGuard` 共用；`SqlDialect` 留在 `SharpDb.Abstractions`，`IDatabaseProvider` 未新增成员。原 `ParameterPlaceholders` 与 `PlaceholderTranslation` 被吸收，旧单元测试替换为围绕 `StatementBinding` interface 的测试；`QueryContractSuite` 新增参数对象键序与 SQL 顺序不同、以及同一占位符出现两次两条共享断言。

真实 Db2 容器实测：修复前两条新契约断言失败（参数顺序不匹配返回空行；重复占位符返回错误）；修复后 Db2 查询契约测试 19/19 全部通过，现有 Core 与各引擎查询契约测试保持通过。
