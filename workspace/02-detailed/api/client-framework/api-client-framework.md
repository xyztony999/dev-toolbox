# DevToolbox 客户端框架 API 设计（命名管道 JSON-RPC 契约）

| 属性 | 值 |
|------|-----|
| 版本 | v1.2 |
| 状态 | 草稿 |
| 最后更新 | 2026-12-25 |
| 模块 / 域 | client-framework / platform |
| 契约形态 | 本地 IPC：Windows 命名管道上的 JSON-RPC 2.0（方法调用 + 事件通知）——非 HTTP，不伪装 CRUD（go-core 规约） |
| 上游输入 | prd.md v1.1、domain-model.md v1.1（workspace/02-detailed/prd/client-framework/）；D1 application-arch.md 附录A/C；v1.2 增量另输入 D0 检查更新澄清报告（00-architecture/client-framework/00-requirement-clarification-check-update.md） |
| 映射基线 | `internal/desktop/desktop.go`（gui tag）现有 71 个桥接操作 + 5 个窗口机制绑定（迁移历史基线，v1.0 完成） |
| 技术规约 | profiles/go-core/skills/core-specs/SKILL.md（操作名/请求响应字段/作用域/配置事实源/受管键/副作用/幂等/取消/错误与部分失败） |

## 1. 模块设计概述

### 1.1 业务背景及目标

Web 形态桌面客户端（webview_go 宿主）退役为 Windows 原生客户端（WinUI3），Go 核心退为常驻服务；桌面客户端与 CLI 经同一命名管道 JSON-RPC 通道访问服务（D0 决策 3、ADR-010）。本契约解决：客户端/CLI 以什么方法名、什么帧格式、什么错误形态与什么生命周期语义访问服务，使 WinUI3 客户端与 CLI 可各自独立编码而无需了解全局架构。服务对象：本机开发者（唯一用户类型，无权限体系）。

### 1.2 边界说明

**做什么**：定义 75 个 RPC 方法 + 2 个事件通知 + 连接握手/保活/订阅/版本配对/空闲退出/单实例语义 + 统一错误与部分失败形态 + CLI 退出码约定。**v1.2 增量（检查更新）**：新增 `app.checkUpdate`（手动/自动两种触发的更新检查）与 `settings.setUpdateCheck`（自动检查开关）；`dev-toolbox update` CLI 子命令契约；更新检查的设置键、本机状态存放与出站查询规约（D-IPC-13）。

**不做什么**：

- 不修改任何继承方法的业务语义——业务规则归各业务上下文（GC-01、产品纪律 4），本契约只做传输与方法层映射；
- 不定义 HTTP/REST 形态、鉴权令牌、角色权限矩阵（单用户本机应用，权限=管道 ACL + 文件系统 + 显式 confirm 参数）；
- 不定义批量帧（JSON-RPC batch 数组不支持，见 D-IPC-3）、压缩、加密（管道 ACL 已限当前用户）；
- 不新设通道级通用取消（现状仅安装一族长时任务，取消沿用 `runtime.install.cancel`，见 D-IPC-8）；
- 不承载业务数据持久化契约（无库表；用户数据归各业务上下文）；
- 检查更新不定义下载/安装/静默升级/忽略版本/预发布通道/可配置更新源（D0 检查更新报告 §4；检查只提示，升级是用户显式行为）。

### 1.3 设计决策

| # | 决策 | 内容与理由 |
|---|------|-----------|
| D-IPC-1 | 传输与帧 | 管道名固定 `\\.\pipe\dev-toolbox`；NDJSON 帧（UTF-8，每行一条 JSON-RPC 2.0 消息）；单帧上限 8MB，超限服务端回错误帧并断开该连接 |
| D-IPC-2 | 方法命名规则 | 点分命名空间 `<域>[.<子资源>].<动作>`，动作动词居末。**继承操作名原样保留**（含两段名如 `settings.get`、三段名如 `runtime.install.start`）——迁移基线零改名，客户端/服务端可逐域对齐；新增方法同规则。G1-08 的 `/domain/resource/action` 三段式路径规约按 D3 指令映射为本 RPC 方法命名规则（域→资源→动作对应） |
| D-IPC-3 | JSON-RPC 映射 | `method`=原 operation 名；`params`=原 payload 对象；`id`=原 requestId（字符串，1..128 字符，沿承现校验 desktop.go:160）；成功 `result`=原 data；失败 `error`={code, message, data}。**不支持 batch**（简化：单连接串行读循环，方法并发执行） |
| D-IPC-4 | 统一结果与部分失败 | 稳定业务码=错误消息首 token（沿承 `failed()` 机制 desktop.go:1108-1114）；JSON-RPC `error.code` 用 -32000 段（服务器自定义），`error.data.code` 承载稳定码；**部分失败**：`error.data.code` + `error.data.partial` 携带部分结果（沿承现 ok:false 且 data 并存形态 desktop.go:858-864） |
| D-IPC-5 | 握手与版本配对 | 连接后**第一帧必须** `service.hello`；版本不配对 → 服务端回 `VERSION_MISMATCH` 错误帧后关闭连接；客户端呈现阻断页（PRD FR-P04-05） |
| D-IPC-6 | 保活 | 客户端每 ≤15s 发 `service.ping`；服务端对任一连接 45s 无任何帧判死并断开；保活计入空闲退出引用判定 |
| D-IPC-7 | 事件订阅与背压 | `channel.subscribe`/`channel.unsubscribe` + 通知 `event.install`/`event.settings`；每连接事件队列上限 256 条，溢出时**保留终态事件、允许丢弃带 sequence 的中间进度事件**（沿承 Event.Sequence 单调递增、消费方可丢弃过期事件的既有语义 plan.go:141-146），1 秒窗口内连续溢出 3 次断开该连接；断线不补发，重连后以 `runtime.install.status` 对齐（PRD §10 规则 9） |
| D-IPC-8 | 取消 | 沿用 `runtime.install.cancel` 并明确**幂等**：任务已终态时重复取消返回当前终态不报错；旧 `__devToolboxCancel` 绑定实为空实现（desktop.go:87-89）随之退役；通道级通用取消延后至出现第二族长时任务时再议 |
| D-IPC-9 | 访问控制 | 管道 DACL 限当前用户；跨用户连接服务端回 `ACCESS_DENIED` 错误帧后断开；凭据与敏感数据不进帧日志、不进事件广播（产品纪律 3） |
| D-IPC-10 | 单实例 | 服务启动以首实例语义创建管道；管道已存在视为已有服务在运行，新进程直接退出（服务进程退出码 0=正常，非 0=异常，由拉起方守护，与 CLI 退出码体系无关） |
| D-IPC-11 | CLI 退出码 | 沿用现状：0 成功、2 usage/请求无效、3 用户取消、4 扫描/权限/冲突/版本类失败、5 其他错误（grounded：cmd/dev-toolbox/project.go:29,66,185-198、git.go:485-488）；**新增 6=服务不可达且拉起失败（IPC_SERVICE_UNAVAILABLE）**，stdout 保持纯 JSON，诊断走 stderr（FR-P03-02） |
| D-IPC-12 | 功能类型判定 | 基于领域模型（聚合根=服务实例，运行时对象非持久化业务实体，无 CRUD/审批/台账）→ **工具类**：单服务接口族模式；章节按工具类裁剪（第 2 章不适用、第 5 章仅对外服务清单） |
| D-IPC-13 | 更新检查（v1.2 增量） | 服务端持有 24 小时窗口与上次结果（规则单一来源，客户端只触发与展示）：①`app.checkUpdate` params.trigger=manual 恒实时请求，=auto 先查窗口（窗口内不联网、返回上次结果，且与当下服务版本复核——已追平按 upToDate 返回）；②发布源=GitHub REST 最新正式版端点（预发布与草稿天然排除），匿名 GET、User-Agent=`DevToolbox/<serviceVersion>`、走系统代理、10 秒超时；③检查失败是业务结果（status=failed + 人话 message），**不走错误帧**（GC-15：不新增稳定错误码）；④当前版本非合法语义化版本 → status=unknown，不猜「有更新」；⑤状态存放：设置项 autoCheckUpdates 与上次检查记录 updateCheck 区块进既有客户端设置文件 settings.json（clientsettings.Settings，原子替换+文件锁沿承 GC-04），状态写入不递增 revision、不发 event.settings；⑥自动检查仅由 clientKind=client 的桌面出口触发，CLI/MCP 不触发；⑦CLI 子命令 `dev-toolbox update` 进程内直调同一实现，stdout 纯 JSON、失败退出码非 0（D-IPC-11 口径） |

