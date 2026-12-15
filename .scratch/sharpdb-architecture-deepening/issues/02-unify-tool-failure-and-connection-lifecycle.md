# 02: 统一四个 Tool 的失败翻译与连接生命周期

**What to build:** 通过 MCP 调用四个 Tool 时，业务失败都以 `IsError` 结果返回并带可读文案：Schema Tools 的数据库失败（`DbException`、驱动 `InvalidOperationException`）与 Query Tool 一样带 `Database error: ` 前缀和路径脱敏，日志记录 warning；所有 Tool 共用每次调用的连接打开/释放与结果封装，Tool 类只构造 payload。`ObjectDisposedException` 仍不被吞掉。

**Blocked by:** None (can start immediately)

**Status:** resolved

- [x] Core MCP 表面新增共享 Tool 执行 module，拥有每次调用的连接打开与释放、失败翻译、warning 日志、`CallToolResult` 封装
- [x] 四个 Tool 统一经该 module 处理调用；`QueryTools` 与 `SchemaTools` 只负责从 Provider 或执行结果构造 payload
- [x] 失败翻译覆盖 `QueryTimedOutException`（超时文案）、`DbException`（`Database error: ` 前缀 + 路径脱敏）、`InvalidOperationException`（排除 `ObjectDisposedException`，同样按数据库失败返回）
- [x] Guard 拒绝与未绑定占位符拒绝仍在打开连接前发生，并经共享失败路径产出与记录日志
- [x] `describe_table` 的表不存在保持专用业务失败文案
- [x] `ObjectDisposedException` 不被捕获，直接暴露
- [x] 连接串前置检查、打开连接与日志逻辑不再在 Tool 类里各存一份；`execute_query` 现有行为与错误文案不变
- [x] MCP 表面失败测试：通过 in-process `McpClient` 与可注入失败的 stub Provider，验证 `list_tables`、`describe_table`、`list_databases`、`execute_query` 在 `DbException`、驱动 `InvalidOperationException` 时返回 `IsError` 与正确前缀；验证路径脱敏；验证超时文案；验证 `ObjectDisposedException` 不被翻译
- [x] 现有 `McpSurfaceTests` 与 `QueryContractSuite` 保持通过

## Comments

**2026-12-15 · resolved · commit `c2fba90`（实现）+ `f44bc18`（合并）+ `5288612`（审查修复）**

Core MCP 表面新增共享 Tool 执行 module，集中拥有每次调用的连接打开与释放、失败翻译（`QueryTimedOutException` 超时文案、`DbException` 与驱动 `InvalidOperationException` 的 `Database error: ` 前缀及路径脱敏）、warning 日志与 `CallToolResult` 封装；`ObjectDisposedException` 透传不被捕获，Guard 拒绝与未绑定占位符拒绝仍在打开连接前经共享失败路径返回。四个 Tool（`list_tables`、`describe_table`、`list_databases`、`execute_query`）全部迁移，Tool 类只构造 payload，`describe_table` 表不存在保留专用文案。新增 MCP 失败测试覆盖四个 Tool 的两类数据库失败、路径脱敏、超时文案与 `ObjectDisposedException`；`McpSurfaceTests` 与 `QueryContractSuite` 保持通过。
