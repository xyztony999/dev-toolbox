<p align="center"><img src="assets/logo.svg" width="128" alt="DevToolbox logo"></p>

# DevToolbox

[![CI](https://github.com/xyztony999/dev-toolbox/actions/workflows/ci.yml/badge.svg)](https://github.com/xyztony999/dev-toolbox/actions/workflows/ci.yml)
[![Website](https://img.shields.io/badge/website-dev--toolbox.tonyxyz.com-a34b2a)](https://dev-toolbox.tonyxyz.com)
[![Release](https://img.shields.io/github/v/release/xyztony999/dev-toolbox?display_name=tag)](https://github.com/xyztony999/dev-toolbox/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](./LICENSE)
[![Go](https://img.shields.io/badge/Go-1.24+-00ADD8?logo=go&logoColor=white)](https://go.dev/)
[![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20Linux-lightgrey)](https://github.com/xyztony999/dev-toolbox/releases)

**语言：** 中文 · [English](./README.en.md)

官网：https://dev-toolbox.tonyxyz.com

多技术栈项目的开发环境与 Git 身份管理工具箱。以项目为入口，把"这个项目用哪套运行时、哪个 Git 身份"变成一眼可见、显式确认的一键操作。

- Go 共用业务核心：CLI 与桌面客户端调用同一应用服务。
- Windows 桌面客户端（WinUI3 原生应用，`clients/windows`）与 Linux 桌面客户端（Avalonia，`clients/linux`）；旧 Go WebView 宿主与 Vue 前端已移除。

由 ai-project-engine 工程流水线驱动：设计 → Gate 1 → 实现 → Gate 2，设计与验证报告随仓库维护（`workspace/`）。

## 当前能力

### 项目上下文

- 登记/扫描/重扫本机项目：识别 Git 工作树（含 worktree、嵌套仓库）与构建模块，提取版本要求（package.json engines、.nvmrc、pyproject、pom、Gradle toolchain/Wrapper），保留来源与置信度；只读，不运行项目脚本。

### 用户级运行时

- 七类工具（Node/Java/Maven/Gradle/Android SDK/Go/Python）的静态发现、检查与登记。
- 从固定 provider 下载并安全安装：预览计划（版本/镜像/校验/目标/体积）→ 显式确认 → 校验和验证 → staging 安全解包 → 原子归位；支持取消与 Android 分包部分重试。
- DevSwitch 用户级状态迁移（预览/备份/幂等导入）；全局默认只能显式设置，项目与会话选择不隐式改写全局。

### Git 身份

- 多身份档案（name/email/signingkey/gpg.format/自定义键/URL 重写/账号选择器），应用为全量覆盖：档案缺失的受管键被清除，不残留上一身份。
- dry-run 与真跑同一算法；多仓库批量逐仓出结果；includeIf 目录绑定（Windows gitdir/i 真实路径匹配，解绑前手改漂移警告）。
- 仓库扫描（✓/✗/⚠/⊕）、提交审计与 strict 门禁（mailmap 仅建议，不写 `.mailmap`）、只读 Git 体检、按仓库镜像推送、凭据账号经 git credential 协议直通 helper（token 不落盘不回显）。
- 旧 gitid 档案（config.json）预览/备份/幂等导入。

### 桌面客户端

- Windows 桌面客户端为 .NET WinUI3 XAML 原生应用（`clients/windows`）：导航壳 + 功能页（项目、运行时、Git 身份、设置、关于等）+ 内嵌区（远程管理、密钥面板、配置编辑器）+ 深浅色主题。
- 桌面客户端与 CLI 经命名管道 JSON-RPC 访问同一 Go 服务；桥接只开放白名单操作，异步执行不冻结窗口。
- 关于页可检查更新：启动后每天自动检查一次（可在设置关闭），只读取 GitHub Releases 的发布信息，不上传数据；有新版本时给出发布页链接，是否下载安装由你决定。
- 交付：Inno Setup 安装包（用户级，无需管理员、不改 PATH、不自动执行配置）或便携版 zip。

## 下载

预构建产物见 [Releases](https://github.com/xyztony999/dev-toolbox/releases)：

- **Windows 桌面客户端**：Inno Setup 安装包（用户级安装、无需管理员、不改 PATH、不自动执行配置）或便携版 zip。
- **Linux 桌面客户端（Avalonia）**：Debian/Ubuntu 的 deb，或 tar.gz 便携包（自包含，含桌面客户端与静态 CLI）；安装后命令行为 `dev-toolbox`、桌面入口为 `dev-toolbox-gui`（rpm 暂不提供，Fedora/RHEL 可用 tar.gz）。
- 全部产物附 SHA256SUMS 校验和。

## 构建

要求：Go ≥ 1.24；Windows 下另需 .NET SDK（WinUI3 客户端）。

```powershell
# 静态 CLI（无 CGO 依赖）
go build -o dist/dev-toolbox.exe ./cmd/dev-toolbox

# Windows 桌面客户端（WinUI3）
dotnet build clients/windows/src/DevToolbox.App/DevToolbox.App.csproj `
  -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 `
  -p:SelfContained=true -p:WindowsAppSDKSelfContained=true -p:WindowsPackageType=None
```

CLI 入口示例：

```text
dev-toolbox project scan <path>
dev-toolbox runtime discover [目录] / install <tool> <selector> --confirm
dev-toolbox runtime legacy devswitch inspect|preview|import
dev-toolbox git profiles / use <id> --confirm / current / bind <id> <dir> --confirm
dev-toolbox git scan / audit --expect <id> --strict / doctor
dev-toolbox git legacy preview|import
dev-toolbox update    # 检查更新，stdout 输出 JSON
```

## 安全边界

- 扫描与体检只读；不运行项目脚本、Wrapper、hook 或候选程序。
- 检查更新只向固定发布源发匿名只读请求，不上传任何数据，也不自动下载安装。
- 安装只写 DevToolbox 自有用户目录；不改 PATH、注册表、shell profile，不自动切换默认。
- Git 配置以 git 自身为事实源；只有显式确认的操作经 `git config` 写入。
- 凭据 token 只经 git credential 协议进系统 helper，不落档案、不进日志、不回显。
- 旧配置迁移先预览、备份、按来源摘要幂等导入；不抢占旧命令，不与旧工具同写旧文件。

更多说明见 [安全说明](./docs/security.md) · [用户手册](./docs/handbook.md)。

## 仓库结构

- `cmd/` `internal/`：CLI 与业务核心（project / runtimecatalog / runtimeinstall / userstate / gitidentity / ipc / session）。
- `clients/`：Windows WinUI3 桌面客户端（`clients/windows`）。
- `profiles/`：ai-project-engine 工程资产——业务知识（business / design / service / architecture 四类）、profile 契约与 doc-center 数据源，以及 2026-10~11 旧模块的历史设计归档。
- `docs/`：用户手册、安全说明、合并方向与技术栈盘点。
- `website/`：官网（Cloudflare Workers Static Assets）。
- `tools/`：静态盘点脚本与应用图标生成器。
- `workspace/`：现行设计工作区——D0–D4 设计、枚举池与模块状态索引（{ws.index}）。

## 迁移来源与致谢

本项目的 Git 身份语义来自 [gitid](https://github.com/xyztony999/gitid)，运行时管理与下载 provider 行为来自 [DevSwitch](https://github.com/xyztony999/devswitch)（均为同作者的先行项目，MIT）。迁移以原沙箱行为规格做对比回归，原项目保持独立可用。详见 [NOTICE](./NOTICE)。

第三方依赖：[ulikunitz/xz](https://github.com/ulikunitz/xz)（BSD-3-Clause）。

## 许可

[MIT](./LICENSE) © 2026 Xinyi Zhang