### 1.4 领域对象总览

聚合根：**服务实例 ServiceInstance**（域内对象：通道连接、事件订阅、管道端点、版本配对；值对象：安装包清单属交付侧）；关联领域对象：ClientSettings、InstallTask、Project/GitIdentity/Session/Legacy 上下文对象（壳透传，不建模内部）；子流程：无。分类与字段见 `workspace/02-detailed/prd/client-framework/domain-model.md` §2-§5，本文档不重复。

### 1.5 上下文映射

| 关系 | 模式 | 说明 |
|------|------|------|
| 客户端/CLI → 服务 | 遵奉者 + PL | 本契约（帧协议+方法+错误码表）即发布语言；客户端完全遵循 |
| 服务 ↔ 业务上下文 | 进程内协作 | 业务模块处理器挂载于服务进程（OHS 于进程内），无跨进程契约 |
| 服务 → 接入方（事件） | PL | 通知 Schema 为契约；断线不补发 + status 对齐是契约组成部分 |
| 外部系统 | 无运行时集成 | GitHub Releases 为用户侧下载行为 |

## 2. 跨聚合根设计

不适用：本模块单聚合根（服务实例）。

## 3. 应用/基础设施层设计

### 3.1 接口规范

**帧与连接**：

- 请求帧：`{"jsonrpc":"2.0","id":"<1..128字符>","method":"<域名.动作>","params":{...}}`；
- 响应帧：成功 `{"jsonrpc":"2.0","id":"...","result":{...}}`；失败 `{"jsonrpc":"2.0","id":"...","error":{"code":-32000,"message":"...","data":{"code":"<稳定码>","partial":{可选}}}}`；
- 通知帧（服务→客户端，无 id）：`{"jsonrpc":"2.0","method":"event.install","params":{...}}`；
- 保留数值码：-32700 解析失败 / -32600 无效帧 / -32601 方法不存在 / -32602 参数无效 / -32603 内部错误；业务错误一律 -32000 + `data.code` 稳定码；
- 并发：服务端每连接独立读循环，方法在协程并发执行，响应可乱序返回（按 id 匹配）；同一方法的多并发请求各自独立处理；
- 顺序约束：`service.hello` 必须为连接后第一帧；`channel.subscribe` 前的 `event.*` 通知不会产生（未订阅不推送）。

**权限守卫**：无角色体系。守卫=①管道 ACL（D-IPC-9）；②破坏性操作显式 `confirm:true` 参数（沿承现有 CONFIRMATION_REQUIRED 机制）；③乐观并发 `expectedRevision`/`expected*Digest` 参数（沿承现有 REVISION/DIGIT 类冲突码）。

**用户类型标注**：全部方法仅「本机开发者」经本机当前用户会话调用；服务端不区分调用方角色，仅区分 clientKind（遥测与未来托盘预留）。

### 3.2 依赖与约束

- GC-01：服务不依赖 GUI/WebView 运行库；GC-02：管道为 Windows OS 适配器（build tag 隔离，非 GUI 构建不得引入）；GC-03：外部进程参数数组+超时取消（会话/安装继承现状）；GC-06：长时操作可取消、错误带稳定分类；
- 版本配对约束：帧协议演进 = 服务与客户端同步发版，`mismatch` 阻断（D-IPC-5）；
- 产品纪律：凭据一次性通道（`git.credentialSet` 的 token 仅在请求帧内有效，不落日志/事件）；扫描只读透传。

### 3.3 权限模型

角色定义：无（单用户本机应用）。操作权限矩阵：不适用。数据权限规则：作用域=本机当前用户数据命名空间（`%APPDATA%/DevToolbox`，grounded desktop.go:943-957 clientInfo）；跨用户一切方法不可达（管道 ACL 先行拒绝）。

### 3.4 公共规范

**稳定错误码（通道层新增，本契约定义）**：

| 码 | 语义 | 数值码 |
|----|------|--------|
| VERSION_MISMATCH | 版本不配对，连接拒绝 | -32000 |
| ACCESS_DENIED | 跨用户/无权限连接 | -32000 |
| HELLO_REQUIRED | 未握手即调用业务方法 | -32000 |
| SUBSCRIPTION_NOT_FOUND | 退订时订阅不存在 | -32000 |
| FRAME_TOO_LARGE | 帧超 8MB | -32000 |
| OPERATION_NOT_ALLOWED | 未知方法（兼容沿承，映射 -32601 语义） | -32601 |

**继承稳定码（机制沿承，首 token 即码）**：INVALID_REQUEST、CONFIRMATION_REQUIRED、OPERATION_FAILED（兜底）、CLIENT_SETTINGS_PATH_INVALID、GIT_SCAN_ROOT_INVALID、GIT_CREDENTIAL_REJECTED、GIT_KEYGEN_PROFILE_WRITE_FAILED（部分失败）、PROJECT_INVALID_PATH、PROJECT_INVALID_REQUEST、PROJECT_SCAN_*、PROJECT_PERMISSION_*、REVISION/DIGEST 类冲突码（各业务包所有，business 包为唯一事实源；本契约要求其「首 token 稳定」机制不变）。`FOLDER_PICK_CANCELLED` 随 app.pickFolder 退役。

**平台传输层扩展码（2026-12-12 登记，仅 Linux 具现可达，Windows 命名管道不产生）**：Unix domain socket 适配器新增三个稳定码（定义见 `workspace/02-detailed/api/linux-client/api-linux-client.md` §4.3，D-LNX-9）：`IPC_ENDPOINT_BUSY`（端点被占用且不可清理 / 删除失败）、`IPC_ENDPOINT_PATH_TOO_LONG`（sun_path 108 字节上限且无法回退）、`IPC_TRANSPORT_UNSUPPORTED`（平台无传输适配器，泛化既有 `ErrNamedPipeUnsupported` 语义）。三者均为**增量登记**，不改动上表既有码的语义与数值；客户端呈现口径=D-LNX-9 表格。

**枚举**：本契约引用枚举均在 `workspace/01-solution/common-spec/enum-pool.md` 登记（ipc.lifecycleState / ipc.connectionState / ipc.clientKind / ipc.compatResult / ipc.eventType / client.themeMode / install.packageState；**v1.2 增量：app.updateCheckStatus、app.updateCheckTrigger**）；业务状态值（install.taskState、progress.phase 等）透传不登记。

**配置项（配置事实源）**：管道名 `\\.\pipe\dev-toolbox`（常量）；空闲宽限期 30s（服务进程常量，PRD §10 规则 8）；保活间隔 15s/判死 45s（客户端/服务端常量）；事件队列 256（服务端常量）；**v1.2 增量：更新检查出站 HTTP 超时 10s（服务进程常量）、自动检查窗口 24h（常量）、发布源 URL=`https://api.github.com/repos/xyztony999/dev-toolbox/releases/latest`（常量，不做用户配置；测试经可注入的出站 base URL 指向本地测试服务器，不访问真实网络）**。均为编译期常量，无用户可改配置文件。

