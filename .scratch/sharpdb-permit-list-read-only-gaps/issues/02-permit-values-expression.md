# 02: 放行 VALUES (1), (2)

**What to build:** AI 客户端发 `VALUES (1), (2)` 拿到常量行集，而不必绕成 `SELECT 1 UNION ALL SELECT 2`。`FindWrite` 的 body 走查里加一条 `ValuesExpression => null` 分支；`_ =>` 兜底拒绝**保留不动**，它守着未来 parser 新增的 body 类型。

本次唯一真实风险面：`VALUES (LOAD_FILE(...))` 仍必须被禁用函数网拦下——`FindDeniedFunction` 在分类之前跑完整条语句，核实自 SqlParserCS v0.6.5 源码，确保该网在 `ValuesExpression` 体内有效。这条断言必须有。

实现可与 01 号票并行进行，但两者改的是同一个源文件和同一个测试文件，请串行执行，不要同时开工。

**Blocked by:** None (can start immediately)

**Status:** resolved

- [x] `VALUES (1)` 在 Guard 下返回 `IsAllowed = true`
- [x] `VALUES (1), (2)` 同上
- [x] `SELECT 1 UNION VALUES (2)` 放行（`ValuesExpression` 作为集合运算一侧）
- [x] `WITH x AS (VALUES (1)) SELECT * FROM x` 放行（CTE 内的 `ValuesExpression`）
- [x] `VALUES (LOAD_FILE('/etc/passwd'))` 在声明了 `LOAD_FILE` 的 Policy 下**仍被拒**（被禁函数网有效）
- [x] 以上放行用例在每个现有 Policy 下均成立
- [x] 既有测试 `A_value_query_is_rejected` 翻转为放行，注释改写
- [x] `Select_into_is_rejected_because_it_creates_a_table` 仍绿（`SelectExpression` 臂未变）
- [x] `Select_into_is_found_when_it_is_wrapped_in_a_union` 仍绿
- [x] `A_statement_kind_the_parser_does_not_know_as_read_only_is_rejected` 仍绿（`_ =>` 兜底在）
- [x] `Every_write_form_is_refused_under_every_policy` 仍全绿

## Comments

### 2026-12-01 — 实现完成

- 实现提交：`d39516d89dc9138aa1c92b1c8676dd64e91b26af`，已合并至 `implement/sharpdb-permit-list-read-only-gaps`。
- body 走查显式放行 `VALUES`，保留 `_ =>` 拒绝；单行、多行、集合运算与 CTE 在每个现有 Policy 下均覆盖，`LOAD_FILE` 仍被拒绝。
- TDD：放行断言先出现 1 个预期失败，最小实现后通过；全部 Guard 用例 154 个通过。
- integration 提交 `6614b17bb3c7c0dc2bcef25e2bcf83aa46e45f02` 的 Standards / Spec review 均无待修复项；最终 Guard / MCP 定向用例 164 个全部通过。
