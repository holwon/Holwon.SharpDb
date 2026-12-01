Labels: ready-for-agent

# sharpdb-permit-list-read-only-gaps: 放行两类被许可清单结构漏掉的只读语句

## Problem Statement

AI 客户端向 SharpDb 发只读 SQL，被 Guard 拒绝，而拒绝的理由与"这条语句会写"无关。

两条确凿的语句：

- **`DESCRIBE t` / `DESC t` / `EXPLAIN t`** —— MySQL / MariaDB 下最常用的看表结构写法。它百分之百只读。被拒的原因是 parser 把它建模成 `Statement.ExplainTable`，与 `EXPLAIN SELECT` 的 `Statement.Explain` 是两个类型，而许可清单只写了后者。现有测试 `Describing_a_table_is_rejected_because_it_is_not_a_query_plan` 把这个拒绝钉死了，注释里的理由是"它没有内层语句可检查，所以不在许可清单里"——这是在描述清单的机械结构，不是在描述语句的危险性。
- **`VALUES (1), (2)`** —— 纯返回常量行集，不触碰任何表。被拒的原因是它解析成 `Statement.Select`，但 `Query.Body` 是 `SetExpression.ValuesExpression`，而走查写操作的 `FindWrite` 只认 `SelectExpression`，其余一律落进兜底拒绝。现有测试 `A_value_query_is_rejected` 同样把它钉死了。

对用户可见的后果：AI 想看表结构，被告知"Only SELECT, EXPLAIN and SHOW statements are permitted"——而它发的恰恰就是 `EXPLAIN`。这条拒绝理由（ADR 0010 要求它可被自我纠正）在这里是**误导**的：它暗示客户端换一种写法就行，但客户端无从得知该换成哪种。

一条相关但**不在本 spec 范围**的语句：`STRAIGHT_JOIN`。它在 SqlParserCS 0.6.5 里解析失败（关键字表与 `JoinOperator` 都没有它，任何方言皆然），属于 ADR 0005 已承认的那一类误拒，本 spec 只把它记进案，不修。

## Solution

把两条语句加进 Guard 的许可范围，并把判准写明白：

**拒绝的根据必须是「这条语句会写」，不能是「许可清单没写到它」。** 判准的适用边界与完整论证见 ADR 0020。

- `Statement.ExplainTable` 进入顶层许可清单。它只携带一个表名，不含内层语句、不含表达式树，所以放行它不打开任何新的逃逸面。
- `SetExpression.ValuesExpression` 在 `FindWrite` 的 body 走查里显式返回"无可拒绝"，`_ =>` 兜底拒绝**保留**——它是"parser 将来新增的 body 类型默认拒绝"的安全设计，本次只加一条显式分支，不动兜底。
- 两条对应的既有测试翻转断言方向，并把注释里"因为不在清单里所以拒"的理由换成新判准。
- **用户可见文案随之更新**：`ReadOnlyGuard` 的 `Guidance` 与 `QueryTools` 的 MCP tool description 都复述着「Only SELECT, EXPLAIN and SHOW」，放行 `VALUES` 后这句不再是许可面的完整描述。按 ADR 0010「拒绝理由必须可被自我纠正」，它们必须一起改，否则放行了却仍告诉客户端只能发三种语句。
- **清单复述的其余站点同步**：两份 README 与 ADR 0002 / 0014 / 0016 / 0019 各有一处「许可清单 = SELECT / EXPLAIN / SHOW」。

三条边界**不动**：

1. **许可清单保持 Core 全局单份**，不下放给 Provider。`ReadOnlyPolicy` 仍然只能往 `DeniedFunctions` 里**加**名字，没有放宽清单的入口（ADR 0013）。要放行就加宽全局清单，一次加一个被证实只读的类型。
2. **parser 版本留在 SqlParserCS 0.6.5**，不升预发布版（理由已记在 ADR 0015：实测 `0.6.6-release0000` 的 `OracleDialect` 不修 `MINUS` / `CONNECT BY` / `(+)` 且带回归）。
3. **Policy 数据不变**，七个 Provider 的 `Policy` 成员一行不改。

## User Stories

### AI 客户端（Tool 的调用方）

