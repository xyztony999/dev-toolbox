# DevToolbox Linux 客户端 API 设计（Unix domain socket JSON-RPC 契约）

| 属性 | 值 |
|------|-----|
| 版本 | v1.1 |
| 状态 | 草稿 |
| 最后更新 | 2026-12-25 |
| 模块 / 域 | linux-client / platform |
| 契约形态 | 本地 IPC：**Unix domain socket** 上的 JSON-RPC 2.0（方法调用 + 事件通知）——非 HTTP；与 Windows 命名管道契约**完全平行，方法集合零改名**（随上游契约演进：v1.0 时 73 方法 + 2 通知；上游 v1.2 检查更新增量起为 75 方法 + 2 通知） |
| 上游输入 | prd.md v1.1、domain-model.md v1.1（workspace/02-detailed/prd/linux-client/）；D1 application-arch.md 附录A/B/C；上游平行契约 v1.2（检查更新增量） |
| 平行契约 | `workspace/02-detailed/api/client-framework/api-client-framework.md`（Windows 命名管道契约）——本文档只定义传输层差异，方法/字段/错误码/事件一律引用该文档，不重复定义 |
| 技术规约 | profiles/go-core/skills/core-specs/SKILL.md（操作名/请求响应字段/作用域/配置事实源/受管键/副作用/幂等/取消/错误与部分失败） |

## 1. 模块设计概述

### 1.1 业务背景及目标

Linux 客户端（Avalonia）与 Windows 客户端（WinUI3）共用同一 Go 常驻服务与同一套 RPC 语义，差别只在传输介质：Windows 用命名管道，Linux 用 Unix domain socket。本文档解决：Linux 侧以什么端点、什么权限、什么单实例语义、什么握手/保活/背压/空闲退出语义承载**完全相同**的方法集合（随上游契约演进，当前 75 方法 + 2 通知，含 v1.2 检查更新增量：app.checkUpdate / settings.setUpdateCheck），使 Avalonia 客户端可独立编码而无需了解全局架构。服务对象：本机开发者（唯一用户类型，无权限体系）。

### 1.2 边界说明

**做什么**：定义 Unix domain socket 端点（路径/权限/单实例）、与 Windows 平行的连接握手/保活/订阅/版本配对/空闲退出语义、传输层新增的稳定错误码，并逐项声明与 Windows 契约的等价关系。

**不做什么**：

- 不重新定义任何方法、参数、响应字段、错误码、事件名（零改名，D0 决策 6）——一律引用 `api-client-framework.md` §4.4；
- 不定义 HTTP/REST、鉴权令牌、角色权限矩阵；
- 不支持 batch、压缩、TLS（socket 文件权限即访问控制）；
- 不承载业务数据持久化契约（无库表，用户数据归各业务上下文）。

### 1.3 设计决策

| # | 决策 | 内容与理由 |
|---|------|-----------|
| D-LNX-1 | 传输与帧 | Unix domain socket；帧协议与 Windows **完全一致**：NDJSON（UTF-8，每行一条 JSON-RPC 2.0 消息），单帧上限 8MB，超限回错误帧并断开该连接。零改名的收益：客户端/服务端可按同一份契约文档两端编码 |
| D-LNX-2 | 端点路径 | 运行期目录优先：`$XDG_RUNTIME_DIR/dev-toolbox/service.sock` → 回退 `$XOF_STATE_HOME`/`$HOME/.local/state/dev-toolbox/service.sock`。sun_path 上限 108 字节，超限时回退到更短的散列路径并在错误中说明，禁止静默截断 |
| D-LNX-3 | 访问控制 | socket 所在目录 0700、socket 文件 0600（umask 不影响其最终权限，显式 chmod）；仅当前用户可连接——语义等价于 Windows 的受保护 DACL「仅当前用户」（GC-10） |
| D-LNX-4 | 单实例互斥 | 与 Windows 的 `FILE_FLAG_FIRST_PIPE_INSTANCE` 语义对齐：**socket 路径存在且 `net.Dial` 成功 → 已有服务在运行，新进程直接退出（退出码 0）**；存在但 Dial 失败 → 判定为本产品此前残留的僵尸 socket，**仅当该路径位于本产品目录内**才删除重建；位于别处或删除失败 → 报 `IPC_ENDPOINT_BUSY` 并退出（非 0） |
| D-LNX-5 | 服务发现/拉起 | 客户端连接顺序与 Windows 一致：先 Dial 既有端点 → 失败则拉起服务 → 轮询就绪（hello 成功）→ 超时给明确错误。拉起候选路径：客户端 exe 同目录、PATH、安装目录（`/usr/lib/dev-toolbox` 或便携包内） |
| D-LNX-6 | 生命周期 | ready → idle-exiting（宽限 30s，自启动与断开两态起算）→ stopped（进程退出码 0）；活跃会话子进程阻止空闲退出。与 Windows 语义逐条一致，仅「断开感知」由 socket `Close`/`Read` EOF 触发（命名管道的 `Disconnect` 无对应物，由读循环 EOF 等价实现） |
| D-LNX-7 | 保活与判死 | 客户端每 ≤15s 发 `service.ping`；服务端对任一连接 45s 无任何帧判死并断开。与 Windows 一致 |
| D-LNX-8 | 事件与背压 | `channel.subscribe`/`channel.unsubscribe` + `event.install`/`event.settings`；每连接队列上限 256，保留终态、可丢弃带 sequence 的中间进度，1 秒 3 次溢出断开。与 Windows 一致 |
| D-LNX-9 | 传输层新增错误码 | `IPC_ENDPOINT_BUSY`（端点被非本产品残留占用/删除失败）、`IPC_ENDPOINT_PATH_TOO_LONG`（sun_path 108 字节上限且无法回退）、`IPC_TRANSPORT_UNSUPPORTED`（平台无适配器，兼容既有 `ErrNamedPipeUnsupported` 语义的泛化）。既有稳定码集合不变 |
| D-LNX-10 | 功能类型判定 | 同 client-framework：**工具类**（单服务接口族模式），章节按工具类裁剪；本文档不重复方法清单，只做传输层定义 + 等价性核对 |

