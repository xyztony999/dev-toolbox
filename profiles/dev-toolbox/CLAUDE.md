# DevToolbox 业务知识入口

本轮用户确定新产品名、独立新项目与 Go 核心，并对现有项目做技术栈盘点。桌面宿主路线已经 ADR-010 修订为 Windows 原生 WinUI3（.NET XAML）+ Go 常驻服务，旧 WebView/Vue 前端已移除；Windows 客户端已交付并通过 Gate 1/2，业务模块按各自流水线陆续交付。

按需读取四类知识：

- `knowledge/business-concepts/index.md`：项目、模块、运行时、Git 身份和作用域。
- `knowledge/design-decisions/index.md`：确认项、工程方向和延后项。
- `knowledge/service-pool/index.md`：计划服务边界，不是已存在接口。
- `knowledge/architecture-choices/index.md`：技术栈、迁移边界与版本依据。

来源：`knowledge/source-index.md`。根目录 `docs/project-inventory.md`、`docs/project-inventory.json` 和 `docs/merge-direction.md` 为盘点与合并方向依据。业务规则由 profile assets 挂载。

工作区 `workspace/INDEX.md`（现行设计事实源）：client-framework 模块 D0–D4 完成、Gate 1/2 已执行（pass，门控无 warn 档，建议项以 note 承载）；repo-docs 模块 Gate 1 已 PASS；profiles/dev-toolbox/workspace/ 为 2026-10~11 旧模块的历史归档。