1. As an AI agent querying a MySQL database, I want `DESCRIBE users` to run, so that I can read a table's structure with the statement MySQL users actually write.
2. As an AI agent, I want `DESC users` to run, so that the abbreviated spelling works the same as the full one.
3. As an AI agent, I want `EXPLAIN users` (the bare-table form) to run, so that I am not refused for a spelling the engine treats as identical to `DESCRIBE`.
4. As an AI agent, I want `VALUES (1), (2)` to run, so that I can produce a literal row set without inventing a `SELECT ... UNION ALL` workaround.
5. As an AI agent, I want `SELECT 1 UNION VALUES (2)` to run, so that a `VALUES` body nested in a set operation is judged the same as a standalone one.
6. As an AI agent, I want `WITH x AS (VALUES (1)) SELECT * FROM x` to run, so that a `VALUES` body inside a common table expression is judged the same as a standalone one.
7. As an AI agent, I want `EXPLAIN SELECT ...` to keep running exactly as it does today, so that adding the bare-table form does not disturb the query-plan form.
8. As an AI agent, I want every refusal I still receive to name a reason I can act on, so that I can correct my own statement (ADR 0010).
9. As an AI agent on MariaDB, I want `DESCRIBE t` to work the same as on MySQL, so that the two engines do not diverge for a statement both support.
10. As an AI agent on Oracle, I want `DESC t` to reach the engine and be reported as a database failure rather than being refused by the Guard, so that the error I read is the engine's own answer about its own SQL.

### 仓库维护者

11. As a maintainer, I want a refusal to be traceable to "this statement writes", so that no refusal rests on the permit list's mechanical shape.
12. As a maintainer, I want the permit list to stay a single implementation in Core, so that adding a database type cannot add a place where the list is written wrong.
13. As a maintainer, I want `ReadOnlyPolicy` to keep having no entry point for widening the permit list, so that the type shape continues to make "a Provider can only add denied names" unexpressible otherwise (ADR 0013).
14. As a maintainer, I want the `_ =>` fallback in the body walk to survive, so that a body type a future parser version adds still arrives refused rather than permitted.
15. As a maintainer, I want every write form to stay refused under every Policy, so that widening the permit list is provably not a widening of what writes through.
16. As a maintainer, I want the seven Providers' `Policy` members untouched, so that this change is provably Core-only.
17. As a maintainer, I want the parser pinned at 0.6.5, so that ADR 0005's measured 43-statement cross-dialect comparison stays valid.
18. As a maintainer, I want `STRAIGHT_JOIN` recorded as an accepted mis-refusal rather than silently unfixed, so that the next person who hits it finds the reasoning instead of re-deriving it.

### 未来的读者

19. As a future reader, I want the two flipped tests to state the new criterion in their comments, so that the reason for permitting is legible and not just the absence of a refusal.
20. As a future reader, I want to know that `ExplainTable` carries no inner statement and no expression tree, so that I understand why permitting it opens no escape hatch.
21. As a future reader, I want ADR 0005 to say why `STRAIGHT_JOIN` is unfixed in terms of the parser version rather than in terms of dialect, so that nobody tries to fix it by swapping MySQL onto `MySqlDialect`.
22. As a future reader, I want the Oracle consequence of permitting `DESC t` written down as intended behaviour, so that the resulting engine error is not mistaken for a regression and "fixed" by re-refusing it.
23. As a future reader, I want `GLOSSARY.md`'s `Policy` entry to keep saying the permit list cannot be widened by a Provider, so that the vocabulary and the type shape keep agreeing.

### 其他引擎的持有者

24. As the holder of the PostgreSQL Provider, I want the two newly permitted forms judged under my Policy too, so that no engine is left behind by a Core-level widening.
25. As the holder of the SQL Server Provider, I want my denied rowset functions to keep being found, so that widening the permit list does not thin the net that engine depends on most (ADR 0016).
26. As the holder of the Db2 Provider, I want no Provider-side change required of me, so that this widening costs the Providers nothing.

## Implementation Decisions

### 判准（本次四轮 grill 的收敛点）

拒绝的根据必须是"这条语句会写"。拒绝的根据是"许可清单没写到它"时，应当加宽清单，而不是维持拒绝。

**判准只约束已被检视过的语句形态**——有人读过它、确认它只读、却仍被清单的机械结构挡下。两处 `_ =>` 兜底继续拒绝未检视的形态，因为对它们而言"清单没写到"恰恰是唯一诚实的理由。完整论证见 ADR 0020。

这条判准解释了本 spec 的全部取舍：

