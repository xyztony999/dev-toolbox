# 枚举池（common-spec）

> 全模块共享枚举登记处（G1-07 检查依据：API 文档引用的枚举须在此有定义且无重复）。按模块分节登记；新增枚举先登记后引用。值一经发布不再改义，演进走新增值。

## client-framework（2026-12-10 D3 登记）

| 枚举 code | 值 (code=label) | 用途 | 事实源 |
|-----------|----------------|------|--------|
| ipc.lifecycleState | starting=启动中 / ready=就绪 / idle-exiting=空闲退出中 / stopped=已停止 | 服务实例生命周期状态 | 本模块契约（api-client-framework.md §4.2） |
| ipc.connectionState | connected=已连接 / disconnected=已断开 | 通道连接状态 | 同上 |
| ipc.clientKind | client=桌面客户端 / cli=命令行 / tray=托盘（预留） | 接入方类型 | 同上；tray 为预留值，当前不可达 |
| ipc.compatResult | compatible=版本兼容 / mismatch=版本不配对 | 握手版本配对判定 | 同上 |
| ipc.eventType | install=长时操作事件 / settings=设置变更事件 | 通道事件订阅类型 | 同上 |
| client.themeMode | system=跟随系统 / light=浅色 / dark=深色 / custom=自定义 | 主题偏好模式 | frontend/src/theme.ts ThemePref；internal/clientsettings ThemeMode（沿用） |
| install.packageState | done=完成 / reused=复用 / failed=失败 | 安装分包结果状态 | internal/runtimeinstall/plan.go:126（沿用） |

## 引用但不登记（值清单归所属业务上下文）

| 名称 | 归属 | 说明 |
|------|------|------|
| install.taskState、install.progress.phase | 运行时上下文（internal/runtimeinstall） | 本模块契约透传其值，不在本池重复定义 |
| 各业务对象状态/类型枚举 | 各业务上下文 | 本模块仅透传展示 |
