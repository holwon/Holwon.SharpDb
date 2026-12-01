# 02: 放行 VALUES (1), (2)

**What to build:** AI 客户端发 `VALUES (1), (2)` 拿到常量行集，而不必绕成 `SELECT 1 UNION ALL SELECT 2`。`FindWrite` 的 body 走查里加一条 `ValuesExpression => null` 分支；`_ =>` 兜底拒绝**保留不动**，它守着未来 parser 新增的 body 类型。

本次唯一真实风险面：`VALUES (LOAD_FILE(...))` 仍必须被禁用函数网拦下——`FindDeniedFunction` 在分类之前跑完整条语句，核实自 SqlParserCS v0.6.5 源码，确保该网在 `ValuesExpression` 体内有效。这条断言必须有。

实现可与 01 号票并行进行，但两者改的是同一个源文件和同一个测试文件，请串行执行，不要同时开工。

**Blocked by:** None (can start immediately)

**Status:** ready-for-agent

- [ ] `VALUES (1)` 在 Guard 下返回 `IsAllowed = true`
- [ ] `VALUES (1), (2)` 同上
- [ ] `SELECT 1 UNION VALUES (2)` 放行（`ValuesExpression` 作为集合运算一侧）
- [ ] `WITH x AS (VALUES (1)) SELECT * FROM x` 放行（CTE 内的 `ValuesExpression`）
- [ ] `VALUES (LOAD_FILE('/etc/passwd'))` 在声明了 `LOAD_FILE` 的 Policy 下**仍被拒**（被禁函数网有效）
- [ ] 以上放行用例在每个现有 Policy 下均成立
- [ ] 既有测试 `A_value_query_is_rejected` 翻转为放行，注释改写
- [ ] `Select_into_is_rejected_because_it_creates_a_table` 仍绿（`SelectExpression` 臂未变）
- [ ] `Select_into_is_found_when_it_is_wrapped_in_a_union` 仍绿
- [ ] `A_statement_kind_the_parser_does_not_know_as_read_only_is_rejected` 仍绿（`_ =>` 兜底在）
- [ ] `Every_write_form_is_refused_under_every_policy` 仍全绿
