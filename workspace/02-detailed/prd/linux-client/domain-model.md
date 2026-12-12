# linux-client 领域模型

| 属性 | 值 |
|------|-----|
| 版本 | v1.0 |
| 状态 | 草稿 |
| 最后更新 | 2026-12-12 |

## 战略设计

### 1.1 业务域划分

| 业务域 | 边界 | 判定依据 |
|--------|------|---------|
| Linux 桌面客户端交付域（本业务域） | 以 Linux 平台的交付形态与使用出口为边界 | 只含平台支撑能力，无业务规则；与 client-framework（Windows 出口）共享同一 Go 服务与契约 |
| 各业务上下文（项目/运行时/Git 身份/会话/设置） | 由既有模块承接 | 本域只透传，不建模内部 |

### 1.2 业务域关系映射

| 当前域 | 对方域 | 模式 | 说明 |
|--------|--------|------|------|
| Linux 客户端交付域 | Go 应用服务 | 遵奉者 | 客户端完全遵循 D3 契约（73 方法 + 2 通知零改名） |
| Linux 客户端交付域 | Windows 客户端交付域 | 共享内核（PL） | 同一契约与帧协议为发布语言；两端仅传输介质与承载形态不同 |

## 战术设计

### 2.1 聚合根

**服务实例 ServiceInstance**（沿用 client-framework 领域模型，域内对象随传输替换调整）：

- 一致性边界：单实例 + 通道集合 + 事件订阅 + 会话追踪；
- 外部引用入口：客户端/CLI 经通道访问；
- 状态机：ready → idle-exiting → stopped（D-IPC/GC-13）。

### 2.2 对象分类（5 类）

| 分类 | 对象 | 说明 |
|------|------|------|
| 聚合根 | ServiceInstance | 同 client-framework |
| 域内实体 | UnixSocketEndpoint（替换 PipeEndpoint）、ChannelConnection、EventSubscription | Linux 侧端点实体；连接与订阅结构不变 |
| 域内实体 | AvaloniaShell | Linux 客户端窗口/导航壳实例（对应 Windows 的 WinUI3 壳） |
| 值对象 | VersionPair（客户端/服务版本）、ThemePreference（mode + accent）、PackageArtifactRef（产物三元组） | 不可变，替换而非修改 |
| 子流程 | 无（同 client-framework：运行时安装等长时流程由业务上下文持有，本域只透传事件） |
| 关联领域对象 | InstallTask、ClientSettings、Project、IdentityProfile、SessionOverride、LegacyContext | 仅 ID/透传引用，不建模内部 |
| 过程数据 | 导航选中态、页面筛选与表单草稿、进度渲染态 | 非持久化 |

### 2.3 UnixSocketEndpoint 的关键约束

| 维度 | 约束 |
|------|------|
| 路径 | 运行期目录（XDG_STATE_HOME/RuntimeDir 优先，回退用户状态目录）下本产品子目录；路径长度受 `sun_path` 108 字节限制，需校验并给出明确错误 |
| 权限 | 目录 0700、socket 文件 0600（对齐 Windows DACL「仅当前用户」语义） |
| 单实例 | socket 路径存在且 `net.Dial` 成功 → 已有服务在运行；存在但 Dial 失败 → 本产品创建的僵尸残留，清理后重建 |
| 生命周期 | 随服务进程退出由内核回收；异常退出残留按下一条清理 |

### 2.4 与 Windows 侧领域模型的差异登记

| 差异 | Windows | Linux | 理由 |
|------|---------|-------|------|
| 端点实体 | PipeEndpoint（命名管道 + DACL） | UnixSocketEndpoint（socket 文件 + 0600/0700） | 平台传输差异，属域内实体 |
| 客户端壳实体 | WinUI3Shell | AvaloniaShell | 平台承载差异 |
| 其余（聚合根、连接、订阅、事件、值对象、关联对象、过程数据） | — | 完全一致 | 契约零改名 + 领域模型复用 |