## 4. 聚合根详细设计：服务实例（ServiceInstance）

### 4.1 领域模型

**运行时对象模型（无表结构——服务实例为进程内对象，不持久化；用户数据归各业务上下文）**：

| 对象 | 字段（json 名: 类型） | 说明 |
|------|----------------------|------|
| ServiceInstance（聚合根） | pipe_name: string（常量 `\\.\pipe\dev-toolbox`）、process_id: int、service_version: string、started_at: time、connection_refs: int、idle_grace: duration（30s）、lifecycle_state: ipc.lifecycleState | 唯一实例；lifecycle_state 枚举见枚举池 |
| ChannelConnection（域内实体） | connection_id: string、client_kind: ipc.clientKind、client_version: string、connected_at: time、last_seen_at: time、subscriptions: []EventSubscription | 断开即销毁；引用计数输入 |
| EventSubscription（域内实体） | subscription_id: string、event_type: ipc.eventType、topic: string（可空，预留按 taskId 过滤）、created_at: time | 退订即销毁 |
| PipeEndpoint（域内值对象） | pipe_name: string、acl: "current-user-only"、frame_protocol_version: int（=1） | 启动时创建，不可变 |
| VersionPairing（域内值对象） | service_version、client_version: string、compat: ipc.compatResult | service.hello 时计算 |
| UpdateCheckState（服务侧值对象，v1.2 增量） | last_checked_at: time、last_result: {status: app.updateCheckStatus, latest_version?: string, release_url?: string, published_at?: time, message?: string} | **本表唯一持久化例外**：存放于既有客户端设置文件 settings.json 的 updateCheck 区块（clientsettings.Settings，原子替换 + 文件锁沿承 GC-04），跨服务与应用重启保留；读写经文件锁串行化，服务端每次触发先读文件、不在内存持第二真值 |

**不变量**：

- INV-1 单实例：全机至多一个服务实例持管道（D-IPC-10）；
- INV-2 `connection_refs` = 活跃 ChannelConnection 数；空闲退出仅在 refs=0 且无活跃会话子进程时启动（PRD FR-P04-04）；
- INV-3 活跃会话子进程存在 ⇒ 不得进入 idle-exiting（会话优先）；
- INV-4 一切帧读写经过 ACL 校验的连接；凭据字段（token/passphrase）不进任何日志或事件载荷；
- INV-5 未握手连接不得调用业务方法（HELLO_REQUIRED）；
- INV-6（v1.2 增量）自动检查窗口以持久化的 UpdateCheckState 为准（24h 内的 auto 触发不联网）；窗口内返回缓存结果前先与当下 service_version 复核，当前版本已追平缓存 latest_version 时按 upToDate 返回并覆盖状态——升级后的首次自动检查即清除「有新版本」，无需等窗口过期。

**领域服务**：分发器（method→处理器路由，处理器由各业务上下文挂载）、订阅管理器、空闲退出计时器。**业务常量**：见 §3.4 配置项。**标签池**：不适用（无标签体系）。

### 4.2 状态模型

**服务实例生命周期（ipc.lifecycleState）**——技术状态机，无审批角色（流转触发者=服务自身/接入方）：

| 从 | 触发条件 | 动作 | 至 |
|----|---------|------|----|
| （无） | 接入方拉起进程且管道创建成功 | 开始监听 | starting |
| starting | 监听就绪 | 接受连接 | ready |
| ready | refs=0 且无活跃会话 | 进入空闲宽限计时（宽限 30s） | idle-exiting |
| idle-exiting | 新连接建立 | 取消宽限计时 | ready |
| idle-exiting | 宽限 30s 计满 | 通知各连接后退出进程 | stopped |
| stopped | — | 进程退出（0=正常） | （无） |

驳回/撤回：不适用。状态变更历史：不持久化（进程内对象）；诊断经未来日志通道，不入本契约。

**通道连接状态（ipc.connectionState）**：connected →（保活 45s 超时 / 帧超限 / 溢出断开 / 对端断开）→ disconnected；重连为新连接实例（重走 hello），旧实例销毁，断开期间事件不补发。

**长时操作任务状态**：沿用运行时上下文现状（InstallTask.state，internal/runtimeinstall/plan.go:130-139），本契约不新增状态值；事件载体变更见 §4.5。

### 4.3 子流程设计

无（沿 D2 判定：无同域独立生命周期聚合）。

### 4.4 接口设计

#### 4.4.1 方法总清单（75 方法 + 2 通知）

继承 69（71 操作退役 app.pickFolder 与 runtime.install.events）+ 新增 4（通道/服务）+ **新增 2（v1.2 检查更新增量）= 75**。继承方法「参数/结果/错误」与旧桥接逐一等价（传输替换，D-IPC-2/3）；新增方法追加在既有方法之后，不插入、不改旧名（沿承 ssh-access 增量惯例）。