| 语句 | 拒绝的根据 | 处理 |
|---|---|---|
| `DESCRIBE t` / `DESC t` / `EXPLAIN t` | 清单没写到 `ExplainTable` | **放行** |
| `VALUES (1), (2)` | 走查只认 `SelectExpression` | **放行** |
| `TABLE t`（`TableExpression`） | 同上，但可达路径未实测 | **本次不放行**，记进 ADR 0020 待办 |
| `STRAIGHT_JOIN` | parser 读不懂（0.6.5 无此关键字） | **不修**，记进 ADR 0005 |
| `PRAGMA table_info('users')` | 清单刻意排除（ADR 0005 已论证） | **维持拒绝** |
| `GRANT` / `SET @x = 1` | 未检视形态，落顶层 `_ =>` 兜底 | **维持拒绝** |
| `INSERT` / `WITH … INSERT` / `SELECT … INTO` / 锁定查询 / 被禁函数 | 它会写 / 它越出数据 | **维持拒绝** |

### 改动的模块

**Core 的 Guard**（唯一改动的产品模块）：

- 顶层分类的许可清单新增 `Statement.ExplainTable` 一臂。它与既有的 `IsShow` 一样是按类型逐个列举，保持"未来 parser 新增类型不会意外落进许可"的性质。
- body 走查新增 `SetExpression.ValuesExpression` 分支，返回"无可拒绝"。`_ =>` 兜底拒绝保留不动。
- `Guidance` 文案更新，使它描述加宽后的许可面。

**Core 的 MCP 表面**：`QueryTools` 的 tool description 同步更新（AI 客户端读到的唯一权威说明）。

**不改的**：`ReadOnlyPolicy`、`SharedReadOnlyPolicy`、`SqlDialect`、七个 Provider 的 `Policy` 成员、`DialectFor` 映射、`FunctionWalker`、`Directory.Packages.props` 的 parser 版本。

### 为什么放行 ExplainTable 不开逃逸面

`ExplainTable` 的构造只携带：一个 `DescribeAlias`（枚举）、一个 `ObjectName`（表名）、一个 Hive 格式枚举、一个布尔。**没有内层语句，没有表达式树。** 被禁函数的走查仍会先于分类跑过它，只是无物可查。

对比 `Statement.Explain`：它携带内层 `Statement`，所以必须递归分类——这条既有规则不动。

### 为什么放行 ValuesExpression 不开逃逸面

`VALUES` 的行是标量表达式。被禁函数的走查在分类之前就跑过整条语句，所以 `VALUES (LOAD_FILE('/etc/passwd'))` 仍被禁用函数这一关拦下——这必须有测试钉住。

本次只在 `SetExpression` 的 switch 上加一臂，**不改变 `FindWrite` 走查的范围**：它走的是 query body 的结构，从不走查表达式——被禁函数的网由 `FunctionWalker` 单独负责，在分类之前跑完整条语句。

### 引擎不认 `DESCRIBE t` 的连带后果（有意为之，不是缺陷）

`DESCRIBE t` 只在 MySQL / MariaDB 上是服务器语句。其余五个引擎会由引擎自己报错——Oracle 上 `DESC` 是 SQL\*Plus 的客户端命令，PostgreSQL / SQLite / SQL Server / Db2 各有各的拒法。

放行后，这些引擎上发 `DESCRIBE t` 的行为从「Guard 拒绝」变成「引擎报错」。这是**正确**的结果，不得被当作 bug 修回去：

- 安全性不变——引擎拒绝了它。
- 按 ADR 0010，引擎错误以 tool error 形式返回，不是异常。
- 客户端读到的是引擎自己关于自己 SQL 的回答，比 Guard 代它编一个理由更有用。

这个形状**本仓已记录过三次**：ADR 0014（Oracle 上 `EXPLAIN` / `SHOW` 由引擎报 `ORA-00905` / `ORA-00900`）、ADR 0016（SQL Server 同形）、ADR 0019（Db2 同形）。本次不是新论证，是同一条既定结论的又一次适用。

Db2 的自然写法 `DESCRIBE TABLE t` **仍被拒**：三个在用方言的 `DescribeRequiresTableKeyword` 均为 `false`，`TABLE` 被当成表名，在 `t` 处报语法错，落「could not be parsed」。它属 ADR 0005 的已知误拒缺口，不在本次范围。

### 文档改动

