# DevToolbox 客户端框架 领域模型（client-framework）

| 属性 | 值 |
|------|-----|
| 版本 | v1.1 |
| 状态 | 草稿 |
| 最后更新 | 2026-12-25 |
| 输入 | prd.md v1.1（同目录）；D1 application-arch.md（P-01~P-04、ADR-010）；v1.1 增量另输入 D0 检查更新澄清报告（00-architecture/client-framework/00-requirement-clarification-check-update.md） |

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
| 检查结果的「未检查 / 检查中」两态 | P3 UI 交互状态（v1.1 增量） | 客户端界面状态；持久化的只有终态结果（见 §3） |
| 提示条的本次运行关闭标记 | P3 UI 交互状态（v1.1 增量） | 客户端 UI 状态，重启即弃 |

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
| 最新发布信息 LatestRelease | 值对象（v1.1 增量） | — | version、releaseUrl、publishedAt | — | 从 GitHub Releases 只读获取的不可变快照；预发布与草稿不进入本对象 |
| 检查结果 UpdateCheckResult | 值对象（v1.1 增量） | — | status、currentVersion、latest（LatestRelease，可空）、checkedAt、message（可空） | status：upToDate / updateAvailable / unknown / failed | 每次完成检查即产出；状态流转见 §3.1；「未检查/检查中」是 UI 过程数据不在本对象内；响应里的 fromCache（窗口命中标志）是元数据，不进本值对象 |
| 上次检查记录 UpdateCheckState | 值对象（v1.1 增量，服务侧持有并持久化） | — | lastCheckedAt、lastResult（UpdateCheckResult 形态） | — | 存放于既有客户端设置文件（settings.json 的 updateCheck 区块）；自动检查 24 小时窗口的判定依据；跨服务与应用重启保留；写入走既有原子替换与文件锁纪律（GC-04） |

一致性边界：服务实例聚合内（连接引用 ↔ 空闲退出）立即一致；连接的订阅/保活状态在聚合内由连接自身维护，随断开销毁。检查更新对象无聚合根（不新建聚合）：UpdateCheckState 由服务进程读写、以文件锁串行化，窗口判定在服务端完成（规则单一来源，产品纪律 4）。

### 3.1 检查结果状态流转（v1.1 增量）

五态流转（详图与触发条件见 PRD §7.4）：

```
未检查（UI 态）→ 检查中（UI 态）→ upToDate | updateAvailable | unknown | failed（终态，持久化进 UpdateCheckState）
任一终态 → 再次发起检查 → 检查中
updateAvailable → 应用升级追平后复核 → upToDate（红点与提示条消失）
```

分类口径：持久化的只有终态结果；「未检查/检查中」为客户端 UI 过程数据（§1 已过滤）。本状态机不引入聚合根——它是值对象字段（status 枚举）的取值流转，不是实体生命周期。

## 4. 子流程 I/O 契约（Step 7）

**无。** 判定理由：本域内不存在「同域独立生命周期聚合」——

- 长时操作任务（运行时安装等）有独立生命周期，但属**运行时上下文**，跨域 → 按关联领域对象处理（见 §5），不在本域建子流程；
- 服务空闲退出计时、接入握手为聚合根**自身的行为过程**，无独立聚合，不构成子流程；
- 审批子流程判定：本域无审批（PRD §2/§11 显式不适用）。

## 5. 关联领域对象（Step 8，只列边界说明，不展开内部模型）

| 关联领域对象 | 所属业务域 | 关联字段 | 需获取信息 | 触发关系 | 映射模式 |
|------------|--------|---------|----------|---------|---------|
| ClientSettings（含主题偏好） | 设置/客户端配置上下文 | 设置键（theme、autoCheckUpdates 等） | 主题偏好、自动检查更新开关、工具状态、源项目清单、快照导入导出 | 客户端启动读取、变更写回、通知同步其他出口（FR-P02-03、FR-P02-05） | 遵奉者（经服务发布语言） |
| InstallTask（长时操作任务） | 运行时上下文 | taskId | 进度/阶段/错误/终态事件；取消请求 | 订阅推送 + 通用取消（FR-P02-04、FR-P04-03） | 遵奉者——事件语义沿用现状一对一，不重设计 |
| Project / GitIdentity / Session / Legacy 上下文对象 | 各业务上下文 | 各自 ID | 视图数据（壳纯透传承载） | 客户端请求-响应转发（FR-P02-02） | 遵奉者——壳不持有、不缓存、不建模其内部 |

关键原则执行：本域只存关联键（taskId、设置键、各 ID），不持久化关联对象内容；关联对象生命周期完全归其所属上下文。例外（v1.1 显式备案）：UpdateCheckState 虽与 ClientSettings 同文件存放，但它不是用户偏好而是服务进程持有的本机状态，由本域（客户端框架上下文）建模并负责窗口判定语义；写入不递增 settings revision、不触发 event.settings（避免每次检查触发全出口重拉）。