| # | 方法 | 来源 | 用途 | 长时 | confirm |
|---|------|------|------|------|---------|
| 1 | service.hello | 新增 | 握手+版本配对 | 否 | — |
| 2 | service.ping | 新增（原 Heartbeat） | 保活 | 否 | — |
| 3 | channel.subscribe | 新增 | 订阅事件通知 | 否 | — |
| 4 | channel.unsubscribe | 新增 | 退订 | 否 | — |
| 5 | settings.get | 继承 | 设置视图 | 否 | — |
| 6 | settings.toolStatuses | 继承 | 工具状态 | 否 | — |
| 7 | settings.setTheme | 继承 | 主题偏好写 | 否 | 乐观锁 expectedRevision |
| 8 | settings.addSourceProject | 继承 | 登记源项目（=project.register+binding） | 否 | — |
| 9 | settings.removeSourceProject | 继承 | 移除源项目 | 否 | 乐观锁 |
| 10 | settings.exportSnapshot | 继承 | 导出设置快照 | 否 | — |
| 11 | settings.importSnapshot | 继承 | 导入设置快照 | 否 | ✓ |
| 12 | project.list | 继承 | 项目清单 | 否 | — |
| 13 | project.scanToolVersion | 继承 | 扫描工具版本 | 否 | — |
| 14 | project.scanPreview | 继承 | 只读扫描预览 | 否 | — |
| 15 | project.register | 继承 | 登记项目 | 否 | 证据摘要 |
| 16 | project.get | 继承 | 项目详情 | 否 | — |
| 17 | project.rescan | 继承 | 重扫项目 | 否 | 乐观锁 |
| 18 | project.unregister | 继承 | 移除项目 | 否 | ✓ |
| 19 | app.info | 继承 | 版本与路径信息 | 否 | — |
| 20 | app.open | 继承 | 打开受管 URL/目录 | 否 | 白名单守卫 |
| 21 | runtime.getUserState | 继承 | 用户级运行时状态 | 否 | — |
| 22 | runtime.discover | 继承 | 发现运行时 | 否 | — |
| 23 | runtime.inspectPath | 继承 | 检查指定目录 | 否 | — |
| 24 | runtime.register | 继承 | 登记运行时 | 否 | ✓ |
| 25 | runtime.setGlobalDefault | 继承 | 设全局默认 | 否 | ✓ |
| 26 | runtime.toolConfigRead | 继承 | 读工具配置 | 否 | — |
| 27 | runtime.toolConfigWrite | 继承 | 写工具配置 | 否 | dryRun/✓ |
| 28 | runtime.removeInstallation | 继承 | 移除安装 | 否 | dryRun/✓ |
| 29 | runtime.install.options | 继承 | 安装选项 | 否 | — |
| 30 | runtime.install.preview | 继承 | 安装计划预览 | 否 | — |
| 31 | runtime.install.start | 继承 | 启动安装（长时） | **是** | ✓ |
| 32 | runtime.install.status | 继承 | 任务状态（重连对齐） | 否 | — |
| 33 | runtime.install.cancel | 继承 | 取消安装（幂等） | 否 | — |
| 34 | legacy.inspectDevSwitch | 继承 | 旧状态探测 | 否 | — |
| 35 | legacy.previewDevSwitchImport | 继承 | 迁移预览 | 否 | — |
| 36 | legacy.importDevSwitch | 继承 | 迁移导入 | 否 | ✓ |
| 37 | git.bootstrap | 继承 | Git 页首屏聚合 | 否 | — |
| 38 | git.listProfiles | 继承 | 档案清单 | 否 | — |
| 39 | git.saveProfile | 继承 | 保存档案 | 否 | ✓ |
| 40 | git.removeProfile | 继承 | 删除档案 | 否 | ✓ |
| 41 | git.importGlobalIdentity | 继承 | 收编全局身份 | 否 | ✓ |
| 42 | git.applyProfile | 继承 | 应用档案（dryRun 预览） | 否 | dryRun/✓ |
| 43 | git.effectiveIdentity | 继承 | 解析生效身份 | 否 | — |
| 44 | git.bindProfile | 继承 | 目录绑定 | 否 | ✓ |
| 45 | git.unbindProfile | 继承 | 解除绑定 | 否 | ✓ |
| 46 | git.clearIdentity | 继承 | 清除身份 | 否 | ✓ |
| 47 | git.scanRepos | 继承 | 仓库扫描 | 否 | — |
| 48 | git.saveScanRoot | 继承 | 保存扫描根 | 否 | ✓ |
| 49 | git.importScanFindings | 继承 | 导入扫描发现 | 否 | dryRun/✓ |
| 50 | git.auditRepo | 继承 | 仓库审计 | 否 | — |
| 51 | git.gitDoctor | 继承 | Git 体检 | 否 | — |
| 52 | git.remoteList | 继承 | 远程清单 | 否 | — |
| 53 | git.remoteAdd | 继承 | 添加远程 | 否 | ✓ |
| 54 | git.remoteRemove | 继承 | 删除远程 | 否 | ✓ |
| 55 | git.remoteRename | 继承 | 重命名远程 | 否 | ✓ |
| 56 | git.remoteSetUrl | 继承 | 设置远程 URL | 否 | ✓ |
| 57 | git.mirrorList | 继承 | 镜像清单 | 否 | — |
| 58 | git.mirrorSet | 继承 | 设置镜像 | 否 | ✓ |
| 59 | git.mirrorUnset | 继承 | 清除镜像 | 否 | ✓ |
| 60 | git.credentialList | 继承 | 凭据清单（无密文） | 否 | — |
| 61 | git.credentialLogin | 继承 | helper 登录 | 否 | — |
| 62 | git.credentialSet | 继承 | 凭据写入（一次性 token 通道） | 否 | ✓ |
| 63 | git.credentialRemove | 继承 | 凭据擦除 | 否 | ✓ |
| 64 | git.legacyPreview | 继承 | gitid 迁移预览 | 否 | — |
| 65 | git.legacyImport | 继承 | gitid 迁移导入 | 否 | ✓ |
| 66 | git.keygenOptions | 继承 | 密钥能力探测 | 否 | — |
| 67 | git.keygenPreview | 继承 | 密钥生成预览 | 否 | — |
| 68 | git.keygenCreate | 继承 | 生成密钥（可部分失败） | 否 | dryRun/✓ |
| 69 | git.keyList | 继承 | 本机密钥清单 | 否 | — |
| 70 | git.keySelect | 继承 | 选用密钥（可部分失败） | 否 | ✓ |
| 71 | git.keyExport | 继承 | 导出公钥 | 否 | ✓ |
| 72 | session.preview | 继承 | 会话上下文预览 | 否 | — |
| 73 | session.open | 继承 | 启动会话终端（子进程脱离） | 否 | ✓ |
| 74 | app.checkUpdate | **新增（v1.2 检查更新增量）** | 更新检查（手动实时 / 自动按 24h 窗口） | 否 | — |
| 75 | settings.setUpdateCheck | **新增（v1.2 检查更新增量）** | 自动检查开关写 | 否 | 乐观锁 expectedRevision |
| 76 | app.pickFolder | **退役** | —— | — | — |

**通知（服务→客户端，须订阅）**：`event.install`（params=runtimeinstall.Event）；`event.settings`（params={revision}，提示重拉 settings.get）。此外 ssh-access 模块在同通道登记了 `event.sshConfirm` 与 26 个 `ssh.*` 方法（见 api-ssh-access.md），不计入本清单。

#### 4.4.2 通道与服务方法详情（新增）

**service.hello** — 握手，连接后第一帧（违反→HELLO_REQUIRED）。

- params：`{ "clientKind": "client|cli|tray", "clientVersion": "string" }`（均必填）；
- result：`{ "serviceVersion": "string", "frameProtocol": 1, "compat": "compatible|mismatch", "instance": { "startedAt": "time", "pid": 0 } }`；
- 错误：VERSION_MISMATCH（服务端随后关闭连接）；HELLO_REQUIRED（非首帧）；
- 幂等：连接内仅一次，重复调用返回同结果不重建状态；副作用：建立 ChannelConnection、引用计数+1。

**service.ping** — 保活（原 __devToolboxHeartbeat 语义升级）。

- params：`{}`；result：`{ "now": "time" }`；错误：无专属；
- 幂等：是；副作用：刷新 last_seen_at 与空闲计时。

**channel.subscribe** — params：`{ "eventType": "install|settings", "topic": "string（可空）" }`；result：`{ "subscriptionId": "string" }`；错误：SUBSCRIPTION_NOT_FOUND 不适用于此（参数无效走 -32602）；副作用：登记 EventSubscription；幂等：重复订阅同类型产生新订阅（客户端负责退订）。

**channel.unsubscribe** — params：`{ "subscriptionId": "string" }`；result：`{}`；错误：SUBSCRIPTION_NOT_FOUND（幂等友好：客户端可安全重试）；副作用：移除订阅、引用不变。

#### 4.4.2b 检查更新方法详情（v1.2 增量）

**app.checkUpdate** — 更新检查（D-IPC-13）。手动总是实时请求；自动按 24 小时窗口判定。

- params：`{ "trigger": "manual" | "auto" }`（必填；其他值 → -32602，data.code=INVALID_REQUEST）；
- result（camelCase 对齐 Go 视图字段）：

| 字段 | 类型 | 说明 |
|------|------|------|
| status | string（app.updateCheckStatus） | `upToDate` 已是最新 / `updateAvailable` 有新版本 / `unknown` 无法判断 / `failed` 检查失败 |
| currentVersion | string | 当下服务版本（= service.hello 的 serviceVersion 同源） |
| latestVersion | string? | 最新正式版版本号（tag 去 `v` 前缀）；failed 时为 null |
| releaseUrl | string? | 具体版本发布页（`…/releases/tag/vX.Y.Z`）；仅 updateAvailable 保证有值；failed 时为 null |
| publishedAt | string? | 发布时间（RFC3339）；failed 时为 null |
| checkedAt | string | 本次结果产生时间（窗口命中时为上次检查时间，RFC3339） |
| fromCache | bool | true=24h 窗口内返回的上次结果，本次未联网；手动检查恒 false |
| message | string? | 人话原因与下一步（ER-04）：failed/unknown 时必有值，其余状态为 null |

