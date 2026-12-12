# repo-docs PRD（仓库元数据与 CI 同步）

| 属性 | 值 |
|------|-----|
| 版本 | v1.0 |
| 状态 | 草稿 |
| 最后更新 | 2026-12-12 |

## 第一部分：PRD 概述

### 1.1 业务目标

校准 DevToolbox 仓库交付资产（README、官网、用户手册、AGENTS/CLAUDE 说明、CI 工作流、GitHub 仓库描述）的描述，使其与已确定的交付形态一致：桌面客户端为 Windows 原生 WinUI3（`clients/windows`），旧桌面应用（Go WebView 宿主 + Vue 前端）已移除，本仓库不再提供 Linux 分发。PRD 解决的不是产品运行时的变化，而是「文档与 CI 与事实状态的脱节」。

### 1.2 功能范围

**做什么**：

- README.md / README.en.md：移除 Linux 桌面/CLI 分发条目；移除「Go WebView 宿主 / Vue 前端」描述；桌面客户端改为 WinUI3；平台信息更新为 Windows 仅。
- AGENTS.md、CLAUDE.md：技术路线口径同步（Windows + WinUI3）。
- docs/handbook.md / docs/handbook.en.md：安装表格移除 Linux 桌面行；桌面客户端描述更新。
- 官网（website/public/index.html、main.js）：下载章节改为 Windows 版本；中英文文案同步。
- .github/workflows/ci.yml：Go 后端 job 仅保留 windows-latest；删除仅 Linux 执行的 gofmt 检查步骤。
- .github/workflows/release.yml：删除 linux CLI 便携目标（cli-portable 中 linux amd64/arm64）、删除 `linux-packages` 作业；Release notes 移除 Linux 条目。
- GitHub 仓库描述（gh repo edit）：新描述聚焦「Go 核心 + Windows 桌面（WinUI3）」，移除 WebView/Vue/Linux 表述。

**不做什么**：

- 不重新设计桌面客户端形态（WinUI3 已确定，见 client-framework 设计）。
- 不新增接口、页面、运行时分发；不提供 Linux。
- 不改动 Go 核心、命名管道服务、WinUI3 客户端代码。

### 1.3 角色

| 角色 | 职责 |
|------|------|
| 本机维护者 | 维护本仓库的交付资产文档与 CI 配置；通过菜单执行各校准操作 |

### 1.4 领域对象

| 领域对象 | 说明 |
|----------|------|
| 文档产物 | README 中英文、AGENTS/CLAUDE 说明、用户手册（docs/handbook 双语） |
| 官网产物 | index.html、main.js 文案（中英文） |
| 工作流配置 | .github/workflows/ci.yml、release.yml |
| 仓库元数据 | GitHub 仓库描述（外部设置） |

### 1.5 对象关系

- README 与手册中英文对源（中英文同步）；官网文案与 README 口径一致。
- CI 工作流文件与 Release 产物（仅 Windows）；CI 裁剪与 Release notes 条目同步。
- 旧桌面应用与 Linux 分发在所有文档与 CI 中一次性移除。

### D2-1: PRD 完备性检查 — 通过

功能类型：无接口（文档与 CI 变更不产生接口）。检查项：通用必检 G1-G5 全部通过；类型必检（T1-T9）不适用（无业务字段/状态流转/审批/查询/导出/集成/数据映射/幂等/输入输出）；加分项 N1-N4 记录（文档中英文同步、无残留 Linux 表述为 N 类约束，已在各文档校准项体现）。

## 第二部分：PRD 正文

### 2.1 业务规则

| # | 规则 | 说明 |
|---|------|------|
| R1 | 文档中英文同源 | README、手册、官网文案中英文必须同步 |
| R2 | 桌面仅 Windows | 桌面客户端描述固定为 Windows + WinUI3；不出现 Linux 桌面描述 |
| R3 | 旧桌面应用不在文档中 | README、仓库结构、第三方依赖等不得再出现 webview_go / Vue 前端描述 |
| R4 | CI 无 Linux | ci.yml / release.yml 不得出现 linux 目标、linux 作业与 Linux 分发说明 |
| R5 | GitHub 描述与口径一致 | 仓库描述更新为「Go 核心 + Windows 桌面（WinUI3）」 |

### 2.2 变更摘要

| 变更 | 影响文档/配置 |
|------|--------------|
| GitHub 描述更新 | GitHub 仓库设置（gh repo edit） |
| README 双语校准 | README.md、README.en.md |
| AGENTS/CLAUDE 口径同步 | AGENTS.md、CLAUDE.md |
| 手册校准 | docs/handbook.md、docs/handbook.en.md |
| 官网文案更新 | website/public/index.html、website/public/main.js |
| CI 矩阵裁剪 | .github/workflows/ci.yml |
| 发布链收敛 | .github/workflows/release.yml |
| Linux 移除 | 上述全部文件中的 Linux 表述 |
