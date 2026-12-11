# DevToolbox 客户端框架 领域模型（client-framework）

| 属性 | 值 |
|------|-----|
| 版本 | v1.0 |
| 状态 | 草稿 |
| 最后更新 | 2026-12-10 |
| 输入 | prd.md v1.0（同目录）；D1 application-arch.md（P-01~P-04、ADR-010） |

## 0. 本域信息（必输出）

| 项目 | 内容 |
|------|------|
| 本域名称 | 客户端框架（client-framework） |
| 领域分层 | 通用域——行业通用的桌面承载与进程间能力，零业务语义（与 AA「平台支撑域」归类对应：AA 的 DDD 四层归入平台支撑域，本表的战略分层按核心/支撑/通用口径同为通用域，两套口径一致不冲突） |
| 聚合根 | 服务实例（ServiceInstance） |

### 0.1 PRD 范围判定（Step 0）

PRD 标注模块名 client-framework（prd.md 头表「模块 / 域」）→ **范围明确** → 按判定规则跳过战略设计 Step 1~3（不输出业务域清单），直接进入 Step 4 前置过滤。

与全局业务架构的关系说明：本域属 platform 域，是全局产品架构中的一个通用域切片；全局领域划分由 profile 侧全局文档承载（既有 profiles/dev-toolbox/workspace/00-architecture/business-arch.md v2.0），本模型只定义本切片内部的对象与边界，不改动全局划分。

### 0.2 领域实体沿用声明

业务领域实体与规则**沿用现状、不在本域建模**：Project / Repository / Module / RuntimeRequirement / RuntimeInstallation / GlobalRuntimeSelection / RuntimeCatalog / IdentityProfile / LocalBinding / SessionOverride / EffectiveContext / ApplyPlan / Diagnostic 等概念全部归属各业务上下文（D0 §4/§5）。本域新增的仅为技术实体，分类如下。

## 1. 前置过滤：过程数据（Step 4）

| 数据项 | 类别 | 处理方式 |
|--------|------|---------|
| RPC 请求帧 / 响应帧 | P4 请求/响应结构 | JSON-RPC 帧承载，不持久化 |
| 事件通知载荷 | P5 集成载荷 | 通知帧；断线不补发，重连以 status 查询对齐 |
| 错误码 / 错误消息结构 | P4 | 错误对象载体；错误码表由 D3 定义 |
| 保活计时 / 最近心跳时刻 | P7 计算中间值 | 内存计时，连接销毁即弃 |
| 取消注册条目（taskId → 连接） | P7 | 内存任务注册表 |
| 导航位置 / 窗口状态 / 主题呈现态 | P3 UI 交互状态 | 客户端 UI 状态，不持久化 |
| 启动进度提示内容 | P2 展示数据 | 客户端呈现 |
| 帧大小上限 / 事件队列深度等协议参数 | P7 | 协议参数，D3 定义 |

## 2. 聚合根识别（Step 5，A1-A4）

### 2.1 服务实例（ServiceInstance）→ 聚合根（4/4）

| 测试 | 判定 | 依据 |
|------|------|------|
| A1 一致性边界 | ✓ | 连接引用计数 ↔ 空闲退出判定必须立即一致（PRD FR-P04-04）；跨连接的引用状态归本聚合 |
| A2 全局引用 | ✓ | 以固定管道名被客户端/CLI 全局寻址接入（PRD FR-P04-01） |
| A3 生命周期入口 | ✓ | 通道连接、事件订阅仅经服务实例 accept/注册创建与销毁 |
| A4 规则驱动 | ✓ | 生命周期状态（starting/ready/idle-exiting/stopped）驱动接入与退出行为 |

### 2.2 落选候选（显式记录判定）

| 候选 | 判定 | 理由 |
|------|------|------|
| 通道连接 | 域内对象·实体（非聚合根） | 其一致性需求（引用计数）归服务实例聚合；外部不直接引用连接；由服务实例创建（A 测试 0-1 通过） |
| 安装包清单 | 值对象（非聚合根） | 版本+内容集+校验和即身份，不可变、替换即升级，无内部一致性需要守护 |
| WinUI3 窗口/导航壳 | 非领域对象 | 运行时应用对象：导航/窗口状态为过程数据（P3），其持久化关注点（主题偏好）为关联领域对象投影。D0/D1 所称「技术实体」在本分类下不形成聚合/实体，如实降类记录 |

## 3. 领域对象清单（Step 6 / Step 7，业务域内）

| 对象名 | 分类 | 与上级关系 | 核心业务字段 | 关键枚举字段 | 备注 |
|--------|------|-----------|------------|------------|------|
| 服务实例 ServiceInstance | 聚合根 | — | pipeName、processId、serviceVersion、startedAt、connectionRefs、idleGracePeriod、lifecycleState | lifecycleState：starting / ready / idle-exiting / stopped | 单实例互斥锚点；空闲退出判定（宽限默认 30s，PRD §10 规则 8） |
| 通道连接 ChannelConnection | 域内对象·实体 | 属于服务实例 | connectionId、clientKind、clientVersion、connectedAt、lastKeepAliveAt | clientKind：client / cli / tray（tray 为预留值，当前不可达） | 断开即销毁；引用计数输入；保活超时判定所在 |
| 事件订阅 EventSubscription | 域内对象·实体 | 属于通道连接 | subscriptionId、eventType、topicFilter（如 taskId）、createdAt | eventType 沿用现有一对一语义（install 进度/阶段/错误/终态，对应 runtime.install.events） | 退订即销毁；不跨连接共享 |
| 管道端点 PipeEndpoint | 域内对象·值对象 | 属于服务实例 | pipeName、acl（仅当前用户）、frameProtocolVersion | — | 启动时创建，不可变 |
| 版本配对 VersionPairing | 域内对象·值对象 | 属于通道连接 | serviceVersion、clientVersion、compatResult | compatResult：compatible / mismatch | 握手时计算；mismatch 阻断接入（FR-P04-05） |
| 安装包清单 InstallerManifest | 值对象（交付侧） | — | productVersion、contentSet（客户端 exe / 服务 exe / .NET 与 WinAppSDK 运行库）、checksums | — | 安装器静态内容描述；替换即升级（FR-P01-02） |