- 状态语义：`upToDate`=获取成功且当前版本 ≥ 最新正式版；`updateAvailable`=获取成功且最新正式版 > 当前版本（latestVersion/releaseUrl/publishedAt 均有值）；`unknown`=无法比较、不判定「有更新」——①当前版本不是合法语义化版本（开发构建等）；②最新 tag 本身不是合法语义化版本；③发布源尚无可查询的正式版（如 404）；④auto 触发且开关已关闭、没有上次结果（见开关门禁，不出站）；`failed`=网络失败/超时（10s）/限流（GitHub 匿名额度）/畸形响应，message 区分「没能连上 GitHub，请检查网络后重试」「GitHub 暂时限制了访问次数，请一小时后再试」等具体原因。message 是界面直显的唯一文案来源（ER-04）；表外的 message 界面一律直显原文、不包装。
- 作用域：本机当前用户；出站仅只读 GET，不上传任何本机数据（User-Agent 只含产品名与当前版本）；
- 实现对照澄清（2026-12-25，代码落地后补记，不改变上述语义）：
  ① upToDate 的结果同样带 latestVersion / releaseUrl / publishedAt——「仅 updateAvailable 保证有值」是下限而非排他，所以「打开发布页」按钮只在 updateAvailable 时呈现，客户端按 status 判，不能只看 releaseUrl 非空；
  ② publishedAt 缺失或畸形时为 null，不判 failed（必需字段 tag_name / html_url 缺失或畸形才判 failed）；
  ③ 响应带 prerelease 或 draft=true（latest 端点正常不会返回，纯防御）按 unknown 处理，message 取「最新发布版本的版本号看不懂，没法判断有没有更新」（与「最新 tag 不是合法语义化版本」共用一条文案）；
  ④ 开关门禁的两条路径都不出站，fromCache 均为 true：有上次结果时 checkedAt 为上次检查时间，没有上次结果（unknown）时 checkedAt 为当下时间；
  ⑤ 设置文件不可读（损坏）时按「开关缺省开、无上次结果」继续检查，不把设置异常升级为检查失败；
  ⑥ INV-6 追平复核只改写 lastResult，lastCheckedAt 保留上次检查时间（窗口不重置）。
- 副作用：写 UpdateCheckState（settings.json 的 updateCheck 区块，原子替换）——manual 与 auto 完成检查后都记录，使窗口内的后续 auto 触发不必重复联网；
- 幂等：是（同参数重复调用安全，无累积副作用）；
- 取消：随连接断开取消进行中的出站请求（call ctx 透传）；
- 超时行为：出站 HTTP 10 秒（常量）；方法在该时限内返回（超时计入 failed）；无通道级额外超时；
- 错误：仅参数无效（-32602）；**无新增稳定错误码**——检查失败是业务结果（GC-15：不新登记码）；
- 复核规则（INV-6）：auto 窗口命中时，若当下 service_version 已 ≥ 缓存 latestVersion，按 upToDate 返回并覆盖状态；
- 发布页裁定（2026-12-25 用户确认，Gate 1 W-1）：unknown / failed 时 releaseUrl 为 null，界面不出现「打开发布页」按钮；发布列表页的入口由关于页既有的「Releases」链接承接，不为这两种状态另设按钮；
- 开关门禁（D0 检查更新报告规则 3）：trigger=auto 且设置 `autoCheckUpdates=false` 时，服务端**不做任何出站请求**，直接返回上次结果（fromCache=true）；没有上次结果时返回 `status=unknown`、message=「自动检查已关闭，可在关于页手动检查」。手动触发不受开关影响（规则单一来源在服务端，客户端不复制此判定）；
- 触发纪律：auto 仅应由 clientKind=client 的桌面出口在握手完成后延迟数秒调用（每次运行至多一次，重连不重复触发）；CLI/MCP 不调用 auto。

**settings.setUpdateCheck** — 自动检查开关写（v1.2 增量）。

- params：`{ "enabled": bool*, "expectedRevision": uint64 }`（expectedRevision 可省或为 0：不做乐观锁校验，与既有 settings 写方法家族的 0-skip 语义一致；非 0 时校验，不符 → CLIENT_SETTINGS_REVISION_CONFLICT）；
- result：设置视图（更新后，含 `autoCheckUpdates` 字段）；
- 错误：CLIENT_SETTINGS_REVISION_CONFLICT（乐观锁，沿承既有码）；INVALID_REQUEST；
- 幂等：是（同值写入仍成功，revision 递增）；
- 副作用：写 settings.json（revision+1）并发布 `event.settings`（其他出口收到后同步红点/提示条状态——enabled=false 时立即清除，D0 检查更新报告 §6）；
- 备注：本方法只写用户偏好；UpdateCheckState 的写入仅由 app.checkUpdate 完成，不经本方法。

#### 4.4.3 继承方法详情（69 个，参数/结果与旧桥接逐一等价）

错误列只列该方法的**专属/高危稳定码**；通用码（INVALID_REQUEST、OPERATION_FAILED、方法级 CONFIRMATION_REQUIRED）全方法适用不重复列。「副作用」含写作用域；扫描/读取类只读。

**settings 域**（设置上下文处理器；视图结构=desktop.go:988-995：schema/revision/theme/customAccent/sourceProjects[]/snapshots[]；**v1.2 增量：视图新增 `autoCheckUpdates: bool` 字段（缺省 true——既有设置文件无该键时自动检查开启）**）：

| 方法 | params（json 名: 类型，*必填） | result | 专属错误 | 幂等/取消 | 副作用 |
|------|------------------------------|--------|---------|----------|--------|
| settings.get | `{}` | 设置视图（含 revision 乐观锁基线） | — | 只读 | 无 |
| settings.toolStatuses | `{}` | 各工具状态对象 | — | 只读 | PATH 探测（AllowPathLookup:true，desktop.go:170） |
| settings.setTheme | `mode: client.themeMode*、accent: string*、expectedRevision: uint64*` | 设置视图（更新后） | accent 非法=CLIENT_SETTINGS_PATH_INVALID 族校验 | 乐观锁重试 | 写 settings.json（当前用户） |
| settings.addSourceProject | `path: string*、label: string*、binding: string、note: string、expectedRevision: uint64` | 设置视图 | CLIENT_SETTINGS_PATH_INVALID | 内部=scan+register+SetBinding | 写 projects.json（本机作用域） |
| settings.removeSourceProject | `path: string*、expectedRevision: uint64` | `{settings, removed: bool}` | — | removed=false 幂等 | 写 projects.json |
| settings.exportSnapshot | `label: string*、includeSharedProjects: bool` | `{snapshot, payload: string}` | — | 是（只读导出） | 无 |
| settings.importSnapshot | `payload: string*、confirm: bool*、confirmBackup: bool、expectedRevision: uint64*` | `{settings, record, backedUp}` | CONFIRMATION_REQUIRED | 导入带备份记录（沿承 record） | 覆写设置；备份文件 |

**project 域**（结果对象 Project 字段：id/displayName/rootPath/repositories[]/modules[]/issues?/scanStatus/createdAt/lastScanAt/scanToolVersion?/revision/binding，internal/project/model.go:79-94；只读扫描=产品纪律 7）：

