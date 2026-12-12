# 需求澄清报告：repo-docs（仓库元数据与 CI 同步）

> D0 产物 · 2026-12-12 · 主会话澄清（会话编排模式；本会话无提问工具，决策以本报告固化，见「已确认的决策」）。

## 1. 需求原文

> update github description, readme, website and all relevant documents. Then, update ci to the latest situation (since we deprecated the old desktop app and use WInUI3 instead, we do not have Linux anymore until we have a new project to build desktop app for Linux)

## 2. 概念解析与匹配结果

| 概念 | 匹配结果 | 判定 |
|------|---------|------|
| GitHub 描述 | 匹配 GitHub 仓库设置（外部元数据，经 `gh repo edit` 可改） | 新增/更新 |
| README.md / README.en.md | 匹配仓库根 README 双语文件 | 更新 |
| 官网网站 | 匹配 `website/`（index.html、main.js 文案、网站 README） | 更新 |
| 相关文档 | 匹配 `AGENTS.md`、`CLAUDE.md`、`docs/handbook.md` / `docs/handbook.en.md`、`docs/merge-direction.md` | 更新 |
| CI | 匹配 `.github/workflows/ci.yml`、`.github/workflows/release.yml` | 更新 |
| 旧桌面应用 | 匹配 client-framework 设计决策（webview_go 宿主 + Vue 前端已移除，WinUI3 客户端位于 `clients/windows`） | 参照，本文只做残留文案裁剪 |
| WInUI3 | 匹配 `clients/windows`（.NET WinUI3 XAML 原生客户端） | 现状 |
| Linux | 匹配 CI/release 中的 Linux 目标与文档中的 Linux 桌面/CLI 分发说明 | 移除（本仓库不再有 Linux 分发） |

**需求类型判定**：修正 + 增强。对现有交付资产（README/官网/手册/CI）做内容校准与矩阵裁剪；不新增业务能力。

## 3. 已确认的决策（2026-12-12；主会话按会话编排模式执行，无提问工具，决策以本报告固化）

| # | 决策点 | 结论 |
|---|--------|------|
| 1 | GitHub 仓库描述 | 用 `gh repo edit` 更新；新描述聚焦「Go 核心 + Windows 桌面（WinUI3）」，移除 WebView/Vue/Linux 表述 |
| 2 | README 双语 | README.md / README.en.md 同步：移除 Linux 桌面/CLI 分发条目、移除「Go WebView 宿主 / Vue 前端」描述，桌面客户端改为 WinUI3（`clients/windows`），平台徽标改为 Windows |
| 3 | 官网网站 | `website/public/index.html` 下载章节改为 Windows 版本；`website/public/main.js` 中英文文案同步；`website/README.md` / `README.en.md` 无 Linux 表述（核对后保持） |
| 4 | 相关文档 | `AGENTS.md`、`CLAUDE.md`、`docs/handbook.md` / `docs/handbook.en.md`、`docs/merge-direction.md` 同步：桌面客户端为 WinUI3（Windows），不提供 Linux |
| 5 | CI ci.yml | backend matrix 裁剪为 `windows-latest`；gofmt 步骤保留在 Windows job（.gitattributes 的 *.go eol=lf 消除原「换行差异」顾虑） |
| 6 | CI release.yml | 删除 linux CLI 便携目标（cli-portable 中 linux amd64/arm64）、删除 `linux-packages` 作业；Release notes 移除 Linux 条目 |
| 7 | Linux | 本仓库不再发布任何 Linux 产物；待有新项目时再评估（按用户确认） |

## 4. 业务边界

- 模块：`repo-docs`；域：`platform`。
- 变更面：仓库级外部元数据（GitHub 描述）、发布文档（README 中英文、官网页面、用户手册、AGENTS/CLAUDE）、CI 工作流文件。
- 不变更：Go 核心、命名管道服务、WinUI3 客户端代码与实现；不新增接口、不新增页面、不新增运行时分发。

## 5. 用户 / 实体 / 状态 / 规则 / 集成

- **用户类型**：不变——本机维护者（开发者）；无服务端、无账号系统。
- **核心实体**：文档产物（README 中英文、官网页面文案、用户手册、AGENTS/CLAUDE 说明）、工作流配置（ci.yml / release.yml）、仓库描述（GitHub 设置）。
- **状态流转**：无新增业务状态；CI 各作业的触发条件随 workflow 文件更新。
- **业务规则**：文档中英文同源；桌面仅 Windows（WinUI3）；CI 只在 Windows 上运行桌面/Go 后端；不发布 Linux。
- **集成关系**：gh CLI ↔ GitHub（仓库描述）；GitHub Actions ↔ `.github/workflows/*`；官网 ↔ GitHub Releases（下载入口）。

## 6. 澄清完成判定

- [x] 所有业务概念已匹配或标注为新增
- [x] 业务边界已确认（模块 repo-docs / 域 platform）
- [x] 涉及的用户类型已明确（本机维护者）
- [x] 核心实体和关系已识别
- [x] 状态流转已确认（无新增）
- [x] 关键业务规则已确认（中英文同步 + Windows 仅 + 不发布 Linux）
- [x] 集成关系已明确

**D0 完成。**

## 7. 留给 D1 的设计输入（非阻塞，D1 裁定）

1. 旧桌面应用（Go WebView 宿主 + Vue 前端）已按 client-framework 设计确定移除；本模块只做残留文案与 CI 裁剪，不重新设计桌面形态。
2. 桌面客户端现为 WinUI3（`clients/windows`），CI 已有 windows 桌面构建步骤（ci.yml client job；release.yml gui-windows job）。
3. CI 当前含 Linux：ci.yml backend matrix（ubuntu/windows）、release.yml cli-portable linux 目标、`linux-packages` 作业。本次裁剪。
4. 涉及文件清单：README.md / README.en.md、AGENTS.md、CLAUDE.md、docs/handbook.md / .en.md、docs/merge-direction.md、website/public/index.html、website/public/main.js、website/README.md / .en.md（核对后可能无改动）、.github/workflows/ci.yml、.github/workflows/release.yml、GitHub 仓库描述（gh repo edit）。