### 1.4 领域对象总览

聚合根：**服务实例 ServiceInstance**（域内对象：UnixSocketEndpoint、ChannelConnection、EventSubscription、VersionPair；关联领域对象：InstallTask、ClientSettings、Project、IdentityProfile、SessionOverride、LegacyContext）。分类与字段见 `workspace/02-detailed/prd/linux-client/domain-model.md` §2~§3。

### 1.5 上下文映射

| 关系 | 模式 | 说明 |
|------|------|------|
| Avalonia 客户端 → 服务 | 遵奉者 + PL | 帧协议 + 方法 + 错误码表即发布语言；客户端完全遵循 |
| 客户端 ↔ Windows 契约 | 共享内核（PL） | 同一契约文档；两端仅传输差异 |
| 服务 ↔ 业务上下文 | 进程内协作 | 业务模块处理器挂载于服务进程，无跨进程契约 |
| 外部系统 | 无 | GitHub Releases 为用户侧下载行为 |

## 2. 跨聚合根设计

不适用：本模块单聚合根（服务实例）。

## 3. 应用/基础设施层设计

### 3.1 接口规范（传输层）

**帧**：与 Windows 契约逐字节一致（请求/响应/通知三种帧形态、保留数值码、`-32000 + data.code` 业务错误形态、部分失败 `error.data.partial`），见 `api-client-framework.md` §3.1——本文档不重复。

**端点与连接**：

- socket 路径：`$XDG_RUNTIME_DIR/dev-toolbox/service.sock`（D-LNX-2）；
- 客户端 `net.Dial("unix", path)`，超时沿用现有 dial 超时参数；
- 服务端 `net.Listen("unix", path)` 后立即 `Chmod(path, 0600)`、父目录 `MkdirAll(dir, 0700)` 并 `Chmod(dir, 0700)`；
- 连接断开：读循环读到 EOF/错误即视为断开（等价于 Windows 的 hangup/Disconnect 路径）。

**权限守卫**：① socket 0600/目录 0700（D-LNX-3，对应 Windows 的管道 ACL）；②破坏性操作显式 `confirm:true`；③乐观并发 `expectedRevision`/`expected*Digest`。三条与 Windows 契约完全一致。

**顺序约束**：`service.hello` 必须为连接后第一帧；版本不配对 → 回 `VERSION_MISMATCH` 错误帧后关闭连接。与 Windows 一致。

### 3.2 依赖与约束

- GC-02：Unix socket 为平台 OS 适配器（build tag 隔离；非 Linux 构建不得引入 socket 代码路径，`pipe_windows.go` 不受影响）；
- 与 Windows 侧并行不交叉：`sock_unix.go`（`//go:build linux`）与 `pipe_windows.go`（`//go:build windows`）分别具现同一 `listener`/`dialPipe` 接口；
- 版本配对约束与产品纪律（凭据一次性通道、扫描只读透传）继承 `api-client-framework.md` §3.2。

### 3.3 权限模型