- **ADR 0020（新建）**：记录判准本身、它的适用边界（只约束已检视形态，不取消兜底）、与 ADR 0005 已知误拒缺口的分类差异、以及它翻掉 `.scratch/sharpdb-v1/issues/03` 那条代码审阅结论的来龙去脉。
- **ADR 0005（修订）**：「已知误拒缺口」一节收窄范围为「解析失败」，并删去无限定词的"拒绝永远安全"一句（它会被读成误拒一律接受）；补记 `STRAIGHT_JOIN`，写明理由是 **parser 版本能力缺失**而非方言选择——0.6.5 的 `Keywords.cs` 无此关键字、`JoinOperator` 无 `StraightJoin`，任何方言皆然；补记许可清单被加宽，本 ADR 开头的枚举随之不完整。
- **ADR 0002 / 0014 / 0016 / 0019**：各有一处「许可清单 = SELECT / EXPLAIN / SHOW」的复述需同步。
- **README.md / README.zh-CN.md**：能力说明里的同一句复述，以及能力矩阵需补 `DESCRIBE` / `DESC` 一行（七个引擎里只有 MySQL / MariaDB 真支持）。
- **GLOSSARY.md**：无需改动。`Policy` 词条"策略只能往禁用表里加名字，不能放宽许可清单"在本次改动后**仍然成立**——那句话的主语是 `ReadOnlyPolicy` 这个数据形状，加宽发生在 Core 的算法侧，`ReadOnlyPolicy` 仍然没有放宽清单的入口。

### 被否决的替选方案

- **许可清单下放给 Provider**（每引擎自带拦截规则）：否决。它把 ADR 0013 的集中保证降级为逐实现保证，新增一种数据库就多一处可能写漏清单的地方，而写漏的方向是漏放写操作，不可恢复。
- **升级 parser 到 0.6.6 预发布版以支持 `STRAIGHT_JOIN`**：否决。它会同时改变全部六个 Provider 的可解析面，ADR 0005 的 43 条语句实测需整体重做；而 `STRAIGHT_JOIN` 只是 optimizer hint，去掉后结果集等价。
- **给 MySQL Provider 换 `SqlDialect.MySql`**：否决。实测 0.6.5 根本没有 `STRAIGHT_JOIN` 可供任何方言开启，换方言不解决问题，只会引入一批新的方言差异需要重测。

## Testing Decisions

### 什么是好测试

本仓 `ReadOnlyGuardTests` 已经立了标准，照搬：**只断言决定与理由文本，绝不断言语法树的形状**。该文件的类注释原话是"the policy may be reimplemented without touching a single test"。

但本次有一个例外需要注意：既有的两条待翻转测试**断言了 AST 类型名**（`Assert.Contains("ExplainTable", ...)`、`Assert.Contains("ValuesExpression", ...)`），因为拒绝理由里就带着类型名。翻转后这两条断言消失（放行时 `Reason` 为 `null`），**这是好事**——它恰好把对 AST 形状的依赖一并去掉了。

### seam

**唯一 seam，既有，最高**：`ReadOnlyGuard.Inspect(string) → ReadOnlyDecision`。

全部断言走这一个入口。**不新增任何 seam。** 两个放行点（顶层清单、body 走查）都在这个 seam 背后，无需直接触达。

### 测哪些模块

只有 `SharpDb.Core.Tests/Guard/ReadOnlyGuardTests.cs`。

**共享契约套件 `QueryContractSuite` 不加用例** ——这是一条明确的 seam 判断，不是省事：该套件对全部引擎跑同一批用例，而 `DESC t` 在 Oracle 上服务器不认。往里加会逼出一条"每引擎结果不同"的用例，而那正是共享套件存在意义的反面。Oracle 的连带后果以 Core 单元测试的文档性断言承载（Guard 放行；引擎拒不拒是引擎的事），不以契约用例承载。

### 验收断言

**翻转的两条**：

1. `Describing_a_table_is_rejected_because_it_is_not_a_query_plan` → 改名为表达放行的名字，三个 `InlineData`（`EXPLAIN t` / `DESCRIBE t` / `DESC t`）全部断言 `IsAllowed` 且 `Reason` 为 `null`。注释换成新判准。
2. `A_value_query_is_rejected` → 改名为表达放行的名字，断言 `VALUES (1)` 放行。注释换成新判准。

**新增的**：

3. `VALUES` 的多行形式放行（`VALUES (1), (2)`）。
4. `VALUES` 作为集合运算的一侧放行（`SELECT 1 UNION VALUES (2)`）。
5. `VALUES` 位于 common table expression 内放行（`WITH x AS (VALUES (1)) SELECT * FROM x`）。
6. **被禁函数写在 `VALUES` 行里仍被拒**（`VALUES (LOAD_FILE('/etc/passwd'))`，在声明了该函数的 Policy 下）。这条是本次加宽唯一真实的风险面，必须钉住。
7. 两个新放行形式在**每个** Policy 下都放行——沿用既有 `Policies` 数组的写法，这样将来新增 Policy 自动覆盖。
8. Oracle 的连带后果：`DESC t` 在 Oracle Policy 下**被 Guard 放行**。断言附注释说明"引擎会拒绝它，这是有意的"。

**必须保持绿的既有断言**（回归面）：