## 6. 跨业务域集成（Step 9）

| 关系 | 映射模式 | 说明 |
|------|---------|------|
| 服务进程 ↔ 各业务上下文 | 进程内协作（OHS 于进程内） | 业务模块 RPC 处理器挂载于服务进程，单体内部调用，无跨进程契约（GC-01：服务与 GUI 解耦） |
| 客户端 / CLI → 服务 | 遵奉者 + PL（发布语言） | JSON-RPC 2.0 帧协议 + 方法命名空间 + 错误码表 = 发布语言（D3 产出）；客户端完全遵循，不自建翻译层 |
| 服务 → 接入方（事件） | PL | 通知帧 Schema 为契约；「断线不补发 + status 查询对齐」是契约组成部分（PRD §10 规则 9） |
| 防腐层（ACL） | 不引入 | 客户端为呈现层薄消费，防腐无收益；服务对外模型即发布语言本身 |
| 外部系统（GitHub Releases） | 遵奉者（v1.1 修订） | **检查更新新增运行时只读集成**：服务端匿名 GET 最新正式版端点（预发布与草稿天然排除），解析 tag_name/html_url/published_at 为 LatestRelease；发布源响应结构变化时由服务端适配（防腐于检查引擎内，不穿透到客户端 DTO 以外）；分发下载与安装仍为用户侧行为；不上传任何数据（PRD §10 规则 10） |

集成边界规则执行：

1. 服务对外仅暴露管道端点，不暴露内部模型（PipeEndpoint 值对象为唯一对外形态）；
2. 业务上下文模型不穿透客户端——客户端只消费发布语言 DTO，不引入服务端内部对象概念；
3. 事件/帧 Schema 变更受版本配对约束（VersionPairing.mismatch 阻断），Schema 演进随版本发布而非热兼容。

## 7. 数据模型说明

不适用：本域无持久化库表。用户数据（项目/身份档案/运行时清单/设置）归各业务上下文的存储方案；安装器仅写程序资产与登记项（FR-P01-01/03）。`data-model*.md` 不产出。

## 8. 落盘与领域视图同步

本文件落盘于 `workspace/02-detailed/prd/client-framework/domain-model.md`（按 D2 分册「领域模型落盘」约定命名 domain-model.md）。领域对象有新增（技术实体进入本域模型；v1.1 增量又新增 LatestRelease / UpdateCheckResult / UpdateCheckState 三个值对象）→ 归档后同步 `profiles/dev-toolbox/doc-center.json`（GUI 领域视图数据源）。

**同步方式（2026-12-25 起）**：该文件转为**手工维护**（DR-04 例外条款）。原因：`engine-cli doccenter` 的源文件发现只扫 `profiles/<激活>/` 树、每个文件名只取第一个命中、状态索引只认 frontmatter 格式，读不到仓库根 `workspace/` 下按模块分目录的现行设计文档；自动生成只能得到全局业务架构的空壳域卡，且各模块领域模型的表格体例（本域信息表、对象分类汇总表）也不在它的解析范围内。v1.1 增量的同步已手工完成：三个检查更新值对象进入「日常使用」域的对象图，远程访问、仓库交付元数据与五个全局业务阶段一并补齐。**以后领域划分或领域对象再变，直接编辑该文件；不要带 `--force` 运行生成器**（会把手工内容覆盖回空壳）。消除方式：引擎生成器支持按 manifest 的 `workspace.*` 定位现行文档并合并多模块。

## 更新记录

| 版本 | 日期 | 更新说明 |
|------|------|---------|
| v1.0 | 2026-12-10 | 初始建模：范围明确跳过战略设计；聚合根=服务实例（A1-A4 4/4）；5 类对象分类完成（聚合根 1、域内对象 3、值对象 2、关联领域对象 3 组、过程数据 8 项）；子流程=无（显式判定）；跨域集成=遵奉者+PL，无 ACL |
| v1.1 | 2026-12-25 | 检查更新增量（D0 报告 00-requirement-clarification-check-update.md）：新增值对象 LatestRelease / UpdateCheckResult / UpdateCheckState（不新建聚合根，显式判定）；§3.1 检查结果状态流转（四终态 + UI 两态过滤）；§1 过程数据加 2 项；§5 ClientSettings 扩展 autoCheckUpdates 键与 UpdateCheckState 同文件备案（状态写入不递增 revision）；§6 GitHub Releases 由「无运行时集成」修订为「遵奉者只读查询」；聚合根清单无变化；§8 领域视图同步改为手工维护并已完成（DR-04 例外，生成器读不到仓库根 workspace/ 的现行文档） |
