# 需求澄清报告：client-framework（客户端框架跨平台适配）

> D0 产物 · 2026-12-10 · 主会话澄清，全部决策经用户逐项确认。本报告作为 D1 架构设计的输入。

## 1. 需求原文

> 将客户端框架为每个平台重新做适配，Windows 就用 WinUI3，MacOS 和 Linux 另行讨论。

## 2. 概念解析与匹配结果

| 概念 | 匹配结果 | 判定 |
|------|---------|------|
| 客户端框架 | 部分匹配 `internal/desktop`（webview_go 宿主 + JSON 桥接 ~20 组操作 + 自绘标题栏/对话框） | 架构级修正 |
| WinUI3 / 平台原生客户端 | 无匹配 | 新增 |
| Go 应用服务 | 匹配现有 Go 核心（`internal/*` 服务层 + `cmd/dev-toolbox` CLI） | 复用并改造暴露形态 |
| 命名管道 JSON-RPC 服务 | 无匹配 | 新增 |
| exe 安装包 / CI 分发 | 部分匹配现有发布流程（dist/ 产物 + GitHub Releases + RPM） | 增强 |

**需求类型判定**：架构级修正 + 新增。推翻 ADR-002「Go WebView 单一宿主覆盖全平台」路线，改为「每平台原生客户端 + Go 常驻服务」。ADR-002 需在 D1 修订并记录新 ADR。

## 3. 已确认的决策（用户逐项确认，2026-12-10）

| # | 决策点 | 结论 |
|---|--------|------|
| 1 | WinUI3 角色 | **方案 A：原生重写 UI**。Windows 客户端为 .NET WinUI3 XAML 原生应用，14 个现有视图全部重写；Vue/AntD 前端退役 |
| 2 | 旧客户端去留 | **移除**。webview_go 宿主 + Vue 前端代码删除，go-webview-vue3-antd 栈的前端角色终结；macOS/Linux 方案另行讨论，不在本次范围 |
| 3 | Go 服务暴露形态 | **常驻服务 + 命名管道 JSON-RPC**（请求/响应 + 事件通知，覆盖安装进度/取消等长时操作，语义沿用现有桥接）；管道 ACL 限当前用户（凭据不广播纪律）；CLI 与未来托盘复用同一服务 |
| 4 | 本次交付范围 | **一次到位全量重写**：框架 + IPC + 全部 14 个视图，功能无空窗；交付后删除旧客户端 |
| 5 | 分发形态 | **传统 exe 安装包**：CI 沿用 GitHub Releases，挂 setup.exe（Inno Setup/NSIS 类；per-user 免管理员；内含 .NET 自包含运行库 + Windows App SDK 运行库 + Go 服务 exe）；暂无签名证书（接受 SmartScreen 提示）；不做 MSIX |
| 6 | 托盘 | **本次不含**（旧客户端本无托盘，不算功能回退）；框架稳定后另开流水线 |

## 4. 业务边界

- 模块：`client-framework`；域：`platform`。
- Go 核心领域不变：Project / Repository / Module / RuntimeRequirement / RuntimeInstallation / GlobalRuntimeSelection / IdentityProfile / LocalBinding / SessionOverride / EffectiveContext / ApplyPlan / Diagnostic 等概念全部沿用。
- 变化的是「应用出口」的 UI 形态：桌面 UI 从 Web 技术栈（WebView+Vue）换为 Windows 原生技术栈（WinUI3）；领域架构 v2.0 纪律保持——会话仍由 Go 服务启动，是唯一应用出口。
- macOS / Linux：明确不在本次范围，方案待后续讨论（新架构的平台抽象设计应为二者留位，但不得实现未验证的平台代码）。

## 5. 用户 / 实体 / 状态 / 规则 / 集成

- **用户类型**：不变——本机开发者，无服务端、无账号系统。
- **核心实体**：领域实体不变；新增技术实体：Go 服务进程（单实例）、命名管道通道（RPC + 事件通知）、WinUI3 窗口/导航壳、Windows 安装器。
- **状态流转**：无新增业务状态流；运行时安装进度事件流改经 IPC 通知推送，语义与现有 `runtime.install.events` 一致。
- **业务规则**：沿用产品纪律——凭据不落盘/不广播、扫描不自动执行脚本、项目环境优先作用于启动的会话/子进程、GUI 不能改写已打开的父终端、测试隔离 HOME/Git 配置。新增：服务单实例互斥（命名管道），管道仅当前用户可连接。
- **集成关系**：WinUI3 客户端 ↔ Go 服务（命名管道 JSON-RPC）；CLI ↔ 同一 Go 服务；安装器打包两者；CI 产出 setup.exe 挂 GitHub Releases。

## 6. 澄清完成判定

- [x] 所有业务概念已匹配或标注为新增
- [x] 业务边界已确认（模块 client-framework / platform 域）
- [x] 用户类型已明确
- [x] 核心实体和关系已识别
- [x] 状态流转已确认（无新增，事件流改道 IPC）
- [x] 关键业务规则已确认（沿用 + 两条新增）
- [x] 集成关系已明确

**D0 完成。**

## 7. 留给 D1 的设计输入（非阻塞，D1 裁定）

1. 仓库布局：建议 WinUI3 客户端独立目录（如 `clients/windows/`），Go 服务层位置尽量少动；旧 `internal/desktop` + `frontend/` 的删除边界。
2. 技术基线：建议 .NET 8 LTS + Windows App SDK 1.5+ + CommunityToolkit.Mvvm；D1 锁定版本。
3. 服务生命周期：客户端拉起/连接已有实例的握手、单实例互斥、UI 关闭与会话子进程脱离（不被连带杀死）、服务空闲退出策略。
4. 14 个视图 → WinUI3 页面/导航映射；主题体系（现有深浅色 theme.ts → XAML 资源字典）。
5. 现有 ~20 组桥接操作 → RPC 方法/通知的映射表（D3 契约设计核心输入）。
6. 栈资产治理（流水线外跟进）：go-webview-vue3-antd 栈角色终结、winui3 新栈 profile/规则/编排 agent 的建档建议。
7. CI 打包链路扩展：Inno Setup/NSIS 脚本 + workflow 改造（沿用 GitHub Releases）。
