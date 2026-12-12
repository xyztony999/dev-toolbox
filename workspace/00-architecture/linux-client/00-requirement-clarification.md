# 需求澄清报告：linux-client（Linux 桌面客户端）

> D0 产物 · 2026-12-12 · /pipeline 冷启动，主会话澄清，全部决策经用户逐项确认。

## 1. 需求原文

> 启动 /pipeline，咱们把新 Linux 客户端搭建出来。

承接的用户原始约束（2026-12-12）：「旧桌面应用已弃用并改用 WinUI3；在有为 Linux 构建桌面应用的新项目之前，我们不再有 Linux」。本模块即该"新项目"的第一个交付物：Linux 桌面客户端。

## 2. 概念解析与匹配结果

| 概念 | 匹配结果 | 判定 |
|------|---------|------|
| Linux 桌面客户端 | 无匹配（`internal/ipc/pipe_other.go` 为编译桩，非 Windows 既无监听器也无会话追踪） | 新增 |
| 每平台原生客户端 + Go 常驻服务 | **完全匹配** `client-framework`（ADR-010：Windows 首发 WinUI3，macOS/Linux 仅留架构位） | 复用架构位落地 |
| 命名管道 JSON-RPC 通道 | 部分匹配：契约（73 方法 + 2 通知）可零改名复用，**传输介质不匹配**（命名管道仅 Windows） | 增强（新增平行传输） |
| Go 常驻服务生命周期/握手/保活/背压/空闲退出 | 完整匹配 `internal/ipc` 现有实现（GC-10~16 已把这些纪律升为栈规则） | 复用并补平台适配 |
| 分发（deb/rpm/tar.gz） | 部分匹配 `tools/packaging/build-linux-packages.sh`（2026-12-12 按裁定保留；CLI 分支可用，GUI 分支依赖行来自已退役的 WebView 客户端，需重写） | 增强 |
| CI/release 的 Linux 目标 | 匹配历史（release.yml 曾含 linux CLI 目标与 `linux-packages` 作业，2026-12-12 已移除） | 恢复并按新客户端调整 |

**需求类型判定**：新增 + 增强。新增 Linux 客户端与 Unix socket 传输；增强服务端平台适配、发布链与栈资产。

## 3. 已确认的决策（用户逐项确认，2026-12-12）

| # | 决策点 | 结论 |
|---|--------|------|
| 1 | 客户端技术栈 | **Avalonia（C#）**。与 Windows 侧的 XAML+MVVM、Core 分层、DTO 与主题归一化最同构，View/ViewModel 经验可平移 |
| 2 | IPC 传输 | **Unix domain socket**。与命名管道平行：抽象路径 `\0dev-toolbox` 语义由 socket 文件路径/摘要承载；socket 文件权限 0600 限当前用户，语义对齐现有 DACL 纪律（GC-10） |
| 3 | 本次交付范围 | **一次到位全量等价**：照 `client-framework` 先例，现有全部功能视图（项目/运行时/运行时安装/Git 身份含迁移与密钥/会话/设置/关于 + 远程管理与档案编辑内嵌区）在 Linux 客户端全量重写，功能无空窗 |
| 4 | 服务端是否同改 | **一起改**：`internal/ipc` 增加 Unix socket 适配器，使 `serve` 可在 Linux 运行；D3 契约零改名 |
| 5 | 分发形态 | **deb / rpm / tar.gz**：复用保留的 `tools/packaging/build-linux-packages.sh`（CLI 分支开箱可用，GUI 分支依赖行按 Avalonia 运行时重写）；release.yml 恢复 Linux 目标 |
| 6 | 契约口径 | **零改名沿用** D3 现有 73 方法 + 2 通知；只新增传输层，不借机重整方法名/字段/错误码 |

## 4. 业务边界

