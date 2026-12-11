# Gate 2 验证报告 — 代码→交付门控

**模块**：client-framework（B/F 产物）
**检查时间**：2026-12-11（文件名日期沿用流水线批次 2026-12-10）
**检查人**：交付检查员（validation skill / Gate 2，只查不改）
**激活链**：engine-rules（GR-01~06）⊕ go-core-rules（GC-01~09）⊕ product-rules（业务 1~10）
**Profile 绑定核实**：`.claude/settings.json` ACTIVE_PROFILE=dev-toolbox、ACTIVE_STACKS=go-core,go-webview-vue3-antd；`.claude/.profile-mounts.json` 挂载与 `profiles/dev-toolbox/profile.yaml` 已读。注：本模块前端已按 D0 决策 2 弃用 Vue/WebUI（go-webview-vue3-antd 栈的前端规约对象 `frontend/` 已整体删除），故前端扫描对象为 `clients/windows` WinUI3/.NET 产物，按产品纪律与 ER-04 执行。

## 0. 扫描范围与依据

- 本次交付改动文件（`git status --porcelain`，2026-12-11 实测）：新增 `internal/ipc/**`（25 文件，`ls` 计数）、`cmd/dev-toolbox/serve.go`、`clients/windows/**`；修改 `cmd/dev-toolbox/main.go`、`cmd/dev-toolbox/project.go`、`go.mod`、`go.sum`、`profiles/dev-toolbox/doc-center.json`、knowledge 两索引；删除 `cmd/dev-toolbox/desktop_*.go`、`internal/desktop/**`、`frontend/**`。
- 契约事实源：`workspace/02-detailed/api/client-framework/api-client-framework.md` v1.0（D3，73 方法+2 通知）；交互事实源 `workspace/02-detailed/interaction/local-developer/client-framework/client-framework.md` v1.0（D4）。
- 设计依据（ask 给定）：B 摘要与 F 摘要（INDEX.md modules.client-framework.backend/frontend 已更新）。

## 1. 编译与测试门控

| 项 | 命令 | 结果 | 口径 |
|---|------|------|------|
| Go 编译 | 脚本执行 `go build ./...` | exitCode=0 | 脚本结果原样采信（GR-02），本闸未重跑 |
| 客户端编译 | `dotnet build clients/windows/src/DevToolbox.App/DevToolbox.App.csproj -c Release` | exitCode=0（note=通过） | 脚本结果原样采信（GR-02），本闸未重跑 |
| gofmt | 本闸复跑 `gofmt -l cmd internal` | 无输出（全部已格式化） | GC-08 扫描项 |
| Go 测试 | 本闸复跑 `go test ./internal/ipc/ -count=1` | `ok dev-toolbox/internal/ipc 3.042s`（32 个测试函数，计数见 `grep -c "^func Test"`=11+4+5+8+4） | GR-03/04 针对性复核 |
| Go race | 本闸复跑 `go test ./internal/ipc/ -race -count=1` | `ok dev-toolbox/internal/ipc 5.947s` | 印证交付声明「含 -race」 |
| 客户端 Core 测试 | 本闸复跑 `dotnet test tests/DevToolbox.Client.Core.Tests/DevToolbox.Client.Core.Tests.csproj --no-build` | **34/34 全部通过**；运行结束后 testhost 进程崩溃/挂起（见 §6 与 WARN W-5） | 交付声明 34/34，本闸独立复核一致 |

## 2. 后端规则扫描（go-core GC-01~09 × GR-01~04 × product-rules）

| # | 检查项 | 结果 | 证据 |
|---|--------|------|------|
| GC-01 | 服务层不依赖 WebView/Vue/GUI 事件循环 | PASS | `internal/ipc/protocol.go:5-8` 包注释与全包 imports 仅 stdlib+x/sys+internal 服务层；`grep -rn webview cmd internal`（*.go）0 命中；go.mod 已去 webview 依赖与 replace（diff 实读）；`cmd/dev-toolbox/main.go` 已删 runDesktop 入口（diff 实读） |
| GC-02 | 平台差异经小型 OS 适配器 + build tags；无 CGO | PASS | `internal/ipc/pipe_windows.go:1`（//go:build windows）、`pipe_other.go:1`、`tracker_windows.go:1`、`tracker_other.go:1`；适配器无 CGO（x/sys/windows + overlapped IO，`pipe_windows.go:184-251` 自管 OVERLAPPED 说明）；`grep "go:build.*gui"` 0 命中 |
| GC-03 | 外部进程参数数组/context 超时；禁拼接 shell | PASS(带观察 O-1) | `internal/ipc/helpers.go:198-210` startOpen 用 exec.Command("rundll32"/"explorer"/"open"/"xdg-open", 参数数组)，无 shell 拼接；客户端侧 `clients/windows/src/DevToolbox.Client.Core/Rpc/ServiceLauncher.cs:61-69` ProcessStartInfo 参数数组。观察 O-1：startOpen 无 ctx/Dir（与迁移基线 desktop.go 逐字节等价，属沿承非新增） |
| GC-04 | 原子替换/锁、可注入依赖点 | PASS | `internal/clientsettings` lock+原子写（沿承，未改）；`internal/ipc/service.go:29-52` Options 注入点（PipeName/超时/tracker/DebugLog）；`testutil_test.go:34-46` 注入实证 |
| GC-05 | 测试沙箱与适配器，不碰真实用户配置 | PASS | `internal/ipc/testutil_test.go:16-31` isolateEnv（HOME/USERPROFILE/APPDATA/XDG/GIT_CONFIG_GLOBAL/SYSTEM 重定向）；`service_pipe_windows_test.go:24-25` sandboxPipeName 不占用固定管道名 |
| GC-06 | 长时可取消、错误稳定分类、输出不泄露凭据 | PASS | `runtime.install.cancel` 幂等（`internal/runtimeinstall/task.go:260-272` 实读：终态返回当前态不报错）；稳定码=首 token 机制 `protocol.go:163-174`；IPC 层日志仅生命周期摘要（`service.go:113-118` debugf；`grep` 敏感载荷近日志 0 命中） |
| GC-07 | 接口改动完整回归；迁移行为对比 | PASS(带观察 O-2) | 4 个新增通道方法均有真管道 e2e（`service_pipe_windows_test.go` TestServeEndToEndLoopback/TestVersionMismatchClosesConn/TestBusinessBeforeHelloOverPipe/TestFrameTooLargeOverPipe/TestSecondServeReturnsAlreadyRunning/TestSessionOpenRequiresConfirmOverPipe）；69 个继承方法为传输层替换，回归=ipc 包 32 测试+本闸真实服务联测（§4）。观察 O-2：无逐方法×73 的全量契约回归表（见 WARN W-3） |
| GC-08 | gofmt/vet/build/test 全过；GUI 独立 tag | PASS | 脚本四项全过（采信）+本闸 gofmt/test 复跑过；WebView 宿主已退役，无 GUI tag 遗留 |
| GC-09 | 版本锁定于真实 go.mod/go.sum；不伪造 | PASS | `go.mod` diff：`golang.org/x/sys v0.30.0` 新增、webview 依赖移除；无凭空依赖 |
| 产品纪律 3 | token 不落档案/日志/广播/回显；一次性通道 | PASS | `internal/ipc/methods_git.go:440-463` credentialSet 处理即清零、result=null、不进日志；`methods_git.go:413-437` credentialList/License 无密文无 token 回显；事件载荷不含凭据（`events.go:65-82` 仅 install/settings 两类） |
| 产品纪律 4 | 核心业务逻辑唯一来源为 Go 服务 | PASS | C# 层仅 DTO/主题归一化/编排，无业务规则复制（`AccentPalette.cs:34-47` 与 clientsettings.NormalizeAccent 同规则、D4 §14 明示客户端同规则；服务端 SetTheme 仍为事实校验方，实测拒绝 `#zzz`） |
| 产品纪律 7 | 扫描只读 | PASS | `methods_project.go:20-28` scanPreview 直传 project.ScanPreview（只读沿承）；contract §1.2 不做什么 |
| 产品纪律 9 | 测试隔离 | PASS | 同 GC-05 证据；本闸真实服务联测亦在独立沙箱 APPDATA/HOME 下进行（§4） |
| ER-04 | 文案自然性（用户可见错误） | PASS(带观察 O-3) | 客户端扫描「操作成功/请稍候/太棒/emoji/感叹号堆叠/确定主按钮」0 命中（grep 实测）；主按钮=动作文字（DialogService.cs:24）。观察 O-3：服务端 app.open 白名单拒绝文案为「只能打开 DevToolbox 的仓库页面/数据目录」（helpers.go:177/187，与旧桥 desktop.go:1064/1078 逐字等价），无稳定码首 token——属沿承基线，非本次引入（见 WARN W-4 ②） |

## 3. 前端规则扫描（clients/windows，按本模块适用子集）

| 区域 | 检查 | 结果 | 证据 |
|------|------|------|------|
| 壳与接入 | D4 §3 三态接入/重连 InfoBar/版本阻断/单实例 | PASS | `ShellViewModel.cs:76-114`（连接失败文案「DevToolbox 服务没有启动起来。点重试再连接一次。」、版本阻断页）；`SingleInstanceGuard.cs:10-13` 命名 Mutex+激活事件 |
| 保活 | 15s ping | PASS | `RpcClientOptions.cs` KeepAliveInterval=15s；`DevToolboxRpcClient.cs:506-534` KeepAliveLoop |
| 事件订阅 | F3 event.install/event.settings | PASS | `ShellViewModel.cs:82-83` 订阅 install+settings；`RuntimeInstallViewModel.cs` EnterAsync 订阅/LeaveAsync 退订/sequence 降序去重/断线后 status 对齐（实读 ：280-345, :404-417）；`InstallTaskStore` 壳层任务卡 |
| 主题 | D4 §14 等价迁移 | PASS | `AccentPalette.cs` 默认 #a34b2a、#abc→#aabbcc 小写、非法回空（与 theme.ts 逐规则对齐，git show HEAD:frontend/src/theme.ts 实读比对） |
| 文案 ER-04 | 禁三类 AI 味 | PASS | grep 模式扫描 0 命中（§2 O-3 证据行） |
| 偏差备案 | 工具链/等价裁定 | PASS | `clients/windows/README.md:68-77,79-140`（WinAppSDK 2.6.5 降级、x:Bind 纪律、7 条实现裁定） |

## 4. 前后端契约对齐（GR-05/06，命名管道 JSON-RPC 口径）

### 4.1 方法名对齐（AL-001/002 等价：D3 §4.4.1 ↔ Go handlers ↔ C# Op）

机械比对脚本（python，三方集合 diff，本闸执行）：**73=73=73，双向 diff 为空**。
- Go：`internal/ipc/handlers.go` buildHandlers 72 项 + dispatch 内 `service.hello` = 73；退役项（app.pickFolder、runtime.install.events、5 个窗口绑定）不注册，未知方法 -32601/OPERATION_NOT_ALLOWED（`dispatch.go:39-51`，测试覆盖 dispatch_test.go:95-108）。
- C#：`Operations.cs` Op.All 73 项（注释「runtime（14）」为笔误，实际常量 13 个，与方法集无关——INFO I-1）。
- App 层引用：66 方法直接引用；9 个未直引方法中 7 个经 Core 层调用（hello/ping/subscribe/unsubscribe/event.*），3 个为 D4 声明但 UI 未绑定的缺口（见 §4.6 与 CRITICAL/WARN）。

### 4.2 字段对齐（AL-003：DTO ↔ Go json tag，逐字段实读）