| 方法 | params | result | 专属错误 | 幂等/取消 | 副作用 |
|------|--------|--------|---------|----------|--------|
| project.list | `{}` | Project[] | — | 只读 | 无 |
| project.scanToolVersion | `{}` | `{version}` | — | 只读 | 无 |
| project.scanPreview | `rootPath: string*` | 扫描候选（含 id/evidenceDigest/status） | PROJECT_INVALID_PATH、PROJECT_SCAN_*、PROJECT_PERMISSION_* | 只读可取消（ctx） | 无（不执行项目命令） |
| project.register | `rootPath*、displayName、candidateId*、expectedEvidenceDigest*` | Project | PROJECT_INVALID_*、StaleScan/Revision 族 | 证据摘要防漂移 | 写 projects.json |
| project.get | `id: string*` | Project | NotFound 族 | 只读 | 无 |
| project.rescan | `projectId*、expectedRevision*` | Project | Revision/Permission 族 | 可取消 | 更新 projects.json；只读扫描 |
| project.unregister | `projectId*、expectedRevision*、confirm: bool*` | `{removed: bool}` | CONFIRMATION_REQUIRED | removed 幂等 | 移除登记项（不动用户文件） |

**app 域**：

| 方法 | params | result | 专属错误 | 幂等/取消 | 副作用 |
|------|--------|--------|---------|----------|--------|
| app.info | `{}` | `{version, scanToolVersion, configDir, projectStore, runtimeState, gitIdentity, os, arch}`（desktop.go:948-957） | — | 只读 | 无 |
| app.open | `kind: "repo"\|"config"*、target: string*` | `null` | OPERATION_NOT_ALLOWED（白名单外；repo 仅 DevToolbox GitHub 页、config 仅本产品数据目录，desktop.go:1059-1084） | 是 | 启动系统浏览器/资源管理器 |

**runtime 域**（用户级状态 userstate.State 结构以 internal/userstate/userstate.go json 标签为准；全局默认受 ADR-009 保护）：

| 方法 | params | result | 专属错误 | 幂等/取消 | 副作用 |
|------|--------|--------|---------|----------|--------|
| runtime.getUserState | `{}` | State（清单+全局选择） | — | 只读 | 无 |
| runtime.discover | `tools: string[]*、roots: string[]` | 发现结果 | 扫描/权限族 | 只读可取消 | 无 |
| runtime.inspectPath | `tool*、home*` | 检查结果（source="user"） | — | 只读 | 无 |
| runtime.register | `candidates: CandidateRef[]*、expectedRevision*、confirm*` | `{state, counts}` | CONFIRMATION_REQUIRED、Revision 族 | 乐观锁 | 写 user-runtime-state.json |
| runtime.setGlobalDefault | `runtime*、installationId*、expectedRevision*、confirm*` | State | CONFIRMATION_REQUIRED、Revision 族 | 乐观锁 | 写全局选择（项目/会话不可隐式改写） |
| runtime.toolConfigRead | `tool*` | 工具配置读结果 | — | 只读 | 读工具原生配置文件 |
| runtime.toolConfigWrite | `tool*、key*、value*、unset: bool、dryRun: bool、confirm*` | 写结果 | CONFIRMATION_REQUIRED（非 dryRun） | dryRun 无副作用 | 写工具原生配置（受管键） |
| runtime.removeInstallation | `id*、expectedRevision*、deleteFiles: bool、dryRun: bool、confirm*` | 移除结果 | CONFIRMATION_REQUIRED | dryRun 幂等预览 | 删清单项；deleteFiles 时删本产品安装目录 |
| runtime.install.options | `tool*` | 安装选项 | — | 只读 | 无 |
| runtime.install.preview | `tool*、selector*、mirror: string、expectedRevision*` | 安装计划（含 planId/planDigest） | 计划族错误 | 只读可取消 | 无 |
| runtime.install.start | `planId*、planDigest*、expectedRevision*、confirm*` | InstallTask（taskId） | CONFIRMATION_REQUIRED、计划摘要不符 | **长时**；事件经 event.install；重复 start 校验 planDigest 防漂移 | 下载+写本产品运行时目录；进度事件推送 |
| runtime.install.status | `taskId*` | InstallTask | 任务不存在族 | 只读 | 无（重连对齐入口） |
| runtime.install.cancel | `taskId*` | InstallTask（当前/终态） | 任务不存在族 | **幂等**：已终态返回终态（D-IPC-8） | 触发取消；部分失败如实呈现 |

**legacy 域**（DevSwitch 状态迁移；预览/备份/幂等纪律）。备注（Gate 1 W2 裁定）：本域 3 个方法 + git 域的 git.legacyPreview/git.legacyImport 共 5 个迁移方法均有 UI 绑定——RuntimeSettingsPage「DevSwitch 迁移」区块与 GitIdentityPage「迁移」页签（见 D4 PageSpec），非 CLI-only：

| 方法 | params | result | 专属错误 | 幂等/取消 | 副作用 |
|------|--------|--------|---------|----------|--------|
| legacy.inspectDevSwitch | `{}` | 旧状态探测 | — | 只读 | 读旧 state.json（只读来源） |
| legacy.previewDevSwitchImport | `{}` | 迁移预览 | — | 只读 | 无 |
| legacy.importDevSwitch | `expectedSourceDigest*、confirmBackup、confirmImport*` | 导入记录（ImportRecord 形态） | CONFIRMATION_REQUIRED、摘要不符 | 摘要+备份幂等 | 备份后写本产品状态；不改旧文件。备注：客户端请求中的 `sourceId` 为预览结果回显字段，服务端解码不消费，保留为可读性 |

**git 域**（Profile 字段：id/name/email/signingKey?/gpgSign?/gpgFormat?/customKv?/insteadOf?/accounts?/gitdirs?，internal/gitidentity/store.go:44-55；marks=ProfileMarks{globalId?,localIds?,boundDirs} legacy.go:226-230；ConfigChange{action,key,scope,target?,from?,to?} apply.go:38-45）：