- 模块：`linux-client`；域：`platform`。
- **Go 核心业务领域不变**：Project / Repository / Module / RuntimeRequirement / RuntimeInstallation / GlobalRuntimeSelection / IdentityProfile / LocalBinding / SessionOverride / EffectiveContext / ApplyPlan / Diagnostic 全部沿用；客户端只展示与发起结构化请求（产品纪律 4）。
- 变化的是「应用出口」的传输与承载形态：新增 Unix domain socket 传输（与命名管道平行）；新增 Avalonia 客户端。Windows 客户端（`clients/windows`）作为既交付物保持独立可用，**不因本次改动回归**。
- macOS 仍不在范围（ADR-010：另行讨论）；本模块的平台差异只做 Linux。
- 分发只覆盖 Linux（GUI + CLI）；Windows 产物链不变。

## 5. 用户 / 实体 / 状态 / 规则 / 集成

- **用户类型**：不变——本机开发者，无服务端、无账号系统。
- **核心实体**：沿用 client-framework 的实体集；新增技术实体：Unix socket 端点（路径/权限/单实例互斥）、Avalonia 窗口/导航壳、Linux 打包产物。
- **状态流转**：无新增业务状态流；服务生命周期仍 ready→idle-exiting→stopped，传输层换为 Unix socket 后语义不变（GC-13）；事件流（`event.install`/`event.settings`）语义不变。
- **业务规则**：沿用产品纪律与 GC-10~16；新增/落实三条：
  1. 服务单实例互斥语义在 Unix socket 上以「socket 路径已存在且可连接」判定；残留僵尸 socket 文件不影响启动（见 D3 D-LNX-*）；
  2. socket 文件权限 0600、目录 0700，仅当前用户可连接；
  3. 客户端与服务版本配对失败即断（握手不变），禁止降级运行。
- **集成关系**：Avalonia 客户端 ↔ Go 服务（Unix socket JSON-RPC，NDJSON 帧不变）；CLI 与桌面客户端仍共用同一服务；打包器同时产出 GUI 与 CLI 包。

## 6. 澄清完成判定

- [x] 所有业务概念已匹配或标注为新增
- [x] 业务边界已确认（模块 linux-client / platform 域；macOS 明确排除）
- [x] 涉及的用户类型已明确（本机开发者）
- [x] 核心实体和关系已识别（实体集沿用 + 3 个新技术实体）
- [x] 状态流转已确认（无新增业务状态；服务生命周期语义保持）
- [x] 关键业务规则已确认（产品纪律 + GC-10~16 + 3 条传输层新规则）
- [x] 集成关系已明确（Unix socket JSON-RPC；CLI 共用服务；打包器双产物）

**D0 完成。**

## 7. 留给 D1 的设计输入（非阻塞，D1 裁定）

1. 仓库布局：建议 Linux 客户端独立目录 `clients/linux/`（与 `clients/windows` 对称，Avalonia 解决方案 + Core/App 分层镜像 Windows 侧）；Go 服务端改动只限 `internal/ipc` 传输适配层。
2. 平台抽象落点：`pipe_windows.go` / `pipe_other.go` 的 `listener`/`dialPipe` 接口是否直接具现为 Unix socket（二选一：扩展 `pipe_other.go` 为 `sock_unix.go`，或在同一文件内按 GOOS 分支），需在 D1 裁定并保持 GC-02 纪律。
3. 单实例互斥的 Unix 语义：管道名占用 → 改为「socket 路径存在且 `net.Dial` 成功」；启动时清理陈旧 socket 文件的边界（属本产品创建才可删）。
4. ViewModel/主题/DTO 的复用边界：Core 层的 RPC 客户端、DTO 与主题归一化应抽到跨客户端共享（候选：`clients/shared/` 或在两个仓内各保留一份等价实现按 D4 备案）——D1 给出裁定。
5. 14 视图 → Avalonia 页面/导航映射；主题体系（深浅色 + accent）在 Avalonia 的等效物。
6. 分发与 CI：release.yml 恢复 Linux 目标（GUI + CLI）；打包脚本 GUI 分支按 Avalonia 运行时重写依赖行；是否需要 AppImage 另行讨论（本次不做）。
7. 栈资产：Linux/Avalonia 前端栈 profile 建档建议（与 `windows-winui3` 对称的 `linux-avalonia`），归栈资产治理跟进项。