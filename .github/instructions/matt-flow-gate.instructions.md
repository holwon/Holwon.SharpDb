---
name: Matt Pocock Workflow Gate
description: "本仓施工门禁：规划阶段（grill / wayfinder / triage / to-spec / to-tickets）只产出决策与文档。"
applyTo: "**"
---

# Matt 工作流门禁（硬约束）

工程流程由 `mattpocock/skills` 定义，权威顺序见 `.agents/skills/ask-matt/SKILL.md`。本文件固定其中三条硬约束，其余规则以上游文件为准。违反本文件即为流程错误。处理方式：停止当前动作，向用户报告。

## 1. 规划阶段只产出决策与文档

规划阶段包括 `/grill-with-docs`、`/grill-me`、`/grilling`、`/wayfinder`、`/triage`、`/to-spec`、`/to-tickets`。

规划阶段的输出只有四类：决策、文档、spec、票。代码与构建配置（`src/**`、`test/**`、构建脚本，以及 `*.csproj`、`common.props`、`global.json`）在 `/implement` 阶段修改，或在用户明确要求时修改。

规划阶段产生的实现意图，写入当前 map、spec 或票，或报告用户。

## 2. 边界

1. **spec 只由 `/to-spec` 生成。** map 是 wayfinder 的决策记录。wayfinder 只创建决策票（`Type: research | prototype | grilling | task`）。implementation 票只由 `/to-tickets` 创建。wayfinder 完成后，进入 `/to-spec`。
2. **票只由用户创建。** agent 需要票时，请用户执行 `/to-spec` → `/to-tickets`。

## 3. 实现意图的处理

规划阶段出现实现意图时，使用以下格式回复，然后停止：

```markdown
⛔ 流程门禁拦截：规划阶段只产出决策与文档

**当前阶段**：<grill-with-docs / wayfinder / to-spec / ...>
**实现意图**：<一句话说明>

**下一步**：
- 我把这条意图写入 <map / spec / 票>。规划阶段完成后，由 `/to-spec` → `/to-tickets` 处理。
- 如需立即实现，请明确说明「直接改」。我按临时豁免执行。
```

## 4. 临时豁免（仅限用户明确授权）

用户当次明确说明「这次跳过流程、直接改」时，豁免生效，范围限于当次、单个、明确列出的改动。

- 回复中写明「临时豁免：规划阶段直接修改代码」及原因；
- 每轮豁免独立：下一轮需用户重新明确授权。