| 契约对象 | Go 侧 | C# 侧 | 结果 |
|---|---|---|---|
| service.hello params/result | `methods_service.go:9-25`（clientKind/clientVersion；serviceVersion/frameProtocol/compat/instance{startedAt,pid}） | `HelloModels.cs`、`RpcClientOptions.cs`（ClientKind=client、Version=0.2.0） | PASS |
| channel.subscribe/unsubscribe | `methods_service.go:72-105`（eventType/topic；subscriptionId） | `DevToolboxRpcClient.cs:332-374` | PASS |
| event.install params | `internal/runtimeinstall/plan.go:130-152` Event{sequence,taskId,task}；task{taskId,planId,planDigest,state,progress{phase,package,receivedBytes,totalBytes},packages[{name,fileName,state,error}],installationId,error} | `RuntimeModels.cs:480-568` 逐字段同名 | PASS |
| event.settings params | `events.go:76-82` {revision} | `DevToolboxRpcClient.cs:428-435` | PASS |
| settings 视图/结果 | `helpers.go:78-104`（schema/revision/theme/customAccent/sourceProjects[{path,label,binding,note}]/snapshots；remove→{settings,removed}；import→{settings,record,backedUp}） | `SettingsModels.cs`（同名全量） | PASS |
| project / session / git Profile / marks / ConfigChange / KeygenResult / LocalKeySummary / KeyExport | `internal/project/model.go`、`internal/session/session.go:31-48`、`internal/gitidentity/{store,legacy,apply,keygen}.go`（D3 §4.4.3 引证行一致） | `ProjectModels.cs:165-206`、`SessionModels.cs`、`GitModels.cs`（180 个 JsonPropertyName 抽验全同名） | PASS |
| 继承方法入参抽样 | settings.setTheme{mode,accent,expectedRevision}、project.register{rootPath,displayName,candidateId,expectedEvidenceDigest}、git.applyProfile{scope:global\|repos,dryRun,confirm}（scope 值 `repos` 与旧 GitIdentity.vue:311/327 逐字等价）、runtime.install.{preview,start}{planId,planDigest,expectedRevision=0,confirm}（旧 RuntimeInstall.vue:83-103 等值）、session.open{path,terminalId,confirm} | 各 ViewModel 实读（SettingsViewModel.cs:126-133、ProjectsViewModel.cs:247-334、GitIdentityViewModel.cs:415-453、RuntimeInstallViewModel.cs:367-412、SessionManagerViewModel.cs:150-155） | PASS |

### 4.3 事件 ↔ 订阅（AL 对齐）

- 订阅制：`hub.deliver`（events.go:84-105）仅向匹配 eventType 的连接投递，重复订阅不重复投递（连接级判定）；背压：终态/install 中间进度可丢（`isTerminalTaskState`：complete/failed/cancelled/partial 终态必达，conn.go:210-253；1s 窗口 3 次溢出断开）——与 D-IPC-7 逐条一致。
- event.settings 发布点=setTheme/addSourceProject/removeSourceProject/importSnapshot（methods_settings.go:40/61/77/122），与 D3 §4.5「设置变更提示重拉 settings.get」一致；实测通知到达（§5）。
- 断线不补发、重连以 runtime.install.status 对齐：服务端仅订阅制推送（无补发路径）；客户端重连后 status 对齐（RuntimeInstallViewModel.cs:404-417）+ 自动重握手重订阅（DevToolboxRpcClient.cs:573-632）。

### 4.4 错误码与取消语义（AL-005 + D-IPC-8）

- 数值码：-32700/-32600/-32601/-32602/-32603/-32000（protocol.go:60-67）与 D3 §3.1 保留码一致；业务错误 -32000+data.code 首 token；部分失败 error.data.partial（keygenCreate/keySelect → GIT_KEYGEN_PROFILE_WRITE_FAILED + KeygenResult，methods_git.go:514-559；客户端 Partial 承载与重试写档案路径 KeygenPanelViewModel.cs:294-341）。
- 客户端稳定码解析：data.code 优先，缺省回退消息首含 `_` token（DevToolboxRpcClient.cs:470-504）——与服务端首 token 机制同源。
- 取消：runtime.install.cancel 幂等（task.go:260-272 终态返回不报错）+ 客户端透传幂等（xunit CancelIsIdempotentOnMockService_Passthrough）+ 真实服务联测未测 cancel（无长任务注入，非阻断）。
- D-IPC-11 退出码 6：CLI-over-pipe 未接线（INDEX backend note 已如实备案，本闸确认 serve.go 仅 0/2/5，属已声明偏差非新发现——WARN W-4 ① 汇总）。

### 4.5 真实服务 RPC 往返（交付声明「留 Gate 2」项，本闸执行）

沙箱环境（独立 APPDATA/HOME/XDG/GIT_CONFIG，固定管道预先确认空闲 `pipe-check.ps1`=NONE）运行 `go build -o <sandbox>/dev-toolbox.exe ./cmd/dev-toolbox`（目标构建，非全量门控）+ PowerShell NamedPipeClientStream 脚本（E:/Temp/zcode-bash-ocvYTt/gate2-livecheck/rpc-roundtrip.ps1、settheme-custom.ps1）。13 项全部 PASS：

1. service.hello（compat=compatible，serviceVersion=0.2.0）
2. service.ping（result.now）
3. settings.get（revision=1）
4. channel.subscribe（subscriptionId 下发）
5. settings.setTheme dark+accent（revision=2，custom 外 accent 清空=契约语义，非缺陷）
6. **event.settings 通知到达**（无 id 帧，params={revision:2}）
7. channel.unsubscribe（result={}）
8. 退役方法 app.pickFolder → -32601/OPERATION_NOT_ALLOWED
9. 版本不配对 → -32000/VERSION_MISMATCH
10. mismatch 后连接关闭（EOF）
11. 未握手业务调用 → -32000/HELLO_REQUIRED
12. setTheme(custom) accent=#a34b2a 落盘归一化
13. 非法 accent `#zzz` → -32000/CLIENT_SETTINGS_ACCENT_INVALID 拒绝

联测后 serve 进程终止、管道确认释放（pipe-check.ps1=NONE），未触碰真实用户配置。

### 4.6 D4 Action 绑定复核（实现 ↔ PageSpec）

CRITICAL/WARN 缺口见 §5；其余 D4 声明的 Action（7 域全部读写流、keygen 全族、legacy 双迁移区、快照、主题、app.open/info、project 全族、runtime 全族）逐一有 UI→Op 绑定（§4.1 的 66 方法引用清单）。

## 5. 发现清单

### CRITICAL（阻断，须修复后重跑本 Gate）

- **C-1 `git.credentialSet` UI 通道断裂（死按钮）**：`clients/windows/src/DevToolbox.App/Controls/RemoteManagerControl.xaml.cs:73-74` `OnCredentialSetClick` 为空方法体，而 `RemoteManagerControl.xaml:104` 的「写入 helper」按钮 Click 绑定该处理器——点击无任何行为；`RemoteManagerViewModel.CredentialSetAsync`（:219）与 `GitIdentityViewModel.CredentialSetAsync`（:808）全仓 0 调用者（grep 实证）；`RemoteDialogMode` 枚举（:269-275）与 `SubmitDialogAsync` 分支（:125-155）均无凭据模式，不存在替代路径。对照基线：旧 `frontend/src/GitIdentity.vue:386-391,634` 有完整一次性 token 写入流（写入后清零 credToken）。违反 D4 §9 Action 绑定（写入凭据→credentialSet）与 F1「14 旧视图功能等价覆盖」声明，触碰 GR-05「契约逐一对齐」与产品纪律 3 的手工 PAT 一次性通道设计。修复建议：在 `OnCredentialSetClick` 中一次性取 `TokenBox.Password` → 调 `VM.CredentialSetAsync(token)` → finally 清空 PasswordBox（原注释即此意图）。

### WARN（建议项，确认后可交付）

- **W-1 `git.saveScanRoot` 未绑定 UI**：D4 §7.6「扫描根保存（git.saveScanRoot confirm）」无实现调用（GitIdentityViewModel 仅有本地 ScanRoot 状态，:76/:283/:694/:731-736）；扫描根不持久化，重启回退 bootstrap.settings 默认值。功能缺口，无数据风险。
- **W-2 `git.mirrorList`/`project.get` 未绑定 UI**（等价替代）：镜像状态经 `git.remoteList` 的 `RemoteInfo{mirror,pushUrls}` 直出（internal/gitidentity/scan.go:19-25 + RemoteManagerControl.xaml 行模板）；项目详情四页签直接消费 `project.list` 的完整 Project 对象（ProjectsViewModel Selected 流）。与 D4 §9/§4 的 Action 声明存在偏差但数据路径等价，建议在 D4 补一条实现裁定备案（沿 README 偏差记录格式）。
- **W-3 无逐方法×73 全量契约回归**：ipc 包测试直接覆盖约 20 个方法名（通道语义/退役项/参数校验/代表域）；其余继承方法等价性依赖 B1 的逐一比对与 handler 直调同一服务函数的代码事实（本闸抽查 settings/project/git/session/runtime 13 个方法签名与旧桥逐字段一致）。建议后续补 73 方法参数/结果快照型契约测试。
- **W-4 已声明偏差汇总（非新发现，确认即可）**：① D-IPC-11 退出码 6 属 CLI-over-pipe 接线，本阶段未接线（INDEX backend note）；② 服务端 app.open 白名单拒绝文案无稳定码首 token（helpers.go:177/187，与旧桥逐字等价；D3 §4.4.3 app.open 专属错误行据此宜注记「白名单内越界=中文直显，未知 kind=OPERATION_NOT_ALLOWED」）；③ WinAppSDK 2.6.5 降级与 x:Bind 纪律（README 已备案）。
- **W-5 客户端测试套件收尾不干净**：34 项全部通过后 testhost 进程崩溃/挂起（本机 Debug 环境 2 次复现，见 §6 回填）；`dotnet test` 不退出将挂起 CI。疑似方向（未验证，仅备查）：RpcClient 的 KeepAlive/重连后台任务在 DisposeAsync 后仍持有 pipe 读写循环，或 xunit teardown 竞态。建议排查后重跑确认 `dotnet test` 干净退出。

### INFO

- I-1 `Operations.cs:38` 注释「runtime（14）」应为（13）；常量集本身正确（73/73 比对不受影响）。
- I-2 首-token 稳定码含标点（如 `CLIENT_SETTINGS_ACCENT_INVALID:`，§4.5 第 13 项实测）——沿承 desktop.go failed() 机制原样，客户端 data.code 直取不影响呈现。
- I-3 settings 多出口同步：服务端不监听 settings.json 外部变更（CLI 改动不触发 event.settings），但 Get 每次读盘+乐观锁 revision 冲突可检出（clientsettings/store.go:44-59、theme.go:51-53）；与 D3 FR-P02-03 的「事件到达即重拉」不冲突。

## 6. 测试覆盖率（本模块口径）

| 层 | 结果 | 口径 |
|---|------|------|
| 后端 ipc 服务层 | 32 测试全过（含真管道 e2e 与 -race，本闸复跑） | 通道协议/握手门禁/背压/生命周期/单实例/DACL 形状/会话确认 |
| 契约往返 | 真实服务 13 项联测全过（本闸执行，§4.5） | 补齐交付声明留 Gate 2 项 |
| 客户端 Core | xunit **34/34**（交付声明，本闸独立复核一致；testhost 收尾异常见 W-5） | hello 门禁/乱序 id/稳定码+partial/事件推送/断线重连/取消透传/帧协议/主题归一化 |