无角色体系。数据权限规则：作用域 = 本机当前用户数据命名空间（Linux 侧为 `$XDG_DATA_HOME/dev-toolbox` 或 `$HOME/.local/share/dev-toolbox`，与 clientsettings 现有路径解析一致）；跨用户一切方法不可达（socket 权限先行拒绝，对应 Windows 的 ACL 拒绝）。

### 3.4 传输层与 Windows 契约的等价性核对表

| 维度 | Windows | Linux | 等价 |
|------|---------|-------|------|
| 帧协议/单帧上限 | NDJSON / 8MB | NDJSON / 8MB | ✅ |
| 方法集合 | 75 + 2 通知（上游 v1.2，含检查更新增量） | 同 | ✅ 零改名 |
| 握手与版本配对 | hello 首帧 + mismatch 即断 | 同 | ✅ |
| 保活/判死 | 15s / 45s | 同 | ✅ |
| 事件订阅与背压 | 256 / 3 次溢出断开 | 同 | ✅ |
| 空闲退出 | 30s 宽限 / 会话阻止 | 同 | ✅ |
| 单实例 | FIRST_PIPE_INSTANCE | socket Dial 语义 | ✅ 语义对齐（D-LNX-4） |
| 访问控制 | 受保护 DACL | 0600/0700 | ✅ 语义对齐（D-LNX-3） |
| 错误形态 | 保留码 + -32000 + partial | 同 + 3 个传输层新增码 | ✅ 超集 |
| CLI 退出码 | 0/2/3/4/5/6 | 同 | ✅ |
| 平台适配器 | pipe_windows.go | sock_unix.go | ➕ 新增 |

## 4. 聚合根详细设计：服务实例（ServiceInstance）——传输层增量

方法论与既有的 §4.1 领域模型 / §4.2 状态模型 / §4.4 接口设计**不重复定义**（见 `api-client-framework.md`）；本节只登记 Linux 侧增量。

### 4.1 UnixSocketEndpoint（替换 PipeEndpoint 的域内实体）

| 属性 | 值 |
|------|-----|
| 路径 | `$XDG_RUNTIME_DIR/dev-toolbox/service.sock`；回退链见 D-LNX-2 |
| 目录权限 | 0700（本产品创建的目录） |
| 文件权限 | 0600（显式 chmod，不受 umask 影响） |
| 单实例语义 | D-LNX-4 |
| 僵尸清理边界 | 仅删本产品目录内的残留；删不动 → `IPC_ENDPOINT_BUSY` |

### 4.2 状态模型

与 Windows 逐条一致（ready / idle-exiting / stopped + 连接状态 connected/disconnected）。**差异备案**：Windows 的「通知各连接」在 idle-exiting 时按断开实现（W6 备案）；Linux 无 `Disconnect` 概念，等价路径为关闭监听 + 读循环 EOF，两端对客户端呈现一致。

### 4.3 传输层错误码

| 稳定码 | 触发 | 客户端呈现 |
|--------|------|-----------|
| `IPC_ENDPOINT_BUSY` | 端点被占用且不可清理 / 删除失败 | 「服务端口被占用，请手动移除 <path> 后重试」 |
| `IPC_ENDPOINT_PATH_TOO_LONG` | sun_path 108 字节上限且回退失败 | 「运行目录路径过长，请设置更短的 XDG_RUNTIME_DIR」 |
| `IPC_TRANSPORT_UNSUPPORTED` | 平台无适配器（既有语义泛化） | 「当前平台不支持桌面客户端通道」 |

## 5. 模块清单汇总

### 5.1 对外服务清单

引用 `api-client-framework.md` §5.1（方法集合随上游演进，当前 75 方法 + 2 通知），零改名。Linux 侧新增：`sock_unix.go` 适配器 + 3 个传输层错误码。

### 5.2 SQL 清单 / 5.3 DDL

不适用：无库表（同 client-framework）。

## 6. 更新记录

| 版本 | 日期 | 更新说明 |
|------|------|---------|
| v1.0 | 2026-12-12 | initial：Unix domain socket 传输层契约（D-LNX-1~10）；与 Windows 契约等价性核对表；传输层 3 个新增错误码；端点实体与状态模型差异备案 |
| v1.1 | 2026-12-25 | 检查更新增量（引用同步）：上游平行契约 v1.2 新增 app.checkUpdate 与 settings.setUpdateCheck（方法详情见 api-client-framework.md §4.4.2b，CLI `dev-toolbox update` 契约见其 §5.1），方法集合计数引用由「73 方法 + 2 通知」同步为「75 方法 + 2 通知（随上游演进）」；本模块传输层零变更——不新增端点/权限/错误码定义，方法细节一律仍引用上游文档 |