9. `Every_write_form_is_refused_under_every_policy` ——本次加宽不得让任何一条写形式漏过。
10. `Explaining_a_write_is_rejected` ——`EXPLAIN INSERT` 仍被拒（它走 `Statement.Explain` 递归路径，不受本次改动影响）。
11. `Select_into_is_rejected_because_it_creates_a_table` 与 `Select_into_is_found_when_it_is_wrapped_in_a_union` ——body 走查加了一臂，不得影响既有臂。
12. `A_statement_kind_the_parser_does_not_know_as_read_only_is_rejected` ——兜底拒绝仍在。
13. `Pragma_is_rejected_even_where_it_only_reads` ——`PRAGMA` 的排除是 ADR 0005 刻意保留的例外，不在本次加宽范围。

**注释会过期、需随断言一起改写的既有测试**：

14. `Pragma_is_rejected_even_where_it_only_reads` 的注释写着「The permit list names **SELECT, EXPLAIN and SHOW only**」——加宽后这句话变假。断言保持不变，注释改为引 ADR 0005 的刻意例外。
15. `A_grant_is_rejected_as_an_unrecognised_write` 的注释写着「it is refused **because the permit list does not name it**」——这正是新判准明令禁止的拒绝根据。断言保持不变（`GRANT` 是未检视形态，落兜底是对的），注释改为引 ADR 0020 的适用边界。
16. `A_rejection_tells_the_client_which_statements_are_permitted` 逐字断言 `Guidance` 文案；`McpSurfaceTests` 与 `QueryContractSuite.A_statement_that_is_not_read_only_is_refused` 同样逐字断言它。文案改了，这三处断言一起改。

### 既有同类测试（prior art）

`ReadOnlyGuardTests.cs` 自身即是最好的范本：`Theory` + `InlineData` 列语句、`Assert.True(decision.IsAllowed)` / `Assert.Contains(kind, decision.Reason!)`、以及 `Assert.All(Policies, …)` 的跨 Policy 不变式写法。新增断言一律照此形式，不引入新的测试风格。

## Out of Scope

- **`STRAIGHT_JOIN` 的修复**。只记进 ADR 0005 的已知误拒清单，不改代码。
- **parser 版本升级**。SqlParserCS 留在 0.6.5。
- **许可清单下放给 Provider**。ADR 0013 的集中保证不动。
- **`PRAGMA` 的放行**。ADR 0005 已论证过：`IsEqual` 标不出哪些 pragma 真的只读，安全放行需手工维护名单并随 SQLite 版本演进，而收益为零（探查结构走 `describe_table` Tool）。
- **方言值的任何调整**。MySQL / MariaDB 继续用 `SharedReadOnlyPolicy.Generic`。
- **`FindWrite` 对标量表达式的处理方式**。本次只在 `SetExpression` 的 switch 上加一臂，表达式如何被走查原样不动——既不收紧也不放宽。
- **ADR 0005 中其余已知误拒**（`TABLESAMPLE`、`IS JSON`、`OVERLAPS`、`[方括号]` 等）。它们继续被接受。
- **引擎层只读（Read-only enforcement）的任何改动**。本次只动 Guard，第二层与账号权限层不变。

## Further Notes

### 一个未经证实的假设

不修 `STRAIGHT_JOIN` 这一决策，建立在"它在实际查询里是偶发而非常态"之上。这个假设**未经测量**。若后续发现它高频出现，该决策需要重开——届时的问题不再是"值不值得修"，而是"升级 parser 的回归成本能否接受"。

### 这件事的由来

起因是一次打在 UAT 库上的真实会话：一条 `SELECT COUNT(*) … STRAIGHT_JOIN …` 被拒。排查发现三件事层层嵌套：

1. 那条 SQL 死在**解析**阶段，根本没走到"是不是写操作"的判断——所以任何拦截规则的调整都救不了它。
2. 换方言救不了——0.6.5 的所有方言都不认 `STRAIGHT_JOIN`。
3. 但顺着"只读的不该拦"这条线查许可清单，**抓到了两个真的误拒**（`DESCRIBE t` 与 `VALUES`），而它们与最初那条 SQL 无关。

本 spec 交付的是第 3 点。第 1、2 点的结论记进 ADR 0005。

### 收尾检查

本次改动触及 `.md`，完成前须跑：

```bash
bash tools/check-retired-identifiers.sh
```

并按 `docs-vocabulary` 的要求，对照 `GLOSSARY.md` 的 `_Avoid_` 列表逐一复核改动中出现的词（尤其 `Policy` / `Guard` / `Provider` 三个词条的用法边界）。