**回填（2026-12-11）**：本闸独立复核 `dotnet test tests/DevToolbox.Client.Core.Tests/DevToolbox.Client.Core.Tests.csproj --no-build -l "console;verbosity=normal"`（Debug 配置）——**34/34 全部通过**（console 逐项输出与汇总「通过数: 34」一致：AccentPalette 25 项含理论数据行、RpcClientLoopback 9 项、FrameIO 3 项；覆盖 hello 首帧门禁/乱序 id 匹配/稳定码+partial/事件推送/断线重连/取消透传），**与交付声明一致**。但两次独立运行均出现**测试主体完成后 testhost 不正常终止**：首运行 testhost 空转 40+ 分钟无输出（CPU≈5s）被终止；二运行 34 项通过后报「测试运行已中止。原因: 测试主机进程崩溃」并挂起至外部超时（总时间 6.99 分钟≈超时上限，非测试耗时）。测试本体结论不受影响，`dotnet test` 不干净退出为 CI 挂起风险 → **WARN W-5**。根因未排查（只查不改）。

## 7. 判定

**FAIL**（1 项 CRITICAL：C-1 凭据写入死按钮；修复为单处理器接线，改动面极小，修复后仅需复扫 C-1 关联文件并重跑本 Gate 的 GR-05 §4.6 项）

- 通过项：编译/测试门控（脚本+本闸复核）、后端 GC 全项、product-rules 全项、方法 73/73/73 对齐、字段级 DTO 对齐、事件/错误码/取消语义对齐、真实服务 13 项联测、ER-04 文案。
- CRITICAL 违规：1（C-1）
- WARN：5（W-1~W-5，其中 W-2/W-4 为备案确认类）
- INFO：3

---

## 8. 复核节（C-1 修复后复扫，2026-12-11）

**复核人**：交付复核员（只查不改）。
**复核范围**：仅修复面——RemoteManagerControl 与关联 ViewModel 的 `git.credentialSet` Action 接线（对应 CRITICAL C-1），及改动文件的 CRITICAL 规则项（引擎 ER-04/GR 系 ⊕ GC 系 ⊕ 产品纪律）。范围外（W-1~W-5、I-1~I-3、O-1~O-3）沿用本报告首轮结论，不重判。
**口径声明（GR-01 /fix 范围）**：本复核只覆盖本次改动文件，**未重跑全量扫描**；客户端编译为流水线脚本重跑结果 `dotnet build clients/windows/src/DevToolbox.App/DevToolbox.App.csproj -c Release` exitCode=0，原样采信（GR-02），本复核未重跑。
**改动文件**：`clients/windows/src/DevToolbox.App/Controls/RemoteManagerControl.xaml.cs`（修复声明 1 个文件；`clients/` 整体 untracked、无 git diff 基线，经全文实读确认内容与声明一致：唯一实质改动为 `OnCredentialSetClick`，其余 12 个处理器与首轮 FAIL 报告描述状态一致；XAML 本轮未改动，`RemoteManagerControl.xaml:104` 按钮绑定与首轮 C-1 引证同行为空处理器状态）。

### 8.1 修复摘要（与修复代理申报逐条比对确认）

`OnCredentialSetClick`（`RemoteManagerControl.xaml.cs:76-92`）：① 一次性读取 `TokenBox.Password` 到局部变量（:78；字段 x:Name 见 `RemoteManagerControl.xaml:103`）；② 空值守卫——置 `VM.ErrorText` 用户文案后直接返回，不发 RPC（:79-83）；③ `await VM.CredentialSetAsync(token)`（:86）；④ finally 成败都清空密码框、原文不回显（:88-91）。

### 8.2 逐项复核结果

| # | 复核项 | 结果 | 证据（本复核实读/实跑） |
|---|--------|------|------------------------|
| R-01 | C-1 接线验证：按钮→处理器→VM→Op→服务端全链路 | **PASS** | `RemoteManagerControl.xaml:103-104`（PasswordBox x:Name=TokenBox；「写入 helper」Click=OnCredentialSetClick）→ `RemoteManagerControl.xaml.cs:76-92` → `RemoteManagerViewModel.cs:219-230`（`InvokeAsync(Op.GitCredentialSet, new { host=CredHost, username=CredUsername, token, confirm=true })`）→ `Operations.cs:84`（`GitCredentialSet = "git.credentialSet"`，:123 在 Op.All 清单）→ `internal/ipc/handlers.go:80`（`"git.credentialSet": svc.handleGitCredentialSet`）→ `internal/ipc/methods_git.go:440-463`（同名字段 decode、confirm 门禁、token 处理即清零、result=null）。全文件 13 个处理器均有真方法体，无遗留空处理器 |
| R-02 | GR-05：Action ↔ 契约方法 | **PASS** | 载荷 host/username/token/confirm:true 与 D3 `api-client-framework.md:350` 行 `git.credentialSet｜host*、username*、token*、confirm*｜null` 逐字段同名等值，result=null 处理一致；D4 §9（`client-framework.md:134`）Action「写入凭据」(credentialSet) 现有真实 UI 绑定；D4 等价要点（:135「原文不进状态、不进日志、不回显」）合规 |
| R-03 | GR-05：反馈文案 ↔ 错误形态 | **PASS（带观察 G-1）** | 成功：服务端 result=null → `InfoMessage="凭据已写入 helper"`（`RemoteManagerViewModel.cs:228`）→ Success InfoBar（xaml:13）；失败：RpcException → `ErrorTexts.Friendly`（`PageViewModelBase.cs:36-43`）→ Error InfoBar（xaml:12）。该方法服务端错误形态=CONFIRMATION_REQUIRED（`methods_git.go:451`，客户端恒 confirm:true，此路径不可达）＋GIT_CREDENTIAL_REJECTED×3（`credential.go:108/111/120`）＋GIT_CREDENTIAL_HELPER_UNAVAILABLE（`credential.go:114`）；`ErrorTexts.Friendly`（`PageViewModelBase.cs:57-78`）无后两族映射 → 回落 raw 英文码直显——旧基线 `git grep GIT_CREDENTIAL_REJECTED 0c93e6e -- frontend/src/` 0 命中，属等价沿承非回归；修复的空值守卫精确拦截最高频 raw 直显路径（服务端校验 `token == ""` 于 `credential.go:110-111` 实读确认，空 token 必触发该码） |
| R-04 | ER-04 文案自然性（改动文件新增文案） | **PASS** | 守卫文案「还没有粘贴访问令牌。先在上方粘贴令牌，再点「写入 helper」。」（`RemoteManagerControl.xaml.cs:81`）：用户视角、说清状态与下一步，无 emoji/感叹号堆叠/空洞夸赞/系统腔；成功文案沿用既有「凭据已写入 helper」 |
| R-05 | 产品纪律 3（token 一次性通道、即时清理、不回显） | **PASS** | token 仅存在于处理器局部变量与 RPC 帧（:78/:86），不进任何 VM 状态；PasswordBox finally 成败均清空（:88-91）；错误反馈文案为固定句（ErrorTexts/InfoMessage 静态串）＋服务端错误消息全为静态串（`credential.go:108/111/114/120`、`methods_git.go:451` 实读），无 token 回显路径；服务端清零确认（`methods_git.go:455-458`） |
| R-06 | 产品纪律 4（业务逻辑唯一来源为 Go 服务） | **PASS** | 客户端守卫为表现层预检（仅拦空值），服务端 GIT_CREDENTIAL_REJECTED 校验保持权威且未改（`credential.go:106-112` 实读）；处理器无业务规则复制 |
| R-07 | GC 系适用性 | **PASS（范围声明）** | 改动文件为 C# 客户端 UI 文件，GC-01~05/07~09 针对 Go 代码不适用；GC-06「输出不泄露凭据」精神核验：改动路径无日志/回显 token（处理器全文无日志调用） |
| R-08 | GR-02 编译 | **采信通过（未重跑）** | 流水线脚本重跑 `dotnet build .../DevToolbox.App.csproj -c Release` exitCode=0（ask 原样采信）；「333 条警告均为既存 MVVMTK0045、无一来自改动文件」为修复代理申报，本复核未独立验证 |
| R-09 | GR-03/GR-04 测试 | N/A | 无契约/接口改动（既有方法接线）、无测试代码改动；UI 处理器不在 Core xunit 覆盖范围（与本文件其余 12 个处理器口径一致，首轮 Gate 2 亦未要求） |
| R-10 | GR-06 对齐记录 | **PASS** | 本复核节即记录载体 |

### 8.3 复核新增发现（均为范围外观察，沿用原判，归所有者决策）

- **G-1（建议，不阻断）**：`GIT_CREDENTIAL_REJECTED`/`GIT_CREDENTIAL_HELPER_UNAVAILABLE` 失败路径用户仍见英文原始码（如 "GIT_CREDENTIAL_HELPER_UNAVAILABLE: no credential.helper is configured"）——与旧基线行为等价非回归；若要统一用户口吻可在 `ErrorTexts.Friendly` 增两行映射。另注意服务端 token 校验仅拒空串与换行（`credential.go:110-111`），纯空白 token 客户端（IsNullOrEmpty）与服务端（`== ""`）双双放行，属服务端既有行为非本修复引入。
- **G-2（功能缺口观察）**：嵌套 `RunExclusiveAsync` 互斥短路——`RemoteManagerViewModel.cs:229` 在互斥区内 `await RefreshCredentialsAsync()`，而 `PageViewModelBase.cs:23-26` 在 Busy==true 时直接 return → **写入成功后凭据清单不自动刷新**，需手动点「刷新清单」（xaml:97）。同型短路既有于 `CredentialLoginAsync`(:238)/`SubmitDialogAsync`(:149)/`RemoveAsync`(:168)/`UnmirrorAsync`(:187)/`CredentialRemoveAsync`(:261) 及 GitIdentityViewModel 对应方法；两文件本修复未改、首轮 Gate 2 未列 → 按 /fix 口径沿用原结论，列为所有者决策项。
- **G-3**：`GitIdentityViewModel.CredentialSetAsync`（:808）仍 0 调用者（全仓 grep 实测：仅定义与 `RemoteManagerControl.xaml.cs:86` 新调用），与 RemoteManagerViewModel 版本构成重复死代码；与 D4 §9 归属一致（凭据入口只在 RemoteManager 内嵌区），删除/复用归所有者。
- **G-4（备案类）**：D4 §9:134 声明 credentialSet 为「ContentDialog: PasswordBox → 主按钮『写入』→成功即清空」流程；实现为卡片内联 PasswordBox＋「写入 helper」按钮（xaml:99-105）且加严为「成败均清空」（加严方向符合产品纪律 3，不清盘更安全）。形态偏差的 XAML 与首轮 FAIL 轮一致（本修复未触 XAML），且首轮 C-1 修复处方即指明接线该内联 TokenBox——建议所有者按 README 偏差格式补一条实现裁定备案。

### 8.4 复核最终判定

**C-1 修复确认有效**：接线全链路真实（R-01）、GR-05 双向对齐（R-02/R-03）、改动文件 ER-04/产品纪律 3/4/GC 适用项全过（R-04~R-07）、编译采信通过（R-08）；无新增 CRITICAL。

**Gate 2 复核判定：WARN**（无 CRITICAL，建议项待确认后交付）——按 workspace 索引 schema「无 warn 档，WARN 判定以 pass+note 承载」：`gates.gate2` → `status: pass`＋note；`modules.client-framework.validation` → `status: pass`＋note。

待用户确认项：首轮 W-1~W-5 ＋ 复核新增 G-1~G-4（均为范围外观察/备案类，不阻断）。首轮 PASS 项（方法 73/73/73 对齐、字段级 DTO 对齐、真实服务 13 项联测、ipc 32 测试+(-race)、客户端 Core 34/34、ER-04 首轮扫描）沿用原结论，未重跑。

### 8.5 G-1 补验（凭据错误码 Friendly 映射补齐复核，2026-12-11）