| 方法 | params | result | 专属错误 | 幂等/取消 | 副作用 |
|------|--------|--------|---------|----------|--------|
| git.bootstrap | `{}` | `{profiles, marks, credentials, settings}` | — | 只读聚合 | 无 |
| git.listProfiles | `{}` | `{profiles, marks}` | — | 只读 | 无 |
| git.saveProfile | `profile: Profile*、confirm*` | Profile | 校验失败（Profile.Validate） | 是 | 写 git-identity.json |
| git.removeProfile | `id*、confirm*` | `{removed}` | CONFIRMATION_REQUIRED | removed 幂等 | 写 git-identity.json |
| git.importGlobalIdentity | `asId*、confirm*` | 导入结果 | CONFIRMATION_REQUIRED | 是 | 读全局 Git 配置为档案 |
| git.applyProfile | `id*、scope: "global"\|"local"*、repos[]、dryRun、confirm` | 全局：`{scope:"global", changes: ConfigChange[]}`；本地：changes[] | CONFIRMATION_REQUIRED（非 dryRun） | **dryRun=同入口同结构预览**（desktop.go:519-531）；应用=全量覆盖语义 | 写 Git 全局/仓库本地配置（受管键清理） |
| git.effectiveIdentity | `path*、prompt: bool` | 生效身份（Git 为事实源） | 解析族 | 只读 | prompt 时可触发 helper 查询 |
| git.bindProfile | `id*、dir*、confirm*` | Profile | CONFIRMATION_REQUIRED | 是 | 写 includeIf 片段文件 |
| git.unbindProfile | `id*、dir*、confirm*` | `{profile, drift: SnippetDrift{id,drift,missing,unknown,keys?}}` | CONFIRMATION_REQUIRED | 是 | 移除片段；报告漂移 |
| git.clearIdentity | `scope*、path、confirm*` | 清除结果 | CONFIRMATION_REQUIRED | 是 | 按受管键清理配置 |
| git.scanRepos | `root、depth`（空=用设置默认） | 扫描发现 | 扫描/权限族 | 只读可取消 | 无 |
| git.saveScanRoot | `root*、depth*、confirm*` | Settings{scanRoot,scanDepth} | CONFIRMATION_REQUIRED | 是 | 写 store settings |
| git.importScanFindings | `root*、depth*、paths[]、dryRun、confirm` | 导入结果 | CONFIRMATION_REQUIRED（非 dryRun）、GIT_SCAN_ROOT_INVALID | dryRun 预览 | 写绑定/档案 |
| git.auditRepo | `repo*、expectedProfileId、strict: bool` | 审计结果 | — | 只读 | 无 |
| git.gitDoctor | `{}` | 体检报告 | — | 只读 | 无 |
| git.remoteList | `repo*` | 远程数组 | git 操作族 | 只读 | 无 |
| git.remoteAdd | `repo*、name*、url*、confirm*` | 远程结果 | CONFIRMATION_REQUIRED | 是 | 写仓库本地 config |
| git.remoteRemove / remoteRename / remoteSetUrl | `repo*、name*（rename: from*,to*）…、confirm*` | 结果对象 | CONFIRMATION_REQUIRED | 是 | 写仓库本地 config |
| git.mirrorList | `repo*` | 镜像数组 | — | 只读 | 无 |
| git.mirrorSet | `repo*、remote*、mirrorUrl*、confirm*`（remote 空=origin，repo 空="."） | `{remote, pushUrls}` | CONFIRMATION_REQUIRED | 是 | 仓库本地 pushurl |
| git.mirrorUnset | `repo*、remote*、confirm*` | `{remote, removed[]}` | CONFIRMATION_REQUIRED | 是 | 同上清除 |
| git.credentialList | `host: string（空=全部）` | CredentialEntry[]{host,username?}（**无密文**） | GIT_CREDENTIAL_REJECTED | 只读 | 无 |
| git.credentialLogin | `host*、username*` | `{host, username}`（**不回 token**） | GIT_CREDENTIAL_REJECTED | 是 | 经系统 helper 写凭据 |
| git.credentialSet | `host*、username*、token*、confirm*` | `null` | CONFIRMATION_REQUIRED、GIT_CREDENTIAL_REJECTED | 是 | **一次性通道**：token 仅本帧有效，处理即清零（desktop.go:810-814），不进日志 |
| git.credentialRemove | `host*、username*、confirm*` | `{host}` | CONFIRMATION_REQUIRED | 是 | helper 擦除 |
| git.legacyPreview | `{}` | gitid 迁移预览 | — | 只读 | 无 |
| git.legacyImport | `sourceDigest*、profileIds[]、confirmBackup、confirmImport*` | 导入记录 | CONFIRMATION_REQUIRED、摘要不符 | 摘要+备份 | 写本产品档案；不动旧配置 |
| git.keygenOptions | `{}` | 能力探测（KeygenOptionsProbe） | — | 只读 | 无 |
| git.keygenPreview | `KeygenCreateRequest*` | 预览 | 参数族 | 只读 | 无 |
| git.keygenCreate | `KeygenCreateRequest{profileId,keyType,algorithm?,expiry?,passphrase?,enableGpgSign?,comment?,outputPath?,dryRun?,confirm?}*` | KeygenResult{profile?,keyType,signingKey,fingerprint?,publicKeyPath?,publicKeyPreview?,localKeyCreated,profileUpdated,warning?}（keygen.go:153-163） | **部分失败**：GIT_KEYGEN_PROFILE_WRITE_FAILED + error.data.partial=KeygenResult（keygen.go:187-188 语义沿承） | dryRun 预览 | 写本机密钥文件+档案 |
| git.keyList | `keyType*` | LocalKeySummary[]{keyType,id,fingerprint,uidOrComment,publicKeyPath?,createdAt?} | — | 只读 | 无 |
| git.keySelect | `profileId*、keyType*、id*、enableGpgSign?: bool、confirm*` | KeygenResult | 同上部分失败 | 是 | 档案 signingKey 更新 |
| git.keyExport | `KeyExportRequest{keyType*,id*,writePath?,overwrite?,confirm?}` | PublicKeyExport{text,writtenPath?} | CONFIRMATION_REQUIRED（覆盖写） | 是 | 可选写公钥文件 |

**session 域**（Preview{cwd,tools[],javaHome?,pathPrepends[],gitIdentity{resolved,profileId?},terminals[]} session.go:31-43；OpenResult{terminalId,pid} session.go:45-48）：

| 方法 | params | result | 专属错误 | 幂等/取消 | 副作用 |
|------|--------|--------|---------|----------|--------|
| session.preview | `path*` | Preview | 解析族 | 只读 | 无（环境仅预览） |
| session.open | `path*、terminalId*、confirm*` | OpenResult | CONFIRMATION_REQUIRED | 每次新会话（不幂等——有意） | **服务进程启动终端子进程**：环境仅作用于该子进程；子进程属服务进程树，客户端退出/服务空闲退出均不终止（INV-3；终端恢复归用户终端自身） |

#### 4.4.4 退役项（相对旧桥接）

| 旧机制 | 处置 | 理由 |
|--------|------|------|
| app.pickFolder | 退役 | WinUI3 原生文件夹选择器（PickSingleFolderAsync），不再跨进程 |
| runtime.install.events（拉取） | 退役 | 由 channel.subscribe + event.install 推送替代；重连对齐走 runtime.install.status |
| __devToolboxInvoke / __devToolboxResolve | 退役 | 传输升级为管道 JSON-RPC（id/params/result 等价映射） |
| __devToolboxCancel（空实现） | 退役 | 取消=runtime.install.cancel（幂等）；该绑定原为空壳 desktop.go:87-89 |
| __devToolboxHeartbeat | 退役 | 升级为 service.ping |
| __devToolboxReportError | 退役 | 客户端本地诊断（不再跨进程写 frontend-error.log） |
| __devToolboxWindow | 退役 | 原生 TitleBar 提供 minimize/maximize/close/drag/isMaximized |

### 4.5 领域事件与集成

**事件通知（发布语言，订阅制）**：

| 通知 | params（json） | 语义 | 订阅 |
|------|---------------|------|------|
| event.install | `{sequence: uint64, taskId: string, task: InstallTask}`——字段与 runtimeinstall.Event 逐一等价（plan.go:143-147）；task.progress{phase,package?,receivedBytes?,totalBytes?}（plan.go:114-119）、task.packages[]{name,fileName,state: done\|reused\|failed,error?}（plan.go:123-128） | 安装全过程事件推送；**语义与现有 runtime.install.events/sink 推送完全一致（仅载体变更）**；终态（完成/失败/取消）在连接存活期必达；中间进度可在背压下丢弃（sequence 供去重排序） | eventType=install |
| event.settings | `{revision: uint64}` | 设置变更提示，客户端重拉 settings.get（FR-P02-03 多出口同步）；**v1.2 起触发场景扩含 settings.setUpdateCheck（自动检查开关变更——关闭后各出口立即清除红点与提示条）** | eventType=settings |

MQ 映射：不适用（本地通道无 MQ）。仓储契约：无持久化。关联域调用：业务处理器进程内挂载（GC-01），本契约不暴露其内部接口。

## 5. 模块清单汇总

### 5.1 对外服务清单

| 交付物 | 说明 |
|--------|------|
| dev-toolbox serve | 服务进程入口（cmd/dev-toolbox 新子命令）；创建管道、分发 75 方法、推送 2 通知、管理生命周期（v1.2 计数同步） |
| 管道端点 | `\\.\pipe\dev-toolbox`（NDJSON/JSON-RPC 2.0/帧上限 8MB/ACL 限当前用户） |
| 客户端接入序列 | connect → service.hello（版本配对）→ 业务方法/channel.subscribe → service.ping 保活 → 断开 |
| CLI 接入序列 | 逐命令：connect → hello → 方法 → 输出 JSON → 退出码 0/2/3/4/5/6（stdout 纯 JSON） |
| CLI update 子命令（v1.2 增量） | `dev-toolbox update`：**进程内直调**更新检查实现（与 project/runtime/git/session/settings 域同路径，不要求服务在运行、不走管道）；无参数（多余参数=usage 2）；stdout 输出与 app.checkUpdate result 同形的纯 JSON；stderr 输出诊断；退出码 0=检查完成且得出结论（upToDate/updateAvailable/unknown）、2=用法错误、5=检查失败（failed，原因同时随 result.message 在 stdout JSON 中）；3/4/6 不使用；CLI 不触发自动检查窗口（trigger 恒按 manual 语义实时请求且记录状态） |
| 契约测试基线 | 69 个继承方法的参数/结果/错误与 desktop.go invoke() 逐一等价（迁移验收标准） |

