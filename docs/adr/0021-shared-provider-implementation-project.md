# Provider 共享实现放在独立内部项目，各引擎只保留 SQL 与引擎事实

七个 Provider 在内省上各自复制了约 1500 行引擎无关实现：查对象、四项读取循环、外键与索引分组、注释归一、连接打开失败释放脚手架。这些实现收进 `src/SharpDb.Provider.Shared`，由七个 Provider 项目引用；`IDatabaseProvider` 仍是唯一的 seam，成员不变（ADR 0003）。

## 分工

Provider 项目仍然显式实现 `IDatabaseProvider`：`Type`、`Policy`、`CreateReadOnlyConnectionAsync` 和三个内省入口。每个引擎新增一个 `*Introspection.cs`，只保存该引擎的事实：内省 SQL、对象查找与列行的映射、名称折叠、声明类型文本、referential action 码表；`*DatabaseProvider.cs` 把这份事实交给共享内省 module。

共享 module 负责内省编排与 Schema model 装配：列表与数据库读取循环、找对象、列/主键/外键/索引读取、外键与索引分组、标准 action 文本词表、注释与空文本归一、连接打开失败时释放连接。它只引用 `SharpDb.Abstractions` 与 `System.Data.Common`，不引用 Core，也不引用任何 Driver。

共享项目是 Provider 侧的 internal implementation 库：类型保持 `internal`，通过 `InternalsVisibleTo` 开放给七个 Provider 程序集与共享测试项目，`IsPackable` 保持仓库默认的 false。它不实现 `IDatabaseProvider`，也不进入 `SharpDb.Abstractions`。

## 为什么

- locality：映射、分组、词表与连接脚手架的缺陷只修一处，七个 Provider 同时受益。
- leverage：新增数据库类型只写自己的 SQL 与引擎事实；共享 module 的 interface 就是测试 surface，用假 `DbDataReader` 即可测映射与分组，真实引擎行为继续由 `ProviderContractSuite` 验证。
- 不变量：各引擎 SQL 仍归自己的 Provider（ADR 0018 不受影响）；Core 不引用 Driver 与 Provider（ADR 0004）。

## 考虑过的方案

- **放进 `SharpDb.Abstractions`**：契约与 Schema model 项目会混入行为与 `DbDataReader` 依赖，拒绝。
- **抽象基类实现内省成员、子类 override hooks**：七个 Provider 绑到同一基类，`IDatabaseProvider` 的成员藏进基类，读一个 Provider 要在两个文件间来回跳；拒绝。
- **只共享静态 helper、Provider 保留编排**：最容易重复的编排仍要复制七份，拒绝。
- **源文件链接到各 Provider 程序集**：省掉新项目，但失去单一编译单元与直接的测试项目，拒绝。