**复核人**：交付复核员（只查不改）。
**复核口径**：仅针对 G-1 映射补齐（GR-01 /fix 轻量口径：只覆盖本次改动文件 `PageViewModelBase.cs`）；客户端编译为流水线脚本重跑 `dotnet build DevToolbox.App.csproj -c Release` exitCode=0，原样采信（GR-02），本复核未重跑。范围外 W-1~W-5、G-2~G-4、O-1~O-3、I-1~I-3 维持前两轮判定。
**改动文件核实**：`clients/windows/src/DevToolbox.App/ViewModels/PageViewModelBase.cs`（clients/ 整体 untracked 无 diff 基线，全文实读比对）：`ErrorTexts.Friendly` 表内恰插入 2 条（:76-79，位于 GIT_DIR_INVALID :75 与 CONFIRMATION_REQUIRED :80 之间），既有 15 条内容与顺序未动、switch 守卫形态（`var s when s.Contains(..., StringComparison.Ordinal)`）未改、`ExtractBound` 未动。申报「未新增 CONFIRMATION_REQUIRED 映射」属实（既存条目因插入 4 行后移至 :80，内容未变）。
**裁定路径勘误采纳**：`ls` 实证 `internal/git/` 不存在；实际事实源为 `internal/gitidentity/credential.go`，裁定所给行号 :108/:111/:114/:120 与实读逐一吻合，按行号落实际文件核验。

#### 映射逐条核对（本复核实读，非转抄申报）

**M-1 `GIT_CREDENTIAL_REJECTED` → 「凭据没有被接受：请检查 host、用户名、令牌是否填写正确，然后重试」（:76-77）——PASS**

- 全仓位点普查（`grep -rn "GIT_CREDENTIAL_REJECTED" internal cmd`）：服务端共产出 **12 处**，全在 `internal/gitidentity/credential.go`——:23/:35/:38（host 空/含空格/非 http(s)/协议后为空）、:108（username 空白或含空格）、:111（token 空或含换行）、:120（`git credential approve` 被 helper 拒）、:172（erase 被拒）、:196/:208/:213（login 未完成/凭据不全/approve 被拒）。客户端触达主链路 `methods_git.go:440-463` credentialSet → `credential.go:101-124` CredentialStore。
- 语义一致性：结果句「凭据没有被接受」对全部 12 位点成立，不指认未发生的机制；下一步 host/用户名/令牌三查对应主链路真实校验维度（:23/:35/:38、:108、:111、:120）。login/erase 位点虽无用户输入 token，但文案为检查建议非机制断言，通用口径成立。
- data 形态核实（申报「三形态 data.code 相同」属实且覆盖全部位点）：`stableCode`=消息首 token（`protocol.go:165-174`）→ 全部位点 `error.data.code` 同为 `GIT_CREDENTIAL_REJECTED:`（含冒号，I-2 同源）；`toRPCError` 对普通 error 仅下发 code+message（`protocol.go:196`），`data.partial` 仅 `*PartialError` 才有（`protocol.go:192-195`），凭据错误均为 `errors.New` → Partial 恒 null；客户端侧 `RpcException.cs:12/18/29`（Code/Partial/DisplayText=`"{Code}: {Message}"`）与 `DevToolboxRpcClient.cs:483-493`（data.code 直取）实证客户端仅凭 Code/Message 可辨 → 无法以 data.code 分形态，通用文案为表内唯一合理选项，与裁定一致。

**M-2 `GIT_CREDENTIAL_HELPER_UNAVAILABLE` → 「本机还没有配置凭据 helper（git config credential.helper），请配置一个（如 Git for Windows 自带的 manager）再试」（:78-79）——PASS**

- 位点 2 处：`credential.go:114`（CredentialStore）与 `:188`（CredentialLogin），语义完全同一——`helperPresent`（:56-59）查 `credential.helper` 有效配置失败。
- 文案直陈真实原因（config 键名与实现 `cfgGetEffective("credential.helper")` 一致）＋具体下一步（manager 为 Git for Windows 自带 helper，事实正确），无编造其他原因。

**匹配安全性**：两新码互不为子串、与表中其余 15 项无子串关系（:60-82 全表实读），插入不引入顺序风险。
**覆盖面备注**：`cmd/dev-toolbox/git.go:433` 另有一处 CLI 同码直显（`git credential set` stdin 读取失败，`reportStr` 直出控制台），不经 IPC、不入客户端 Friendly 表——申报清单未列，不影响客户端映射正确性（备注，非缺陷）。
**ER-04 复核**：两条新文案逐条比对三类禁味（engine-rules ER-04）——无 emoji/装饰/感叹号堆叠、无空洞夸赞/同义反复、无系统腔；均为「结果＋下一步」用户视角；括注技术名词（git config credential.helper、manager）与表内既有风格一致（cf. :67 "gpg / ssh-keygen"）。PASS。
**改动文件其余 CRITICAL 规则项**：产品纪律 3（文案为静态串，无 token 材料无回显）PASS；产品纪律 4（映射为表现层翻译，服务端校验权威未动——`credential.go`/`methods_git.go` 非本次改动文件）PASS；GC 系为 Go 层规则对 C# 文件不适用；GR-03/04 无接口/测试改动 N/A。

#### 补验最终判定

**G-1 闭合**：两族凭据错误码失败路径不再回落 raw 英文码直显，映射与服务端错误码语义、data 形态逐条一致，ER-04 过，无新增 CRITICAL。**Gate 2 维持 WARN**（待确认项收敛为 W-1~W-5 + G-2~G-4，G-1 移除）；索引 `gates.gate2` / `modules.client-framework.validation` 维持 `pass`＋note 并已同步本次补验结果。

### 8.6 G-3/W-1 补验（用户裁定交付前双修，2026-12-11）

**复核人**：交付复核员（只查不改）。
**复核口径**：仅针对用户裁定的两处修复面（G-3 重复死代码删除、W-1 `git.saveScanRoot` UI 绑定）及本轮改动文件的 CRITICAL 规则项；范围外 W-2~W-5、G-2、G-4、O-1~O-3、I-1~I-3 维持前两轮判定不重判。客户端编译为流水线脚本重跑 `dotnet build clients/windows/src/DevToolbox.App/DevToolbox.App.csproj -c Release` exitCode=0，原样采信（GR-02），本复核未重跑全量构建；`dotnet test` 按裁定跳过（W-5 收尾挂起已知）；未重跑全量扫描（GR-01 /fix 口径）。
**改动文件核实**（`clients/` 整体 untracked 无 diff 基线，mtime＋全文实读）：本轮改动恰为申报的 3 个客户端文件——`GitIdentityViewModel.cs`（01:37）、`GitIdentityPage.xaml`（01:38）、`GitIdentityPage.xaml.cs`（01:38）；服务端 `internal/ipc/*`（mtime 2026-12-10 晚）与 `RemoteManagerControl.xaml.cs`（mtime 01:18＝上轮 C-1）本轮未触。

#### G-3 补验：GitIdentityViewModel.CredentialSetAsync 删除

| # | 复核项 | 结果 | 证据（本复核实读/实跑） |
|---|--------|------|------------------------|
| G3-1 | 删除确认 | **PASS** | `grep -n "CredentialSet" GitIdentityViewModel.cs` 0 命中（exit=1）——方法与 doc 注释已不存在；原区域现为 legacy 导入＋凭据刷新代码（:790-830 实读），无空档 |
| G3-2 | 全仓无悬挂引用 | **PASS** | 全仓 grep（不含 obj/bin/.git，全文件类型）`CredentialSetAsync` 仅 2 个代码文件：`RemoteManagerViewModel.cs:219`（保留定义）＋`RemoteManagerControl.xaml.cs:86`（唯一调用）；`workspace/INDEX.md`/本报告命中为状态索引与复核记录的描述性文字，非代码引用；全部 .xaml 中 `CredentialSet` 仅命中 `OnCredentialSetClick` 处理器名（`RemoteManagerControl.xaml:104`）；无反射字符串形态残留；编译过（x:Bind/生成命令无悬空引用）佐证 |
| G3-3 | `git.credentialSet` 唯一接线未受影响 | **PASS** | `RemoteManagerControl.xaml:104`（「写入 helper」按钮）→ `xaml.cs:76-92` → `RemoteManagerViewModel.cs:219-230`（:221 `Op.GitCredentialSet`，host/username/token/confirm:true）→ `Operations.cs:84`（常量=`"git.credentialSet"`，:123 在 Op.All）→ `handlers.go:80` → `methods_git.go` credentialSet。`Op.GitCredentialSet` 常量保留且恰有一个使用者（`RemoteManagerViewModel.cs:221`），删除不改变引用计数；该文件 mtime（01:18）证实本轮未改动 |

**G-3 闭合**。

#### W-1 补验：git.saveScanRoot UI 绑定

| # | 复核项 | 结果 | 证据（本复核实读/实跑） |
|---|--------|------|------------------------|
| W1-1 | 保存动作真实调用 | **PASS** | `GitIdentityViewModel.cs:703-719` `SaveScanRootAsync`（[RelayCommand]→`SaveScanRootCommand`）→ `Op.GitSaveScanRoot`（`Operations.cs:70`=`"git.saveScanRoot"`，:119 在 Op.All）→ `handlers.go:66` → `handleGitSaveScanRoot`（`methods_git.go:217-237`）；UI 接线 `GitIdentityPage.xaml:101`「保存扫描根」`Command={x:Bind VM.SaveScanRootCommand}` |
| W1-2 | 载荷与 D3 契约逐字段一致 | **PASS** | D3 `api-client-framework.md:338`：`root*、depth*、confirm*` → `Settings{scanRoot,scanDepth}`；客户端载荷恰为 `{root=ScanRoot, depth=ScanDepth, confirm=true}`（VM:706-710），无多无缺；结果模型 `GitBootstrapSettings`（`GitModels.cs:102-109`，JsonPropertyName scanRoot/scanDepth）与服务端 `store.Settings`（`store.go:57-60` json tag 同名）逐字段等值 |
| W1-3 | confirm 语义 | **PASS** | 客户端恒 `confirm=true`（必传）；服务端 `methods_git.go:226-227` `if !p.Confirm → codeConfirmationRequired`。申报引 :228，实读门禁在 :226-227（同一门禁，申报行号偏差 1-2 行，不影响结论） |
| W1-4 | GR-05 对齐 | **PASS** | D4 §7.6（`client-framework.md:116`）「扫描根保存（git.saveScanRoot confirm）」现有真实 UI 绑定；D4 Action→API 清单（:119）含 saveScanRoot；保存链方法名/字段/错误形态三方一致 |
| W1-5 | ER-04 文案 | **PASS** | `InfoMessage=「扫描根已保存，下次打开继续按这个范围扫描」`（VM:717）——说结果＋重启含义、无 emoji/感叹号/系统腔；辅注「保存后重启仍会从上次的范围继续。」（xaml:102）；按钮「扫描/保存扫描根/收编为档案/开始体检」均为动作文字；改动文件禁味 grep 仅命中代码注释内「→」箭头（非用户文案），用户可见文案 0 命中 |
| W1-6 | 持久化闭环（重启带回） | **PASS** | 服务端 `SaveScanSettings`（`scan.go:228-232`：depth 1-12 校验，越界 `GIT_SCAN_ROOT_INVALID`:230）→ `store.Save`；bootstrap 返回 `store.Settings`（`methods_git.go:25`）；VM bootstrap 回填（ScanRoot 非空/ScanDepth>0 才覆盖）→ 重启延续成立 |
| W1-7 | 客户端越界预防 | **PASS** | NumberBox `Minimum=1 Maximum=12`（xaml:95）与 `store.go:24` `maxScanDepth=12` 一致，客户端预防服务端 `GIT_SCAN_ROOT_INVALID` |
| W1-8 | 归一化回写 | **PASS** | `saved.ScanRoot/ScanDepth` → `ScanRoot/ScanDepth`（VM:713-716），与服务端 `TrimSpace` 归一（`scan.go:231`）对齐；失败经 `RunExclusiveAsync`→`ErrorTexts` 既有通道 |