**检查更新测试要求（v1.2 增量，GC-05/产品纪律 9）**：测试不得访问真实网络——出站 HTTP 走可注入的 base URL（本地测试服务器模拟 GitHub），全部测试隔离 HOME/USERPROFILE/APPDATA/DEVTOOLBOX_SETTINGS。必须覆盖：①有更新（更高语义化版本 → updateAvailable + releaseUrl 指向具体版本页）；②已是最新（同版本 → upToDate）；③预发布与草稿不进入结果（模拟主端点只返回正式版的行为）；④限流（403 + 配额耗尽响应头 → failed + 限流文案）；⑤超时（挂起服务器 → 10s 后 failed）；⑥畸形响应（非 JSON/缺字段 → failed，不猜「有更新」）；⑦尚无发布（404 → unknown + 说明文案）；⑧窗口命中不联网（auto 触发两次，第二次断言出站请求次数为 1 且 fromCache=true）；⑨窗口内版本追平复核（缓存 updateAvailable 后改服务版本重触发 → upToDate）；⑩设置开关读写与 revision 乐观锁冲突；⑪CLI 子命令 stdout 纯 JSON 与退出码映射（含 failed→5）。

### 5.2 SQL 清单 / 5.3 DDL

不适用：本契约无持久化库表（domain-model.md §7）。

## 6. 更新记录

**版本号规则**：vMAJOR.MINOR——契约破坏性变更（方法/参数/错误码语义）升 MAJOR，新增方法/通知/可选参数升 MINOR；帧协议版本（frameProtocol=1）独立于文档版本，演进随 MAJOR。

**变更类型词汇表**：initial/structural/interface_added/interface_changed/interface_removed/notification_added/state_added/rule_added/event_added（含义见引擎词汇表）。

| 版本 | 日期 | 类型 | 目标节 | 变更说明 |
|------|------|------|--------|---------|
| v1.0 | 2026-12-10 | initial | — | 首次生成：命名管道 JSON-RPC 契约（73 方法+2 通知+生命周期语义） |
| v1.0 | 2026-12-10 | rule_added | 4.2/4.4.3/6 | Gate 1 修订（W3/W4，文档修正不动接口）：§4.2 生命周期表补 idle-exiting 进出边；§4.4.3 标题与本表 initial 行计数笔误更正（70→69、74→73） |
| v1.0 | 2026-12-10 | interface_added | 4.4.2 | +service.hello、service.ping、channel.subscribe、channel.unsubscribe（握手/保活/订阅/版本配对，D-IPC-5/6/7） |
| v1.0 | 2026-12-10 | notification_added | 4.5 | +event.install（替代拉取式 runtime.install.events）、+event.settings（多出口主题同步） |
| v1.0 | 2026-12-10 | interface_removed | 4.4.4 | −app.pickFolder（客户端原生气泡）、−runtime.install.events、−5 个窗口机制绑定（invoke/cancel/heartbeat/reportError/window） |
| v1.0 | 2026-12-10 | interface_changed | 4.4.1/4.4.3 | 69 个继承方法：传输由 WebView 绑定（desktop.go __devToolboxInvoke）改为管道 JSON-RPC；方法名/参数/结果/稳定错误码逐一等价不变 |
| v1.0 | 2026-12-10 | rule_added | 3.1/3.4/4.1 | +单实例互斥（INV-1）、ACL 限当前用户（INV-4/D-IPC-9）、保活与判死阈值（D-IPC-6）、空闲退出 30s 且会话阻止（INV-3）、事件背压策略（D-IPC-7）、取消幂等（D-IPC-8）、CLI 退出码 6（D-IPC-11）、部分失败 error.data.partial 形态（D-IPC-4） |
| v1.1 | 2026-12-12 | rule_added | 3.4 | +平台传输层扩展码三枚（IPC_ENDPOINT_BUSY / IPC_ENDPOINT_PATH_TOO_LONG / IPC_TRANSPORT_UNSUPPORTED），为 linux-client 模块 Unix domain socket 传输层增量登记（Gate 1 W2 补齐）；不改动既有码语义与数值 |
| v1.0 | 2026-12-10 | state_added | 4.2 | +ipc.lifecycleState、ipc.connectionState 技术状态机（无业务状态流新增，沿 PRD §7） |
| v1.0 | 2026-12-10 | event_added | 4.5 | event.install/event.settings 事件契约登记（含背压与必达语义） |
| v1.2 | 2026-12-25 | interface_added | 1.2/1.3/4.4.1/4.4.2b/5.1 | **检查更新增量**（D0 报告 00-requirement-clarification-check-update.md；v1.0→v1.2：本表历史行版本号保留原样，头表版本与最新行对齐）：+app.checkUpdate（manual 实时/auto 按 24h 窗口；结果五字段含 status: app.updateCheckStatus；失败走业务结果不走错误帧，无新增稳定码）、+settings.setUpdateCheck（开关写，乐观锁+event.settings）；+D-IPC-13、INV-6、UpdateCheckState 值对象（settings.json updateCheck 区块）；+CLI `dev-toolbox update` 子命令契约（进程内直调，stdout 纯 JSON，退出码 0/2/5）；+检查更新测试要求（本地服务器模拟 7 类响应 + 窗口/复核/开关/CLI 共 11 项，不访问真实网络） |
| v1.2 | 2026-12-25 | enum_added | 3.4/枚举池 | +app.updateCheckStatus（upToDate/updateAvailable/unknown/failed）、app.updateCheckTrigger（manual/auto），已登记 `workspace/01-solution/common-spec/enum-pool.md` client-framework 节 |
| v1.2 | 2026-12-25 | rule_added | 3.4/4.1/4.5 | +出站查询规约（匿名 GET 最新正式版端点、User-Agent=DevToolbox/<version>、走系统代理、10s 超时、24h 窗口常量）；+INV-6 窗口内版本追平复核；+settings.get 视图新增 autoCheckUpdates 字段（缺省 true）；event.settings 触发场景扩含自动检查开关变更 |
| v1.2 | 2026-12-25 | interface_changed | 4.4.1/5.1 | 方法计数 73→75（+2 增量）；退役标记 app.pickFolder 序号 74→76（只挪位次，不改语义）。**下游计数受影响处（实现与后续阶段同步，本次不改这些文件）**：①windows-winui3 栈规则 WU-02 文字「73 方法 + 2 通知」（引擎 payload 资产，归栈治理）；②clients/windows/README.md 与 clients/linux/README.md 的「73 个方法名常量」「73 方法参数/结果 DTO」（DR-03）；③Windows 侧 Core 测试 OpCatalogTests 的落位断言（session.open 紧邻 ssh 块——新方法按域插入后需同步调整；Linux 侧无该测试文件，只需在 Operations.cs 增常量）；④cmd/dev-toolbox/serve.go:13 注释「分发 73 个方法」；⑤linux-client 契约文档与 PRD 的引用计数（本次已同步见下）；⑥ssh-access 文档无总数引用（核对不涉及） |
