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

**Status:** ready-for-agent

- [ ] `Guidance` 文案更新，准确描述加宽后的许可面
- [ ] `execute_query` 的 MCP tool description 同步
- [ ] 两份 README 的许可说明同步
- [ ] README 能力矩阵补 `DESCRIBE` / `DESC` 一行，注明引擎差异
- [ ] ADR 0002 / 0014 / 0016 / 0019 各处枚举复述更新
- [ ] 三处逐字断言 `Guidance` 的测试随文案改动更新
- [ ] `Pragma_is_rejected_even_where_it_only_reads` 注释改写（断言不变）
- [ ] `A_grant_is_rejected_as_an_unrecognised_write` 注释改写（断言不变）
- [ ] `bash tools/check-retired-identifiers.sh` 通过
- [ ] 对照 GLOSSARY 复核本次改动中的 `Policy` / `Guard` / `Provider` 用法无漂移