**W-1 闭合**。

**支撑事实复核（修复申报的范围裁定）**：5 个 stripped 页签仍在（xaml:79 页签 2/3/4/5、:195 页签 7），§7.6 页签在原位次恢复（:81-192）；`grep -rn stripped workspace/02-detailed` 0 命中（exit=1）——D1/D4 无该裁剪的决策记录属实；`git show 0c93e6e:frontend/src/GitIdentity.vue | grep saveScanRoot` 0 命中（exit=1）——旧 Vue 基线从未调用 saveScanRoot 属实，实现以 D4 §7.6＋D3 :338 为准成立。

#### 改动文件 CRITICAL 规则项（3 个文件）

| 规则 | 结果 | 说明 |
|------|------|------|
| GR-02 编译 | 采信通过（未重跑） | 脚本重跑 exitCode=0；本轮 x:Bind 新绑定面（ScanRows/DoctorHookText/WhenHas*/SaveScanRootCommand/AuditAuthors/DoctorFindings）由该编译期校验覆盖 |
| GR-03/04 | N/A | 服务端接口无改动（git.saveScanRoot 为继承方法且服务端本轮未触，mtime 佐证）；无测试代码改动 |
| GR-05 | PASS | W1-2/W1-4 |
| GR-06 | PASS | 本节即记录 |
| ER-04 | PASS | W1-5 |
| GC-01~09 | N/A | 服务端本轮未改（mtime 佐证）；改动为 C#/XAML 客户端文件 |
| 产品纪律 3 | PASS | 本轮改动路径无 token 材料（saveScanRoot 载荷仅 root/depth/confirm）；删除死代码使重复的凭据写入面收敛为唯一通道（RemoteManager），缩小 token 通道面 |
| 产品纪律 4 | PASS | `SaveScanRootAsync` 纯编排（RPC＋状态回写）；depth 1-12 校验服务端权威（`scan.go:229-230`），客户端 NumberBox 1-12 为表现层预防，无业务规则复制 |
| 产品纪律 7 | PASS | 扫描只读透传（git.scanRepos 未改）；saveScanRoot 为明确用户点击的设置持久化（非扫描中执行脚本）；收编写入（importScanFindings）为逐行明确点击触发 |

#### 复核新增发现

- **G-5（备案类，不阻断）**：恢复的 §7.6 页签中收编流形态与 D4 §7.6 声明有偏差——D4 :116 声明「发现列表勾选→"导入所选"（git.importScanFindings dryRun→confirm）」两步流；实现为逐行「收编为档案」（仅 manual 行可见，`ScanRow.AdoptVis` VM:1008-1011）直达 confirm（VM:721-737，`dryRun=false＋confirm=true`），无勾选汇总与 dryRun 预览步。API 层合规（D3 :339 `dryRun` 为可选参、CONFIRMATION_REQUIRED 仅在非 dryRun），属交互形态偏差；与 5 个 stripped 页签一并列入跟进清单，由所有者裁定备案（沿 README 偏差格式）或补两步流。

#### 补验最终判定

**G-3、W-1 均确认闭合，无新增 CRITICAL**。Gate 2 维持 **WARN**——待确认项收敛为 W-2~W-5 ＋ G-2 ＋ G-4 ＋ G-5（含 5 个 stripped 页签的范围裁定：恢复或正式重划 F1 等价声明范围）；W-1、G-3 移除出待确认项。用户裁定「交付前修 G-3 与 W-1」已兑现并复核确认。首轮 PASS 项（方法 73/73/73 对齐、字段级 DTO 对齐、真实沙箱服务 13 项联测、ipc 32 测试+(-race)、客户端 Core 34/34、ER-04 首轮扫描）沿用原结论，未重跑。索引 `gates.gate2` / `modules.client-framework.validation` 维持 `pass`＋note 并已同步本轮补验结果。

### 8.7 五页签补验（修复代理补齐 5 个 stripped 页签 + G-5 两步收编流后复扫，2026-12-11）

**复核人**：交付复核员（只查不改）。
**复核口径**：GR-01 /fix 轻量口径——只覆盖本轮改动文件与其直接对端（D4 §7.2~§7.7 声明、D3 git 域契约行、Go handler 只读核对不改动）；范围外（W-2~W-5、G-2 其余实例、G-4、O-1~O-3、I-1~I-3）维持前轮判定。客户端编译为流水线脚本重跑 `dotnet build clients/windows/src/DevToolbox.App/DevToolbox.App.csproj -c Release` exitCode=0（dotnet_exit=0），原样采信（GR-02），本复核未重跑全量构建；`dotnet test` 按裁定跳过（W-5 收尾挂起已知）。
**改动文件核实**（`clients/` 整体 untracked 无 diff 基线，mtime＋全文实读）：本轮改动恰为申报的 4 个客户端文件——`Views/GitIdentityPage.xaml`（01:59:20）、`Views/GitIdentityPage.xaml.cs`（01:59:34）、`ViewModels/GitIdentityViewModel.cs`（01:59:29）、`DevToolbox.Client.Core/Models/GitModels.cs`（01:58:53）；服务端 `internal/ipc/*`（mtime 2026-12-10 晚）本轮未触，与申报「仅 4 个客户端文件」一致。

#### 8.7.1 复核 1：真实实现（无空处理器、无 stripped 占位）

| # | 检查项 | 结果 | 证据（本复核实读/实跑） |
|---|--------|------|------------------------|
| T-0 | 9 个 TabViewItem 全在、5 个页签按 D4 §7.2-§7.5/§7.7 原位次恢复 | **PASS** | `GitIdentityPage.xaml` 实读：档案(:31)/全局默认(:81)/写入仓库(:125)/查询生效身份(:174)/目录规则(:204)/扫描与体检(:264)/迁移(:384,x:Name=MigrateTab)/远程与凭据(:427)/密钥(:432)；无占位文本、无空内容页签 |
| T-1 | 全部新接线处理器有真方法体 | **PASS** | code-behind 147 行全文实读：OnMainTabChanged(:102-108)、OnScanSelectionChanged(:111-117)、OnImportSelectedClick(:120-132)、OnClearScopeLocal/Global(:134-136)、OnClearIdentityClick(:139-140) 均 await/赋值真实逻辑；XAML 引用核对 10 个 Click/SelectionChanged 处理器逐一有定义（:27/:88/:117/:182/:239/:251/:252/:257/:299/:304） |
| T-2 | VM 全部 RelayCommand 有真方法体且真实发 RPC | **PASS** | `GitIdentityViewModel.cs` 实读：PreviewGlobal(:443-456)/ConfirmGlobal(:464-490)/PreviewRepo(:686-698)/ConfirmRepo(:701-731)/ResetRepo(:733-739)/Lookup(:586-596)/Bind(:510-518)/Unbind(:521-553)/ClearIdentity(:556-575)/AdoptSelected(:756-811)/ScanCore(:747-750)/PreviewLegacy(:870-874)/ImportLegacy(:879-912)——每个都有 `_rpc.InvokeAsync` 真调用，无空壳 |
| T-3 | 残留死代码清零 | **PASS** | `grep -rn "AdoptAsync\|ToVis\|OnAdoptClick\|AdoptVis"` 于三文件 0 命中（exit=1）；全 App 源（不含 obj/bin）`OnAdoptClick|AdoptVis` 0 命中；XAML 内 `{x:Bind ...(...)}` 函数绑定 0 命中（规避 XamlCompiler codegen NRE，沿 README 纪律） |

#### 8.7.2 复核 2：契约对齐（GR-05：Action ↔ D4 ↔ D3 ↔ Go handler ↔ 载荷逐字段）

方法集核查：本轮 5 页签触达 12 个方法——applyProfile/effectiveIdentity/bindProfile/unbindProfile/clearIdentity/importScanFindings/legacyPreview/legacyImport（本轮新接线）+ scanRepos/auditRepo/gitDoctor/saveScanRoot（沿承）——逐一在 `handlers.go:55-89` 注册（实读）且在 `Operations.cs` Op.All 内；本复核以正则实数 Op.All 引用 **73 个**（python 计数脚本输出 `count: 73`），无臆造方法。

| 页签 | Action→D4 | D3 契约行 | 客户端载荷（实读） | Go handler（实读） | confirm 语义 | 结果 |
|------|-----------|-----------|--------------------|--------------------|--------------|------|
| 2 全局默认 | applyProfile scope=global（D4 :112） | D3 :332 `id*、scope:"global"\|"local"*、repos[]、dryRun、confirm` | 预览 `{id,scope="global",repos=[],dryRun=true}`（VM:446-452）；应用同构+`dryRun=false,confirm=true`（VM:477-484） | `methods_git.go:86-127`（dryRun 免 confirm :98-111；confirm 门禁 :113-115；global 返回 `{scope:"global",changes}` :106/:121） | 预览→VM 内 ContentDialog 二次确认→confirm:true；「确认更换」无预览置灰（xaml:116 IsEnabled=HasGlobalPreview） | **PASS** |
| 3 写入仓库 | applyProfile scope=local repos[]（D4 :113） | 同上 | 预览 `{id,scope="local",repos,dryRun=true}`（VM:690-696）；应用 `dryRun=false,confirm=true`（VM:714-721）；`scope="repos"` 残留 grep 0 命中（exit=1）——**契约值对齐修复属实** | 非 global 走 ApplyToRepos（:111/:126）→ `[]ApplyTargetResult{target,status,changes,error}`（apply.go:223-228）与 C# `GitApplyTargetResult` json tag 逐一同名（GitModels.cs:185-207） | CanConfirmRepo 门禁：有预览∧未应用∧无 failed∧!Busy（VM:659）；VM 确认对话框（:704-711）；部分失败摘要如实（:725-728） | **PASS** |
| 4 查询生效身份 | effectiveIdentity prompt=true（D4 :114） | D3 :333 `path*、prompt: bool` 只读 | `{path=QueryPath.Trim(), prompt=true}`（VM:589-593） | `methods_git.go:129-138` → ResolveEffective 只读（effective.go:152） | 只读无确认流，符合 D4 | **PASS** |
| 5 目录规则 | bindProfile/unbindProfile/clearIdentity confirm（D4 :115） | D3 :334/:335/:336 | bind `{id,dir,confirm=true}`（VM:513）；unbind `{id=ProfileId,dir,confirm=true}`（VM:536-541）；clear `{scope, path, confirm=true}`（VM:571，scope=local\|global 与 UnsetIdentity 的 cfgGet(scope) 用法一致 apply.go:258-282） | `methods_git.go:140-157/159-176/178-191`，confirm 门禁 :149-150/:167-168/:187-188；unbind 返回 `{profile,drift}` 与 `GitUnbindResult`/`GitSnippetDrift{id,drift,missing,unknown,keys}`（GitModels.cs:260-290）逐字段等值 | 三动作均为 VM 内二次确认→confirm:true；ClearIdentityAsync 重塑属实（原无确认直执行→现确认后执行，沿 RemoveProfileAsync 模式） | **PASS** |
| 7 迁移 | legacyPreview / legacyImport（D4 :117） | D3 :351/:352 `sourceDigest*、profileIds[]、confirmBackup、confirmImport*` | preview 无参（VM:873）；import `{sourceDigest, profileIds=[], confirmBackup, confirmImport=true}`（VM:900-906）；profileIds 空=全量导入（legacy.go:191-197 wanted 空 map→全部 preview.Profiles），D3 该参无 \* 可选，合法 | `methods_git.go:483-498`；LegacyImport（legacy.go:155-215） | **PASS（带新发现 L-1，见 8.7.5）** |
| 6 收编流 | importScanFindings dryRun→confirm（D4 :116） | D3 :339 `root*、depth*、paths[]、dryRun、confirm` | 两步：`{root, depth, paths, dryRun=true}`（VM:767-773）→确认→`{root, depth, paths, dryRun=false, confirm=true}`（VM:796-803）；root=Scan.Root 非空（扫描区仅在 WhenHasScan 可见） | `methods_git.go:239-261`（非 dryRun confirm 门禁 :250-251；root 必填 :257-259）；dryRun 返回真实 `[]Profile`（scan.go:239-281，dryRun 提前 return :272-274）——与 VM 预览类型 `List<GitProfile>` 同构 | 预览为空→InfoMessage 不弹窗（VM:779-782）；非空→ContentDialog 列 name \<email\>（:784-789）→confirm 实跑 | **PASS** |

