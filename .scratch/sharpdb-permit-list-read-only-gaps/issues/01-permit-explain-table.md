# 01: 放行 DESCRIBE t / DESC t / EXPLAIN t

**What to build:** AI 客户端在 MySQL / MariaDB 上发 `DESCRIBE users`，拿到表结构而不是拒绝。Guard 的顶层许可清单加入 `Statement.ExplainTable` 一臂——它只携带表名、无内层语句、无表达式树，不打开任何逃逸面。

三条既有测试随之翻转：`DESCRIBE t` / `DESC t` / `EXPLAIN t` 由拒绝改为放行，注释换成 ADR 0020 的判准（"拒绝必须指向写操作，而非许可清单的形状"）。

连带后果有意为之，不得修回：MySQL / MariaDB 以外的五个引擎收到 `DESCRIBE t` 时，Guard 放行，引擎自己报错，以 tool error 返回（ADR 0010 / ADR 0014 形状，ADR 0020 已记录）。

实现可与 02 号票并行进行，但两者改的是同一个源文件和同一个测试文件，请串行执行，不要同时开工。

**Blocked by:** None (can start immediately)

**Status:** ready-for-agent

- [ ] `DESCRIBE users` 在 Guard 下返回 `IsAllowed = true`，`Reason` 为 `null`
- [ ] `DESC users` 同上
- [ ] `EXPLAIN users`（裸表名形式）同上
- [ ] 三条语句在每个现有 Policy（Generic / PostgreSql / Oracle / MsSql）下均放行
- [ ] `EXPLAIN SELECT ...` 仍然放行（不受本次改动影响）
- [ ] `EXPLAIN INSERT ...` 仍然拒绝（递归检查内层语句的路径不变）
- [ ] 既有测试 `Describing_a_table_is_rejected_because_it_is_not_a_query_plan` 翻转为放行，注释改写
- [ ] 新增文档性断言：`DESC t` 在 Oracle Policy 下被 Guard 放行（附注释：引擎将报错，有意为之）
- [ ] `Every_write_form_is_refused_under_every_policy` 仍全绿
