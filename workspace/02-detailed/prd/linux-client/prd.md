# linux-client PRD（Linux 桌面客户端）

| 属性 | 值 |
|------|-----|
| 版本 | v1.1 |
| 状态 | 草稿 |
| 最后更新 | 2026-12-25 |
| 模块 / 域 | linux-client / platform |
| v1.1 上游 | 检查更新增量 D0 报告：workspace/00-architecture/client-framework/00-requirement-clarification-check-update.md（本模块同步等价实现） |

## 第一部分：PRD 概述

### 1.1 业务目标

在 Linux 上提供与 Windows 行为一致的桌面出口：Avalonia 原生客户端 + Unix domain socket 传输 + 服务端平台适配，一次到位全量等价（功能无空窗），分发 deb / rpm / tar.gz。解决的不是新业务能力，而是「Linux 用户此前完全没有图形化出口，且服务在 Linux 上无法监听」的缺口。

### 1.2 功能范围

**做什么**：

- 服务端（Go）：`internal/ipc` 增加 Unix domain socket 传输适配器，使 `serve` 可在 Linux 运行；单实例互斥、访问控制、生命周期、帧协议、背压、握手与保活语义按 GC-10~16 在 Unix socket 上等价落实；**契约零改名**（方法集合随上游 client-framework 契约演进：v1.0 时 73 方法 + 2 通知；v1.1 增量起为 75 方法 + 2 通知，见 FR-LNX-10）。
- 客户端（C#/Avalonia）：`clients/linux` 新建解决方案，Core（RPC 客户端/帧 IO/DTO/主题归一化）+ App（导航壳 + 六导航区 + 三内嵌区 + 四控件 + 档案编辑对话框），与 Windows 侧功能逐项等价。
- 分发与 CI：`tools/packaging/build-linux-packages.sh` 的 GUI 分支按 Avalonia 运行时重写依赖行；`release.yml` 恢复 Linux 目标（GUI + CLI）。
- 栈资产：`linux-avalonia` 前端栈 profile 建档建议（归治理跟进，不阻塞本模块交付）。
- **v1.1 增量（检查更新，与 Windows 侧等价）**：关于页手动检查与提示条、导航「关于」项红点、设置页自动检查开关；规则与状态持有在共用 Go 服务，本模块只承载 Avalonia 呈现。

**不做什么**：

- 不做 macOS（ADR-010：另行讨论）。
- 不改任何业务方法语义、字段、错误码、事件名（零改名，D0 决策 6）。
- 不做系统托盘；不做 AppImage/Flatpak（本轮不做，另行讨论）。
- 不回退 Windows 客户端任何能力；不改 Windows 传输。
- 检查更新不下载、不安装、不做托盘通知（与 Windows 侧同一边界，D0 检查更新报告 §4）。

### 1.3 角色

| 角色 | 职责 |
|------|------|
| 本机开发者 | 安装并使用 Linux 客户端与 CLI；无服务端、无账号系统 |

### 1.4 领域对象

复用 client-framework 的领域对象集（服务实例 ServiceInstance 为聚合根；通道连接、事件订阅、管道端点、版本配对为域内对象）。Linux 侧新增/替换的技术实体：

| 领域对象 | 说明 |
|----------|------|
| UnixSocketEndpoint | Unix domain socket 端点（路径、目录权限 0700、文件权限 0600、单实例互斥语义）——替换 Windows 的 PipeEndpoint |
| AvaloniaShell | Linux 客户端导航壳与窗口（对应 Windows 的 WinUI3 壳） |
| LinuxPackageArtifact | deb/rpm/tar.gz 产物实体（客户端 + CLI 双装） |

### 1.5 对象关系

- AvaloniaShell → UnixSocketEndpoint → ServiceInstance：客户端经 socket 通道访问服务实例，方法与事件契约与 Windows 完全一致。
- LinuxPackageArtifact → {AvaloniaShell, ServiceInstance 可执行件}：安装包同时承载两者，版本一致。
- 与 Windows 侧关系：两平台共用同一领域模型与契约，仅传输介质与承载形态不同；客户端 ViewModel 逻辑等价（D4 备案偏差）。

### D2-1: PRD 完备性检查 — 通过

功能类型：工具 + 集成对接混合型（服务端平台适配含与 OS 的集成；客户端为工具类接口族）。检查项：G1~G5 全部通过；T9（输入输出规格）通过（§3）；T6/T7/T8（对接系统/数据映射/幂等策略）通过（§6 集成规格）；T2/T3/T4/T5（状态流转/审批/台账/导出）不适用或透传（§4 状态机沿用声明）；N1~N4 记录（§7~§10）。