#### 8.7.3 复核 3：G-5 两步收编流与 D4 :116 一致性

**闭合（按实现落地，无需备案）**：① `ScanRowsList SelectionMode="Multiple"`（xaml:303）＋「导入所选」（xaml:298-299，初始 IsEnabled=False，OnScanSelectionChanged 按勾选数驱动 xaml.cs:111-117）——「发现列表勾选→导入所选」形态与 D4 :116 一致；② dryRun 预览→ContentDialog→confirm 两步齐全（8.7.2 末行），无两不靠；③ 互斥纪律修复属实——`ScanAsync`＝RunExclusiveAsync(ScanCoreAsync)（VM:743-744），导入后刷新用裸方法 `LoadProfilesAsync`+`ScanCoreAsync`（VM:808-809），不再嵌套 `RunExclusiveAsync`（G-2 型短路在该方法内已消除；RemoteManagerViewModel 等其余 G-2 实例范围外维持原判）；④ 逐行「收编为档案」按钮与 `AdoptAsync`、`ScanRow.AdoptVis` 已删除且零残留（T-3）——G-5 由「备案类偏差」转为「已按 D4 :116 实现」，移出待确认项。

#### 8.7.4 复核 4：ER-04 ／ 改动文件 CRITICAL 规则项 ／ 凭据与路径输入

| 规则 | 结果 | 证据 |
|------|------|------|
| ER-04 文案 | **PASS** | 4 个改动文件禁味 grep（操作成功/请稍候/太棒/emoji/感叹号堆叠）0 命中（exit=1），`！` 计数 0；新文案逐一实读均为「结果＋下一步」用户视角（如「探测是只读的，不会改动旧文件。」xaml:390、「这台机器上没有发现 gitid 旧档案，不需要迁移。」xaml:395、「所选仓库没有新的身份可收编：…」VM:781）；主按钮全为动作文字（确认更换/应用改动/绑定/清除/确认导入/收编），DialogService 主按钮=动作文字非「确定」（DialogService.cs:18-29） |
| 产品纪律 3（凭据/路径不落盘不回显） | **PASS** | 本页无 token 输入面（credentialSet 已于上轮收敛到 RemoteManager 唯一通道）；路径类输入（QueryPath/ClearPath/ScanRoot/NewRuleDir/RepoPathsText）仅存在于 VM UI 状态与 RPC 请求帧，无客户端日志调用；服务端 IPC 日志仅生命周期摘要（首轮 §2 GC-06 证据，服务端本轮未改，mtime 佐证）；error 反馈走 ErrorTexts/服务端静态串，无输入回显路径 |
| 产品纪律 8（迁移：来源/预览/备份/幂等记录） | **PASS（default 路径）** | 来源=sourcePath+sourceDigest 显示（xaml:399-401）；预览=逐行档案清单+计数（xaml:402-412）；备份=服务端无条件备份+backupPath 回显（legacy.go:180-195）；幂等记录=同 digest 重复导入返回原记录（legacy.go:173-176）＋LegacyRecordText 展示（VM:282-291，与旧基线 GitIdentity.vue:370 文案一致）；旧文件全程只读（PreviewLegacy 仅 os.ReadFile；Import 仅备份+写新 store，不写来源） |
| 产品纪律 4（业务逻辑唯一来源 Go） | **PASS** | 5 页签客户端均为编排＋呈现派生（Vis/Text 助手）；全量覆盖、受管键清理、drift、摘要校验全部服务端权威（apply.go/legacy.go 本轮未改） |
| GR-02 编译 | **采信通过（未重跑）** | 脚本重跑 exitCode=0（ask 原样采信）；新增 x:Bind 全为属性绑定无函数绑定（T-3） |
| GR-03/04 | N/A | 无接口/契约改动（12 方法均为继承集合内）、无测试代码改动 |
| GR-05/06 | **PASS** | 8.7.2 全表＋本节即记录 |
| GC-01~09 | N/A | 服务端本轮未改（mtime 2026-12-10 佐证）；改动为 C#/XAML 客户端文件 |

#### 8.7.5 复核 5：迁移页签三要点 ＋ 新发现

**三要点核对**：① **预览在导入前**——进入页签自动只读探测（xaml.cs:102-108，`MigrateTab.IsSelected && VM.Legacy is null` 守卫防重复）＋「重新探测」手动重跑（xaml:391）；导入前必须先有预览数据（ImportLegacy 以 `Legacy` 快照为源，snapshot?.SourceDigest 为 null 直接 return，VM:882-886）——PASS。② **旧数据只读**——8.7.4 纪律 8 行证据——PASS。③ **导入需显式确认**——「确认导入」→VM ContentDialog（默认主按钮）→`confirmImport:true`＋服务端门禁 legacy.go:157——PASS；确认文案随备份开关如实切换（关备份时明示「将不备份直接导入，导入后无法从本产品回滚。」VM:889）。

- **L-1（新发现，WARN 级，不阻断）：「导入前先备份」关闭分支是死路**——客户端关开关后发 `confirmBackup=false`（VM:904），而服务端 `if !confirmBackup || !confirmImport → GIT_LEGACY_CONFIRMATION_REQUIRED`（legacy.go:157-158，继承语义与旧桥 desktop.go:640-648 逐字段同构、本轮未改）且备份为无条件执行（legacy.go:180-195，无免备份路径）——关开关的导入**必失败**，UI 承诺「不备份直接导入」不可兑现；用户实见 CONFIRMATION_REQUIRED 友好映射「这个操作需要确认后才能执行」（PageViewModelBase.cs:80），语义 confusing（用户已确认）。对照基线：旧 Vue 无开关、恒 `confirmBackup:true`（git show 0c93e6e:frontend/src/GitIdentity.vue:181），CLI 同（cmd/dev-toolbox/git.go:476）——非回归，是 D4 :117「ToggleSwitch 默认开」声明与继承服务端门禁的**设计层冲突**，修复代理回报项①只备案了开关位置偏差、未覆盖此语义死路。附：关开关时对话框标题仍为「备份并导入 gitid 档案？」（VM:891），与 detail 文案自相矛盾。建议（归所有者裁定，修复面极小）：(a) 移除开关恒备份（对齐旧基线与纪律 8「迁移必须备份」，D4 补备案）——推荐；或 (b) 开关改只读展示＋文案说明备份为必须。不建议改服务端放行 confirmBackup=false（将违反纪律 8 且破坏继承等价）。
- **L-2（申报勘误，不阻断）**：code-behind 无 XAML 引用的孤儿处理器实为 **4 个**非申报的 2 个——`OnBrowseRepoClick`(:78-79)、`OnBrowseRuleClick`(:90-91) 亦无引用（对应按钮已直连 Command，xaml:134/:216），连同申报的 OnBrowseScanRootClick(:142-143)/OnBrowseAuditClick(:145-146)；编译无害，是否清理归所有者。
- **L-3（观察，不阻断）**：全局页「确认更换」以 `HasGlobalPreview`（非 null）置灰而非 `HasGlobalChanges`（Count>0）——预览为空（已一致）时按钮仍可点，服务端幂等无害，仅提示语义小瑕疵（VM:458 vs :172）。
- **L-4（范围外观察，沿前轮 G-3 同类，归所有者）**：`GitIdentityViewModel` 仍保留无 UI 绑定的凭据/镜像方法（CredentialLoginAsync:928/CredentialRemoveAsync:935/MirrorSetAsync:970/MirrorUnsetAsync:983/RefreshCredentialsAsync:917＋CredHost/CredUsername 状态:116-120；grep GitIdentityPage.xaml 0 引用——页签 8 委托 RemoteManagerControl）；本轮改动未触及该方法区，按 /fix 口径沿用原判，列为所有者决策项。
- **回报项①核实**：开关在导入区、确认对话框为纯文案（DialogService 仅字符串内容）属实（xaml:413-417、VM:887-893）；语义等价（备份选择＋两步确认）成立，归备案类，**但其上 L-1 须先行裁定**（开关若按建议移除，本备案自然消解）。

#### 8.7.6 五页签补验最终判定

**5 个页签全部为真实实现、契约对齐（GR-05 逐字段）、G-5 两步收编流闭合、迁移页签三要点过、ER-04 与产品纪律过；无新增 CRITICAL；新发现 1 项 WARN（L-1 confirmBackup 开关死路，修复面极小）＋3 项观察（L-2~L-4）**。

**Gate 2 维持 WARN**——待确认项收敛为：W-2~W-5（首轮）＋ G-2 其余实例 ＋ G-4 ＋ **L-1（建议交付前裁定修复或备案）** ＋ 回报项①②③ ＋ L-2~L-4；**G-5 与「5 个 stripped 页签范围裁定」移除出待确认项**（已按 D4 恢复并复核确认，迁移页签即 Gate 1 用户裁定的补齐项，至此兑现）。首轮 PASS 项（方法 73/73/73 对齐、字段级 DTO 对齐、真实沙箱服务 13 项联测、ipc 32 测试+(-race)、客户端 Core 34/34、ER-04 首轮扫描）沿用原结论，未重跑。编译采信脚本重跑 exitCode=0；dotnet test 按裁定跳过（W-5 已知）。索引 `gates.gate2` / `modules.client-framework.validation` 维持 `pass`＋note 并已同步本节结果。

### 8.8 L-1 补验（迁移备份开关死路——按建议 (a) 微修后复扫，2026-12-11）

**复核人**：交付复核员（只查不改）。
**复核口径**：GR-01 /fix 轻量口径——仅针对 L-1 修复面五项（confirmBackup=false 发送路径消除、对话框标题/正文语义一致、开关及字段/绑定零残留、D4 偏差备案、改动文件 CRITICAL 规则项与 ER-04）；范围外（W-2~W-5、G-2 其余实例、G-4、O-1~O-3、I-1~I-3、L-2~L-4）维持前轮判定不重判。客户端编译为流水线脚本重跑 `dotnet build clients/windows/src/DevToolbox.App/DevToolbox.App.csproj -c Release` exitCode=0（dotnet_exit=0），原样采信（GR-02），本复核未重跑构建；`dotnet test` 按裁定跳过（W-5 收尾挂起已知）；未重跑全量扫描。
**改动文件核实**（mtime＋全文实读/grep）：本轮改动恰为申报的 3 个文件——`ViewModels/GitIdentityViewModel.cs`（02:09:16）、`Views/GitIdentityPage.xaml`（02:09:19）、`workspace/02-detailed/interaction/local-developer/client-framework/client-framework.md`（02:09:44）；服务端全部未触（legacy.go mtime 2026-10-28、userstate.go 2026-11-23、methods_git.go/methods_runtime.go/methods_settings.go mtime 2026-12-10 晚），与申报一致。

#### L-1 修复面五项复核