一致性边界：服务实例聚合内（连接引用 ↔ 空闲退出）立即一致；连接的订阅/保活状态在聚合内由连接自身维护，随断开销毁。

## 4. 子流程 I/O 契约（Step 7）

**无。** 判定理由：本域内不存在「同域独立生命周期聚合」——

- 长时操作任务（运行时安装等）有独立生命周期，但属**运行时上下文**，跨域 → 按关联领域对象处理（见 §5），不在本域建子流程；
- 服务空闲退出计时、接入握手为聚合根**自身的行为过程**，无独立聚合，不构成子流程；
- 审批子流程判定：本域无审批（PRD §2/§11 显式不适用）。

## 5. 关联领域对象（Step 8，只列边界说明，不展开内部模型）

| 关联领域对象 | 所属业务域 | 关联字段 | 需获取信息 | 触发关系 | 映射模式 |
|------------|--------|---------|----------|---------|---------|
| ClientSettings（含主题偏好） | 设置/客户端配置上下文 | 设置键（theme 等） | 主题偏好、工具状态、源项目清单、快照导入导出 | 客户端启动读取、变更写回、通知同步其他出口（FR-P02-03） | 遵奉者（经服务发布语言） |
| InstallTask（长时操作任务） | 运行时上下文 | taskId | 进度/阶段/错误/终态事件；取消请求 | 订阅推送 + 通用取消（FR-P02-04、FR-P04-03） | 遵奉者——事件语义沿用现状一对一，不重设计 |
| Project / GitIdentity / Session / Legacy 上下文对象 | 各业务上下文 | 各自 ID | 视图数据（壳纯透传承载） | 客户端请求-响应转发（FR-P02-02） | 遵奉者——壳不持有、不缓存、不建模其内部 |

关键原则执行：本域只存关联键（taskId、设置键、各 ID），不持久化关联对象内容；关联对象生命周期完全归其所属上下文。

## 6. 跨业务域集成（Step 9）

| 关系 | 映射模式 | 说明 |
|------|---------|------|
| 服务进程 ↔ 各业务上下文 | 进程内协作（OHS 于进程内） | 业务模块 RPC 处理器挂载于服务进程，单体内部调用，无跨进程契约（GC-01：服务与 GUI 解耦） |
| 客户端 / CLI → 服务 | 遵奉者 + PL（发布语言） | JSON-RPC 2.0 帧协议 + 方法命名空间 + 错误码表 = 发布语言（D3 产出）；客户端完全遵循，不自建翻译层 |
| 服务 → 接入方（事件） | PL | 通知帧 Schema 为契约；「断线不补发 + status 查询对齐」是契约组成部分（PRD §10 规则 9） |
| 防腐层（ACL） | 不引入 | 客户端为呈现层薄消费，防腐无收益；服务对外模型即发布语言本身 |
| 外部系统（GitHub Releases） | 无运行时集成 | 用户侧下载行为；安装器不做在线校验（暂无签名证书，校验为用户侧核对来源） |

集成边界规则执行：

1. 服务对外仅暴露管道端点，不暴露内部模型（PipeEndpoint 值对象为唯一对外形态）；
2. 业务上下文模型不穿透客户端——客户端只消费发布语言 DTO，不引入服务端内部对象概念；
3. 事件/帧 Schema 变更受版本配对约束（VersionPairing.mismatch 阻断），Schema 演进随版本发布而非热兼容。

## 7. 数据模型说明

不适用：本域无持久化库表。用户数据（项目/身份档案/运行时清单/设置）归各业务上下文的存储方案；安装器仅写程序资产与登记项（FR-P01-01/03）。`data-model*.md` 不产出。

## 8. 落盘与领域视图同步

本文件落盘于 `workspace/02-detailed/prd/client-framework/domain-model.md`（按 D2 分册「领域模型落盘」约定命名 domain-model.md）。领域对象有新增（技术实体进入本域模型）→ 归档后在项目根运行 `node {engine.cli} doccenter` 再生成 doc-center.json。已知限制（承接 D1 结论，待 owner 裁定后消除）：doccenter 源文件发现走 `profiles/<active>/` 树（payload/engine/gui/lib/domains.js findFile，精确文件名匹配），本文件所在的项目根 workspace 树不在其发现范围内，同步仍会落在旧全局文档上。

## 更新记录

| 版本 | 日期 | 更新说明 |
|------|------|---------|
| v1.0 | 2026-12-10 | 初始建模：范围明确跳过战略设计；聚合根=服务实例（A1-A4 4/4）；5 类对象分类完成（聚合根 1、域内对象 3、值对象 2、关联领域对象 3 组、过程数据 8 项）；子流程=无（显式判定）；跨域集成=遵奉者+PL，无 ACL |
