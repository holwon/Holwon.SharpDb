# 03: 同步许可清单文案与文档

**What to build:** 加宽后，所有向用户和 AI 描述"允许哪些语句"的地方与实际许可面保持一致。核心是两处面向 AI 的权威说明：Guard 的拒绝文案（`Guidance`）与 `execute_query` 工具的 MCP description。这两处按 ADR 0010 必须可被客户端自我纠正，放行 `VALUES` 却仍告诉客户端只能发三种语句是内部矛盾。

覆盖范围：

- Guard 的 `Guidance` 常量改写，反映加宽后的许可面
- `execute_query` 工具的 `[Description]` 同步（AI 直接读到的唯一权威说明）
- 两份 README（中英文）中「只允许 SELECT / EXPLAIN / SHOW」的复述同步
- 能力矩阵补 `DESCRIBE` / `DESC` 一行，注明仅 MySQL / MariaDB 支持（其余引擎引擎报错）
- ADR 0002 / 0014 / 0016 / 0019 各有一处「许可清单 = SELECT / EXPLAIN / SHOW」需更新

连带的测试改动：`Guidance` 文案变了，逐字断言它的三处测试（`ReadOnlyGuardTests`、`McpSurfaceTests`、`QueryContractSuite`）随之更新。

另外两条注释过期的既有测试需要改写注释（断言不变）：
- `Pragma_is_rejected_even_where_it_only_reads`：注释中「permit list names SELECT, EXPLAIN and SHOW **only**」改为引 ADR 0005 的刻意例外
- `A_grant_is_rejected_as_an_unrecognised_write`：注释中「refused because the permit list does not name it」改为引 ADR 0020 的适用边界（未检视形态落兜底是正确的）

收尾：运行 `bash tools/check-retired-identifiers.sh`，对照 GLOSSARY 的 `_Avoid_` 列表复核本次改动中的 `Policy` / `Guard` / `Provider` 用法。

**Blocked by:** 01（放行 DESCRIBE t / DESC t / EXPLAIN t）、02（放行 VALUES）

**Status:** resolved

- [x] `Guidance` 文案更新，准确描述加宽后的许可面
- [x] `execute_query` 的 MCP tool description 同步
- [x] 两份 README 的许可说明同步
- [x] README 能力矩阵补 `DESCRIBE` / `DESC` 一行，注明引擎差异
- [x] ADR 0002 / 0014 / 0016 / 0019 各处枚举复述更新
- [x] 三处逐字断言 `Guidance` 的测试随文案改动更新
- [x] `Pragma_is_rejected_even_where_it_only_reads` 注释改写（断言不变）
- [x] `A_grant_is_rejected_as_an_unrecognised_write` 注释改写（断言不变）
- [x] `bash tools/check-retired-identifiers.sh` 通过
- [x] 对照 GLOSSARY 复核本次改动中的 `Policy` / `Guard` / `Provider` 用法无漂移

## Comments

### 2026-12-01 — 实现完成

- 实现提交：`6614b17bb3c7c0dc2bcef25e2bcf83aa46e45f02`，已合并至 `implement/sharpdb-permit-list-read-only-gaps`。
- 同步 Guard / MCP 许可文案、两份 README 的说明与能力矩阵、四份 ADR 的枚举，以及三处既有文案断言和两条测试注释；未新增共享契约用例。
- TDD：既有 Guidance 断言先出现 1 个预期失败，最小修改后通过。最终 integration checkout 上 Guard / MCP 定向用例 164 个、SQLite 既有拒绝契约用例 1 个全部通过，无跳过；两个相关测试项目构建均为 0 警告、0 错误。
- Standards / Spec review 均无待修复项。退役标识符检查通过（Windows 使用 Git Bash）；已按 GLOSSARY 的 `_Avoid_` 列表逐项复核，无术语漂移。