| # | 复核项 | 结果 | 证据（本复核实读/实跑） |
|---|--------|------|------------------------|
| LB-1 | confirmBackup=false 发送路径消除 | **PASS（口径精确化）** | ① 字面量形态全客户端源 0 命中（`grep -rn "confirmBackup[^t]*false\|ConfirmBackup[^t]*false" clients/windows/src --include="*.cs"`，exit=1）；② 修复面唯一化：`ImportLegacyAsync` 现恒发 `confirmBackup = true`（GitIdentityViewModel.cs:905），原 `confirmBackup = LegacyBackupBeforeImport` 已不存在——`grep -rn LegacyBackupBeforeImport clients/windows/src --include="*.cs" --include="*.xaml"` 在 GitIdentity 两文件 0 命中；③ **口径注记**：全客户端源的可变 confirmBackup 发送路径并非 0 处，余 2 处均为范围外——RuntimeSettingsViewModel.cs:449（同型死开关，见范围外-1）与 SettingsViewModel.cs:288（非死开关，见范围外-2）；L-1 修复面（GitIdentity 迁移页签）发送路径已唯一化为恒 true |
| LB-2 | 对话框标题/正文语义一致（ER-04） | **PASS** | 标题「备份并导入 gitid 档案？」（VM:892）与正文「会先把旧档案备份到本机 {snapshot.BackupDirectory ?? 默认备份目录}，再导入。备份是必须步骤，无法跳过。旧配置保持只读，不会被改动。」（VM:889-890）语义一致：标题承诺备份＋导入，正文如实说明备份先行/必须/不可跳过/旧档只读；8.7.5 所指矛盾文案（关备份时「将不备份直接导入…」）随分支一起消除，不再存在任何分支文案；`BackupDirectory` 字段存在（GitModels.cs:515-516，json backupDirectory）；改动文件禁味 grep（操作成功/请稍候/太棒/emoji/`！`）0 命中（exit=1），文案为「结果＋下一步」用户视角 |
| LB-3 | 开关及字段/绑定零残留 | **PASS** | GitIdentityPage.xaml 迁移页签（:384-421）无 ToggleSwitch——文件内仅剩 :330 `AuditStrict`（扫描体检域，无关）；「确认导入」保留（:413-414，HorizontalAlignment=Left）；`grep -n "ToggleSwitch\|LegacyBackup\|备份"` 该文件仅命中 :330（AuditStrict）、:383（注释）、:403（预览区「备份目录」信息展示，服务端 backupDirectory 直出，非开关）；GitIdentityViewModel 中字段/生成属性/doc 引用 0 命中；源码 `LegacyBackupBeforeImport` 唯一残留在 RuntimeSettingsPage/ViewModel（范围外页签）与 obj/ 生成物（历史编译快照，构建再生，非源码） |
| LB-4 | D4 偏差备案 | **PASS（带格式注记）** | `client-framework.md:118` 备案位于 §7 第 7 条（:117，原 ToggleSwitch 声明处）之后，三要素齐备且引证吻合：裁定（备份必须项/客户端恒发 confirmBackup:true/页签不提供关闭开关/对话框明示目的地与不可跳过）、依据（服务端继承门禁 legacy.go:156-158——本复核实读吻合：`if !confirmBackup \|\| !confirmImport → GIT_LEGACY_CONFIRMATION_REQUIRED`，:157；产品纪律 8）、等价性（沿承旧基线导入即带备份——本复核 `git show 0c93e6e:frontend/src/GitIdentity.vue` 实证 :181 恒 `confirmBackup: true`）。格式注记：备案实际为 §7 内联 bullet（裁定/依据结构沿 §2 裁定记录精神，非 §2 表格式本体）；且修复申报「README 偏差记录格式在磁盘上不存在」的前提**不成立**——`clients/windows/README.md:79` 实存「与设计文档的偏差记录（实现裁定，备审）」专节（7 条编号格式），修复代理仅检索了 workspace/；备案落位 D4 §7 与首轮 W-2 建议落位一致、实质内容完整，不阻断，是否在 README 偏差节同步归所有者。另 D4 头部「最后更新 2026-12-10」与 changelog（:219）未随备案更新（文档卫生小项） |
| LB-5 | 改动文件 CRITICAL 规则项 | **PASS** | GR-02 编译采信（脚本重跑 exitCode=0，未重跑）；GR-03/04 N/A（confirmBackup 本就在契约内、无接口/测试改动）；GR-05 载荷 `{sourceDigest, profileIds=[], confirmBackup=true, confirmImport=true}`（VM:901-907）与 D3 :353 `sourceDigest*、profileIds[]、confirmBackup、confirmImport*` 字段集一致（仅值恒化，服务端 methods_git.go:491-497 未触）；GR-06 本节即记录；ER-04 PASS（LB-2）；产品纪律 3（载荷无凭据材料）PASS；产品纪律 4（客户端纯编排，服务端门禁＋备份无条件执行权威未动，mtime 佐证）PASS；产品纪律 8（迁移备份必须、旧档只读、幂等记录沿承）PASS——修复后客户端行为与纪律 8 一致；GC-01~09 N/A（改动为 C#/XAML/workspace 文档，服务端未触） |

#### 范围外发现（如实回报，维持范围外，归所有者）

- **范围外-1（修复代理已如实申报，本复核独立实证）**：RuntimeSettingsPage DevSwitch 迁移区同型死开关——`RuntimeSettingsPage.xaml:246` ToggleSwitch「导入前先备份」→ `RuntimeSettingsViewModel.cs:424/:449` → `methods_runtime.go:65-69/:74` 透传 → `userstate.go:265` `if !options.ConfirmBackup \|\| !options.ConfirmImport` 必拒。与 L-1 同型（关开关导入必失败），属另一页签既有缺陷；建议列入跟进清单，修复模式可直接复用本次 L-1 三步（撤开关/恒 true/文案对齐＋D4 §5 偏差备案）。
- **范围外-2（本复核 grep 新发现，前轮未列）**：SettingsViewModel 快照导入的休眠备份字段——`SettingsViewModel.cs:37` `_backupBeforeImport`（默认 true）在 :288 作为 confirmBackup 发送值，但全 Views/ 无任何 XAML 绑定（grep 实证：唯一命中为 RuntimeSettingsPage 的另一字段），用户无法改变其值 → 非 L-1 同型死开关；服务端 `methods_settings.go:111-112` 仅门禁 confirm、:123 confirmBackup 仅回显 `"backedUp"`、备份无条件执行（`clientsettings/snapshot.go:111` backUpSnapshot）。相关 D4 §8 :161 声明的「导入前先备份」ToggleSwitch 在设置页实现中不存在——D4-实现形态偏差＋无 UI 暴露面的休眠字段；因恒 true 且服务端备份无条件，无行为缺陷。归所有者（清理字段或补 UI＋备案）。
- **文档卫生**：D4 头部「最后更新」与 changelog 未随 :118 备案更新（LB-4 已注记）。

#### 补验最终判定

**L-1 闭合**：confirmBackup=false 发送路径在修复面唯一化为恒 true（LB-1）、对话框语义一致且矛盾文案消除（LB-2）、开关/字段/绑定零残留（LB-3）、D4 §7 偏差备案三要素齐备且引证吻合（LB-4）、改动文件 CRITICAL 规则项与 ER-04 全过（LB-5）；无新增 CRITICAL。

**Gate 2 维持 WARN**——待确认项收敛为：W-2~W-5（首轮）＋ G-2 其余实例 ＋ G-4 ＋ 回报项②③ ＋ L-2~L-4 ＋ 范围外-1/-2（跟进清单类）；**L-1 移除出待确认项**；**回报项①自然消解**（开关已按建议 (a) 撤销，原「开关位置/纯文案对话框」备案对象不复存在，由 D4 §7 :118 新备案替代）。首轮 PASS 项（方法 73/73/73 对齐、字段级 DTO 对齐、真实沙箱服务 13 项联测、ipc 32 测试+(-race)、客户端 Core 34/34、ER-04 首轮扫描）沿用原结论，未重跑。索引 `gates.gate2` / `modules.client-framework.validation` 维持 `pass`＋note 并已同步本节（§8.8）结果。

### 8.9 收尾补验（范围外-1/-2 两处收尾微修复扫，2026-12-11）

**复核人**：交付复核员（只查不改）。
**复核口径**：GR-01 /fix 轻量口径——仅针对两处收尾修复面：① RuntimeSettingsPage DevSwitch 迁移区（confirmBackup=false 发送路径消除、开关零残留、文案一致、D4 §5 备案在位）；② SettingsViewModel 休眠字段（字段删除、发送处字面量 true、行为等价、D4 §8 备案在位）；及本轮改动文件 CRITICAL 规则项与 ER-04。范围外（W-2~W-5、G-2 其余实例、G-4、O-1~O-3、I-1~I-3、L-2~L-4、回报项②③）维持前轮判定不重判。编译为流水线脚本重跑 `dotnet build clients/windows/src/DevToolbox.App/DevToolbox.App.csproj -c Release` exitCode=0（dotnet_exit=0），原样采信（GR-02），本复核未重跑构建；`dotnet test` 按裁定跳过（W-5 收尾挂起已知）；未重跑全量扫描。
**改动文件核实**（`clients/` 整体 untracked 无 diff 基线，mtime 全扫＋全文实读/grep）：本轮客户端源码窗口（02:15 后）改动恰为申报 3 文件——`Views/RuntimeSettingsPage.xaml`（02:20:10）、`ViewModels/RuntimeSettingsViewModel.cs`（02:20:10）、`ViewModels/SettingsViewModel.cs`（02:20:41）；D4 文档 `client-framework.md`（02:20:49）为第 4 个申报文件；服务端全部未触（userstate.go 2026-11-23、methods_runtime.go/methods_settings.go 2026-12-10 晚、snapshot.go 2026-11-24、legacy.go 2026-10-28），`RuntimeSettingsPage.xaml.cs` 亦未触（2026-12-10 21:17）——与申报「4 个文件」一致。

#### 修复面 ①：RuntimeSettingsPage DevSwitch 迁移区（范围外-1）

| # | 复核项 | 结果 | 证据（本复核实读/实跑） |
|---|--------|------|------------------------|
| F1-1 | confirmBackup=false 发送路径消除 | **PASS** | 唯一 DevSwitch 导入发送点 `ImportLegacyAsync` 恒发字面量 `confirmBackup = true`（`RuntimeSettingsViewModel.cs:450`，`confirmImport = true` :451 不变）；本复核全客户端 grep：`confirmBackup` 发送位点恰 3 处且全为字面量 true（GitIdentityViewModel.cs:905、SettingsViewModel.cs:287、RuntimeSettingsViewModel.cs:450，其余命中均为注释）——无可变发送路径，`confirmBackup=false` 形态 0 命中 |
| F1-2 | 开关零残留 | **PASS** | `RuntimeSettingsPage.xaml` 全文 grep `ToggleSwitch` 0 命中（exit=1）——文件内无任何开关，导入区按钮仅剩「确认导入/取消」（xaml:245-248）；`LegacyBackupBeforeImport`/`BackupBeforeImport` 在 Views/ViewModels 源码 0 命中；唯一命中为 `obj/Debug/**/RuntimeSettingsPage.g.cs` 6 处——mtime 00:33（修复前 Debug 测试快照，构建再生，非源码）；**加强证据**：本轮修复后 Release 构建（脚本重跑）再生的 `obj/Release/**/RuntimeSettingsPage.g.cs`（mtime 02:21:08）grep `LegacyBackupBeforeImport` **0 命中**——已构建配置的生成物亦零残留 |
| F1-3 | 文案一致 | **PASS（带新建议 G-6）** | 确认对话框标题「备份并导入 DevSwitch 用户设置？」（VM:437）与正文「导入前会将 state.json 备份到 {snapshot.BackupDirectory}，备份是必须步骤，无法跳过。旧文件和运行时目录不会被修改。」（VM:438）语义一致：备份目的地＋备份必须＋不可跳过＋旧文件只读，无矛盾分支文案（单文案、无开关即无分支）；VM doc 注释（:423-427）记录裁定依据（userstate.go:265＋D4 §5 备案）。**G-6（建议，不阻断）**：页面区块描述 `RuntimeSettingsPage.xaml:194` 仍为「导入前可先备份」——开关时代的许可式措辞残留，与「备份必须、无法跳过」裁定语义不符（用户视角暗示备份可选）；建议改「导入前会先备份」类肯定式表述，归所有者 |
| F1-4 | D4 §5 偏差备案在位 | **PASS** | `client-framework.md:93`「实现偏差备案（L-1 同型收尾，2026-12-11 交付复核）」紧随 §5 DevSwitch 迁移区块声明（:92）插入；裁定（备份必须项/恒发 confirmBackup:true/confirmImport:true 不变/页签不提供开关/对话框明示目的地与不可跳过）、依据（userstate.go:265 门禁——本复核实读吻合：`if !options.ConfirmBackup \|\| !options.ConfirmImport → ErrConfirmation` 于 :264-266；备份无条件执行——:318-325 backupDir+writeBackup 实读；产品纪律 8）、等价性（沿承旧基线导入即带备份）三要素齐备；格式与 §7 L-1 备案（:119）一致 |
| F1-5 | 服务端链路复核（不改动） | **PASS** | `methods_runtime.go:65-75` handleLegacyImportDevSwitch 透传 confirmBackup/confirmImport（:68/:74）→ `userstate.ImportLegacy`；handlers.go:53 注册在案 |