## 第二部分：PRD 正文

### 2.1 功能需求

| # | 需求 | 验收 |
|---|------|------|
| FR-LNX-01 | 服务端在 Linux 可 `serve` 监听并接受连接 | 真机 `dev-toolbox serve` 启动；客户端可连接并完成握手 |
| FR-LNX-02 | Unix socket 单实例互斥 | 第二实例秒退（退出码 0）；僵尸 socket 文件不阻塞启动 |
| FR-LNX-03 | Unix socket 访问控制 | socket 文件 0600、目录 0700；其他用户无法连接 |
| FR-LNX-04 | 契约零改名 | 方法/通知逐一与 D3 `api-client-framework.md` 比对一致（v1.1 增量起含检查更新两方法，总数 75 + 2 通知） |
| FR-LNX-05 | 客户端全量等价 | Windows 侧 14 视图 + 4 控件 + 1 对话框在 Linux 侧全部可达且功能等价 |
| FR-LNX-06 | 主题体系等价 | 深浅色 + 跟随系统 + 自定义强调色；归一化规则与 Windows 一致 |
| FR-LNX-07 | 长时操作 | 进度/取消/防抖/断线重连与任务状态对齐 |
| FR-LNX-08 | 打包与安装 | deb/rpm/tar.gz 产物可安装、可升级、可卸载且保留数据 |
| FR-LNX-09 | CI 恢复 Linux 目标 | release.yml 产出 Linux GUI + CLI 产物并挂 Release |
| FR-LNX-10 | 检查更新等价（v1.1） | 关于页手动检查五态呈现、「打开发布页」（app.open kind=repo 白名单）、设置页自动检查开关（默认开）、导航「关于」项红点（出现/消失时机与 Windows 侧一致）；自动/手动检查均走共用 Go 服务（app.checkUpdate），本侧不复制规则 |

### 2.2 非功能需求

| # | 需求 |
|---|------|
| NFR-1 | 服务启动到可连接 ≤ 2s（本机空闲）；客户端就绪提示可见 |
| NFR-2 | 客户端内存与启动开销不高于 Windows 侧一个量级（Avalonia 自包含） |
| NFR-3 | 全部测试在 Linux 真机或容器执行；不得用 Windows 结论冒充（GC-08/GC-09） |

### 2.3 状态机

沿用服务生命周期 ready → idle-exiting → stopped（D-IPC/GC-13），传输替换后语义不变；无新增业务状态。

### 2.4 业务规则

沿用产品纪律 1~10 与 GC-10~16；新增三条传输层规则（D0 §5）：僵尸 socket 清理边界、0600/0700 权限、握手失败即断禁止降级。

### 2.5 异常场景

| # | 场景 | 行为 |
|---|------|------|
| E-1 | 服务已在运行（socket 可连接） | 新进程退出码 0；客户端直接连接既有服务 |
| E-2 | socket 文件存在但无人监听（僵尸） | 清理本产品创建的残留后重建；清理失败给明确错误 |
| E-3 | 客户端版本与服务不配对 | 握手错误帧后断开，阻断页提示升级 |
| E-4 | 断线 | 自动重连 + 重握手 + 重订阅；进度以 `runtime.install.status` 对齐 |
| E-5 | 事件队列溢出 | 保留终态、丢弃中间进度；1 秒 3 次溢出断开（与 Windows 一致） |
| E-6 | 检查更新网络异常（v1.1） | 手动检查在关于页如实显示原因；自动检查静默；与 Windows 侧行为一致（client-framework PRD FR-P02-05） |

## 更新记录

| 版本 | 日期 | 更新说明 |
|------|------|---------|
| v1.0 | 2026-12-12 | 初始版本：Avalonia 客户端 + Unix socket 传输 + 打包 CI；契约零改名（73 方法 + 2 通知） |
| v1.1 | 2026-12-25 | 检查更新增量（D0 报告见 client-framework 模块，本模块同步）：§1.2 范围补检查更新等价项与不做边界；FR-LNX-04 计数口径随上游契约演进（75 方法 + 2 通知）；新增 FR-LNX-10（检查更新等价）与 E-6；本模块不新建服务端规则——查询/比较/窗口/状态均在共用 Go 服务 |