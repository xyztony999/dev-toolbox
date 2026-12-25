# 枚举池（common-spec）

> 全模块共享枚举登记处（G1-07 检查依据：API 文档引用的枚举须在此有定义且无重复）。按模块分节登记；新增枚举先登记后引用。值一经发布不再改义，演进走新增值。

## client-framework（2026-12-10 D3 登记）

| 枚举 code | 值 (code=label) | 用途 | 事实源 |
|-----------|----------------|------|--------|
| ipc.lifecycleState | starting=启动中 / ready=就绪 / idle-exiting=空闲退出中 / stopped=已停止 | 服务实例生命周期状态 | 本模块契约（api-client-framework.md §4.2） |
| ipc.connectionState | connected=已连接 / disconnected=已断开 | 通道连接状态 | 同上 |
| ipc.clientKind | client=桌面客户端 / cli=命令行 / tray=托盘（预留） / mcp=本机 MCP 桥 | 接入方类型 | 同上；tray 为预留值，当前不可达。mcp 由 ssh-access 于 2026-12-15 新增值，原值语义不变 |
| ipc.compatResult | compatible=版本兼容 / mismatch=版本不配对 | 握手版本配对判定 | 同上 |
| ipc.eventType | install=长时操作事件 / settings=设置变更事件 / sshConfirm=代执行确认请求 | 通道事件订阅类型 | 同上。sshConfirm 由 ssh-access 于 2026-12-15 新增值，原值语义不变；载荷见 api-ssh-access.md |
| client.themeMode | system=跟随系统 / light=浅色 / dark=深色 / custom=自定义 | 主题偏好模式 | frontend/src/theme.ts ThemePref；internal/clientsettings ThemeMode（沿用） |
| install.packageState | done=完成 / reused=复用 / failed=失败 | 安装分包结果状态 | internal/runtimeinstall/plan.go:126（沿用） |
| app.updateCheckStatus | upToDate=已是最新 / updateAvailable=有新版本 / unknown=无法判断 / failed=检查失败 | 更新检查结果状态 | api-client-framework.md §4.4.2b（2026-12-25 检查更新增量登记） |
| app.updateCheckTrigger | manual=手动检查（恒实时请求） / auto=自动检查（按 24h 窗口判定） | 更新检查触发方式 | 同上 |

## ssh-access（2026-12-15 D3 登记）

| 枚举 code | 值 (code=label) | 用途 | 事实源 |
|-----------|----------------|------|--------|
| ssh.keyPurpose | host_login=主机登录 / repo=仓库 | 密钥用途 | api-ssh-access.md |
| ssh.keyStatus | active=可用 / retired=停用 | 密钥生命周期 | 同上 |
| ssh.hostStatus | enabled=启用 / disabled=停用 | 主机档案生命周期 | 同上 |
| ssh.passwordPresence | set=已设置 / unset=未设置 | 主机口令是否已封存 | 同上；不表示口令正文 |
| ssh.connectivity | unknown=未知 / ok=成功 / failed=失败 | 主机最近一次连通结果 | 同上 |
| ssh.allowedOp | probe=测试连通 / exec=执行命令 / upload=上传文件 / download=下载文件 | 授权与代执行的操作种类 | 同上 |
| ssh.grantStatus | active=生效 / revoked=撤销 | 授权生命周期 | 同上 |
| ssh.executionStatus | pending_confirm=等待确认 / rejected=已拒绝 / timed_out=已超时 / running=执行中 / completed=已完成 / failed=执行失败 | 一次代执行的状态 | 同上 |

## 引用但不登记（值清单归所属业务上下文）

| 名称 | 归属 | 说明 |
|------|------|------|
| install.taskState、install.progress.phase | 运行时上下文（internal/runtimeinstall） | 本模块契约透传其值，不在本池重复定义 |
| 各业务对象状态/类型枚举 | 各业务上下文 | 本模块仅透传展示 |