#### 修复面 ②：SettingsViewModel 休眠字段（范围外-2）

| # | 复核项 | 结果 | 证据（本复核实读/实跑） |
|---|--------|------|------------------------|
| F2-1 | `_backupBeforeImport` 字段删除 | **PASS** | `SettingsViewModel.cs` 全文实读：字段区（:24-34/:311-312）无 `_backupBeforeImport`；grep `BackupBeforeImport` 全客户端源码 0 命中（grep1/2 实跑，唯一命中均为 obj/Debug 历史生成物） |
| F2-2 | 发送处字面量 true | **PASS** | `ConfirmImportSnapshotAsync` 载荷（VM:281-289）：`confirmBackup = true`（:287）字面量＋注释指向 `clientsettings/snapshot.go:111` 与 D4 §8 备案（:285-286）；`confirm = true`（:284）、`expectedRevision`（:288）不变 |
| F2-3 | 行为等价（服务端备份无条件） | **PASS** | 服务端实读：`methods_settings.go:111-112` 门禁仅查 `!p.Confirm`（confirmBackup 不设门禁）；`clientsettings.ImportSnapshot(data, expectedRevision)` 签名不含 confirmBackup（snapshot.go:85）；备份在锁内无条件先行（snapshot.go:111 `backUpSnapshot`）；`p.ConfirmBackup` 仅回显 `"backedUp"`（methods_settings.go:123）。改动前该字段默认 true 且全 Views/ 无绑定（§8.8 范围外-2 已证）→ 改动前后 wire 载荷恒等（confirmBackup 恒 true），**行为零变化**成立；确认对话框文案（VM:271-274）「导入会写入本机设置并备份原始文件」如实声明备份，本轮未改动 |
| F2-4 | D4 §8 偏差备案在位 | **PASS** | `client-framework.md:164`「实现偏差备案（L-1 同型收尾，2026-12-11 交付复核）」位于 §12 第 4 条「导入快照」声明（:162）之后；裁定（导入恒备份/不发备份开关/恒发 confirmBackup:true）、依据（snapshot.go:111 备份无条件＋ImportSnapshot 签名不含 confirmBackup——实读吻合；methods_settings.go:123 仅回显——实读吻合；开关不可兑现）、文案（确认对话框已明示备份——VM:273 吻合）、等价性四要素齐备 |
| F2-5 | settings 链路对端复核（不改动） | **PASS** | handlers.go:24 `settings.importSnapshot` 注册在案 |

#### 改动文件 CRITICAL 规则项（4 个文件）

| 规则 | 结果 | 说明 |
|------|------|------|
| GR-02 编译 | **采信通过（未重跑）** | 流水线脚本重跑 exitCode=0（dotnet_exit=0，ask 原样采信）；独立旁证：修复后 Release 构建（02:21:08）再生的 RuntimeSettingsPage.g.cs 零开关残留（F1-2），说明该构建覆盖了新 XAML 且 x:Bind 生成通过 |
| GR-03/04 | N/A | 两方法的 confirmBackup 均本就在 D3 契约内（`api-client-framework.md:276/:321`，confirmBackup 无 \* 可选字段），仅值恒化，无接口/测试改动 |
| GR-05 | **PASS（带观察 G-8）** | DevSwitch 导入载荷 `{sourceId, expectedSourceDigest, confirmBackup=true, confirmImport=true}`（VM:448-451）与 D3 :321 `expectedSourceDigest*、confirmBackup、confirmImport*` 字段集对齐；快照导入载荷 `{payload, confirm=true, confirmBackup=true, expectedRevision}`（VM:283-288）与 D3 :276 对齐。**G-8（观察，不阻断）**：DevSwitch 导入请求含契约外字段 `sourceId`（VM:448）——服务端 LegacyPreview 结果确有该字段（userstate.go:72-73/:473），客户端回显，但导入解码不含之（methods_runtime.go:66-70）且 `DisallowUnknownFields` 未启用（grep 0 命中，dispatch.go:22 decodeParams）→ 被静默忽略；单来源设计下无害，**预存形态非本轮引入**（本轮仅改 confirmBackup 值），归所有者（删字段或 D3 补注） |
| GR-06 | PASS | 本节即记录 |
| ER-04 | **PASS** | 3 个客户端改动文件禁味 grep（操作成功/请稍候/太棒/emoji/`！`）0 命中（exit=1）；本轮唯一新增用户文案「备份是必须步骤，无法跳过」为「结果＋下一步」用户视角、无 AI 味；主按钮「确认导入」为动作文字 |
| 产品纪律 3 | PASS | 两处改动路径均无凭据/token 材料（载荷仅 digest/开关旗标/payload） |
| 产品纪律 4 | PASS | 客户端纯编排＋呈现；服务端门禁与备份执行权威未动（mtime 佐证：userstate.go 2026-11-23、snapshot.go 2026-11-24、methods_*.go 2026-12-10） |
| 产品纪律 8 | **PASS（两处迁移流全要素）** | 来源＋预览（预览在导入前：LegacyPreview 为 null 直接 return，VM:431-435）；备份必须（修复后客户端行为与纪律 8 一致）；旧数据只读（xaml:194「旧文件与运行时目录不会被修改」＋服务端仅写本产品状态文件 userstate.go:361 writeState）；幂等记录（userstate.go:305-309 同 digest 返回原记录；快照侧 snapshot.go:106-109） |
| GC-01~09 | N/A | 服务端本轮未触（mtime 佐证）；改动为 C#/XAML/workspace 文档 |

#### 收尾补验新增发现（均不阻断）

- **G-6（建议项）**：`RuntimeSettingsPage.xaml:194` 区块描述「导入前可先备份」为开关时代残留措辞，与恒备份裁定（备份必须、无法跳过）语义不符——建议改肯定式表述（如「导入前会先备份」），归所有者；属文案精确性，无行为缺陷。
- **G-7（文档卫生）**：D4 头部「最后更新 2026-12-10」（:7）与更新记录（:217-221）未随 §5 :93 / §8 :164 两处新备案更新（LB-4 同款，连续两轮）；另 `SettingsViewModel.cs:228` doc 注释仍写「预览（payload 展示 + 备份开关）」——备份开关在该页从未有 UI（§8.8 范围外-2），注释过时（代码注释，ER-04 范围外）。归所有者顺手清理。
- **G-8（观察项）**：见 GR-05 行——DevSwitch 导入请求回显契约外字段 `sourceId`，服务端静默忽略，预存形态非本轮引入。

#### 收尾补验最终判定

**范围外-1、范围外-2 两处收尾微修均确认闭合**：① 发送路径唯一化为恒 true（F1-1）、开关源码与已构建配置生成物双零残留（F1-2）、对话框文案语义一致（F1-3）、D4 §5 :93 备案三要素齐备且引证与实读吻合（F1-4）；② 字段删除（F2-1）、发送处字面量 true（F2-2）、行为等价经服务端四处实读实证（F2-3）、D4 §8 :164 备案在位（F2-4）。改动文件 CRITICAL 规则项与 ER-04 全过，无新增 CRITICAL。至此三个「导入前先备份」开关（GitIdentity 迁移页签、RuntimeSettings DevSwitch 区、Settings 快照导入——后者本就无 UI）全部收敛为同一语义：**导入恒备份、客户端恒发 `confirmBackup:true`、D4 三处偏差备案在案（§7 :118 / §5 :93 / §8 :164）**。

**Gate 2 维持 WARN**——待确认项更新为：W-2~W-5（首轮）＋ G-2 其余实例 ＋ G-4 ＋ 回报项②③ ＋ L-2~L-4 ＋ **G-6~G-8（本轮新增建议/观察，其中范围外-1/-2 跟进项本体已闭合移出）**。首轮 PASS 项（方法 73/73/73 对齐、字段级 DTO 对齐、真实沙箱服务 13 项联测、ipc 32 测试+(-race)、客户端 Core 34/34、ER-04 首轮扫描）沿用原结论，未重跑。索引 `gates.gate2` / `modules.client-framework.validation` 维持 `pass`＋note 并已同步本节（§8.9）结果。

### 8.10 用户确认记录（交付裁定·终，2026-12-11）

**记录人**：终局交付记录员（流水线记录员，只记录裁定结论，不重判、不改其他内容）。
**裁定来源**：2026-12-11 用户经主会话多轮裁定汇总。本节如实记录裁定结论，裁定内容以用户裁定原文为准；各编号后的括注为记录人核对的本文对应章节，仅作定位。
**结构说明**：本报告复核节（§8）原止于 §8.9，本记录追加于复核节末尾，为复核节最后小节。

#### 裁定分类汇总

- **已修复并复核通过**：G-1（§8.5）、G-3、W-1（§8.6）、5 个 stripped 页签（含迁移页签，兑现 Gate 1 裁定）、G-5（两步收编流闭合）（§8.7）、L-1（§8.8）、收尾微修（DevSwitch 同型死开关＋设置页休眠字段）（§8.9）。
- **复核后终轮微修（以修复代理回报＋构建 exit 0 验证，未再独立复核）**：G-6（区块文案肯定式）、G-7（D4 changelog/头部日期＋过时注释清理）、G-8（D3 补注 sourceId 回显字段）——三项均为 §8.9 收尾补验新增发现（建议/文档卫生/观察），由修复代理微修，验证口径为修复代理回报＋构建 exit 0，交付复核未再独立复核。
- **备案确认类**：W-2/W-4/G-4 及历轮回报备案项（W-2、W-4 首轮即备案确认类〔§5 WARN〕；G-4 为 §8.3 备案类）。
- **遗留转交付报告跟进清单**：W-5（testhost 收尾挂起）、W-3（契约测试覆盖）、G-2 其余实例、L-2~L-4 及历轮观察项。
- **R-8 警告申报按编译 exit 0 采信**（R-08＝§8.2 GR-02 编译行：原「333 条警告均为既存 MVVMTK0045、无一来自改动文件」为修复代理申报、复核未独立验证，本裁定按编译 exit 0 采信）。

#### 最终判定（用户裁定）

**交付**——Gate 2 记录以 `pass`＋note 承载已确认遗留项，无阻断。

（本节为裁定记录，不改动 §8.1~§8.9 各节复核结论原文。）
