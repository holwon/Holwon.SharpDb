# 拒绝必须指向写操作，不能指向许可清单的形状

Guard 的每一条拒绝，其根据必须是「这条语句会写」。根据只剩「许可清单没写到它」时，应当加宽清单，而不是维持拒绝。依此放行两条实测只读的语句：`DESCRIBE t` / `DESC t` / `EXPLAIN t`（解析为 `ExplainTable`）与 `VALUES (1), (2)`（解析为 `Select` + `ValuesExpression`）。

反直觉之处在于：这看起来在拆 default-deny。它不拆。**判准只约束已被检视过的语句形态**——有人读过它、确认它只读、却仍被清单的机械结构挡下。两处 `_ =>` 兜底继续拒绝未检视的形态（顶层的 `GRANT` / `SetVariable`，body 走查里 parser 将来新增的类型），因为对它们而言「清单没写到」恰恰是唯一诚实的理由：没人看过，就没人能说它只读。判准要求的是**看过之后别再拿清单当借口**，不是取消兜底。

这两条与 ADR 0005「已知误拒缺口」清单**不同类**。那张清单上的成员全部**解析失败**（`TABLESAMPLE`、`IS JSON`、`[方括号]`），Guard 读不懂因而不敢担保；这两条**解析成功**，Guard 完全读得懂，死在分类阶段。前者是能力缺失，后者是清单疏漏——只有后者归本判准管。

加宽的主体是 **Core 的全局清单**，不是 Policy。ADR 0013 的「策略可以"加"，不能"改"」约束的是 Provider 贡献的那两项数据（`Dialect` 与 `DeniedFunctions`），本次一项不动；`ReadOnlyPolicy` 仍然没有放宽清单的入口，七个 Provider 一行不改。0013 否决「逐 Provider 放宽」的理由是「多一处**可能写错**清单的地方」——那是在说风险点的**数量**只许有一个，从未说那一个不会被修改。

本判准**翻掉**了一条既有结论。`.scratch/sharpdb-v1/issues/03-guard-readonly-enforcement.md` 记载，`FindWrite` 的兜底从 `_ => null` 改成拒绝是代码审阅修掉的一个洞，并逐字点名「原来 `VALUES (1)` 会被放行」。那次修正**是对的**：兜底必须拒绝。错的是没有同时给 `ValuesExpression` 一条显式的放行臂，于是一条只读语句搭着兜底一起被挡。两次结论可以并存——兜底拒绝，检视过的形态显式放行。

## 代价与边界

- **`DESCRIBE t` 只在 MySQL / MariaDB 上是服务器语句。** 其余五个引擎会由引擎自己报错，以 tool error 返回（ADR 0010）。这与 ADR 0014 / 0016 / 0019 记过三次的形状同形：许可清单不因引擎而变，引擎自己报错是正确结果，不是缺陷。Db2 的自然写法 `DESCRIBE TABLE t` 仍被拒——三个在用方言的 `DescribeRequiresTableKeyword` 均为 `false`，`TABLE` 被当成表名，落「could not be parsed」。
- **`VALUES` 的行表达式仍过被禁函数的网。** `FindDeniedFunction` 在分类之前跑过整条语句，核实自 SqlParserCS v0.6.5 源码：`Visitor` 经 `Query` → `Body` → `ValuesExpression` → `Values.Rows` 下降到 `Expression.Function`，`VALUES (LOAD_FILE('/etc/passwd'))` 因此被拦。
- **一个未结清的同类候选**：`SetExpression.TableExpression`（`TABLE t`）是 `_ =>` 兜底里仅剩的另一个只读 body 类型，按本判准同样够格。本次不放行，因为它的可达路径（`(TABLE users)`、`SELECT 1 UNION TABLE users`）只做过源码推演，未实际跑过解析器——本仓的规矩是实测才算数。
- **加宽使「许可清单 = SELECT / EXPLAIN / SHOW」这句复述过期**。它活在 `ReadOnlyGuard.Guidance`、`QueryTools` 的 MCP tool description、两份 README、ADR 0002/0014/0016/0019 共十余处。`Guidance` 与 tool description 是 AI 直接读到的文案，按 ADR 0010「理由必须可被自我纠正」，它们必须随之更新，否则放行了 `VALUES` 却仍告诉客户端只能发三种语句。
- **本判准是常设义务**，不是一次性清理：下一个被发现的「只读却因清单形状被拒」的语句，默认应当放行。
