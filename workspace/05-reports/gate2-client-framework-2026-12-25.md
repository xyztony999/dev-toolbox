# Gate 2 增量复核报告 — 检查更新（代码→交付门控，只读复核）

| 属性 | 值 |
|------|-----|
| 模块 | client-framework（主）/ linux-client（同步增量），均 platform 域 |
| 复核时间 | 2026-12-25 |
| 执行者 | validation skill · Gate 2（多代理模式只读复核子代理，只查不改） |
| 检查组装 | 引擎机制（engine-rules GR-01~06、ER-04、ER-05）⊕ go-core 栈规则（GC-01~16）⊕ winui3-frontend 栈规则（WU-01~11）⊕ 业务规则（product-rules 产品纪律 1~10）；对照任务书 7 项核实清单逐项执行 |
| 口径 | 受影响面增量复核（/pipeline 增量已过 Gate 1 且经用户确认，代码落地后回访）：`git status --short` 实测改动面 = Go 后端（internal/updatecheck 新包、internal/clientsettings、internal/ipc、cmd/dev-toolbox 及测试）、clients/windows/**、clients/linux/**、根 README ×2、docs ×5、设计文档与 INDEX。范围外不动不评：`.claude/**`、`profiles/go-core|windows-winui3`（另一会话并行改动）、`.archived/`、`tools/installer/**` 与 `.github/workflows/release.yml`（安装器任务）、`profiles/dev-toolbox/doc-center.json`（手工同步已单独验证） |
| **判定** | **WARN** —— 无 CRITICAL。契约↔代码全字段对齐、规则语义全部落在服务端且逐条正确、出站与隐私合规、契约 §5.1 十一项测试要求全部有对应且断言有效、两端 PageSpec 呈现一致（含主会话三处修正确认到位）、文档如实、构建测试独立复跑全绿。2 项 WARN（两端共有的红点清除语义超出 PageSpec 消失时机列举；Linux 关于页 VM 订阅无解除导致导航重建泄漏）待用户拍板；9 项 INFO 不阻塞 |

## 一、逐项核实结论（7 项 × 独立证据）

### 1. 契约 ↔ 代码对齐（GR-05 / AL-001~005）——PASS

| 检查点 | 结论 | 证据 |
|--------|------|------|
| 方法名/注册 | `app.checkUpdate`、`settings.setUpdateCheck` 与契约 §4.4.2b 逐字一致，已注册 | `internal/ipc/handlers.go:38,26`；常量两端 `clients/windows|linux/src/DevToolbox.Client.Core/Rpc/Operations.cs` |
| 参数名/必填校验 | trigger 非法 → -32602/INVALID_REQUEST；enabled 缺参（指针判空）→ 同 | `internal/ipc/methods_update.go:20-26,40-48`；`decodeParams` 失败同码 `dispatch.go:22-31` |
| 结果八字段 camelCase + 可空输出 null | Result 八字段 json tag 与契约表逐一相同；指针类型无 omitempty——null 键不省略 | `internal/updatecheck/updatecheck.go:75-84`；IPC 测试断言八键齐全且 `message:null` 存在（`internal/ipc/update_test.go:77-84`）；CLI 测试断言 stdout 含 `"message": null`（`cmd/dev-toolbox/update_cli_test.go:77-84`） |
| 四个 status 取值 | upToDate/updateAvailable/unknown/failed 常量与枚举池一致 | `updatecheck.go:52-55`；`workspace/01-solution/common-spec/enum-pool.md` client-framework 节 |
| settings.get 视图 autoCheckUpdates 缺省 true | 视图经 `AutoCheckEnabled()`（nil→true）；缺键不被读路径固化 | `internal/ipc/helpers.go:102`；`internal/clientsettings/model.go:83-85`；`updatecheck_test.go`（clientsettings 包）:32-57 |
| 0-skip 乐观锁 + 冲突码 | expectedRevision 0/缺省跳过、非 0 不符 → `CLIENT_SETTINGS_REVISION_CONFLICT`（ErrConflict 首 token 即码） | `internal/clientsettings/updatecheck.go:27-29`；`model.go:101`；IPC 沙箱测试断言冲突码与 0-skip（`internal/ipc/update_test.go:168-176`） |
| 成功后发布 event.settings | 仅开关写发布；UpdateCheckState 写不发布 | `methods_update.go:56`；IPC 测试断言恰好一条 `event.settings` 且 checkUpdate 零事件（`update_test.go:152-159,116-122`）；`events.go:76-83`（droppable=false，params={revision}） |
| 状态写入不递增 revision | SaveUpdateCheckState 只改 UpdateCheck 区块 | `internal/clientsettings/updatecheck.go:42-58`；测试断言 revision 恒 1（clientsettings 包 `updatecheck_test.go:106-136`、ipc `update_test.go:98-100`） |
| 快照导出不含/导入不清 updateCheck | ExportSnapshot 只取显式字段；导入 read-modify-write 全结构回写 | `snapshot.go`（Snapshot 结构 model.go:89-97 无新字段）；回归测试 `TestSnapshotExportOmitsUpdateState`/`TestSnapshotImportPreservesUpdateState`/`TestSetThemePreservesUpdateState`（clientsettings 包 `updatecheck_test.go:139-216`） |
| CLI stdout 纯 JSON + 退出码 0/2/5 | 进程内直调、无参数多余即 usage、failed→5 且 stderr 重复 message、unknown/upToDate→0 | `cmd/dev-toolbox/update.go:19-42`；命令表接线 `project.go:37-39,41`；serve.go:13 注释同步 75 |
| 八条直显文案集中一处且逐字锁定 | MsgXxx 八常量唯一来源，测试逐字锁定（含契约/D0 引用的两条） | `updatecheck.go:61-68`；`TestMessageCopyVerbatim`（`updatecheck_test.go:445-465`） |
| AL-002 PageSpec Action 集合 | 两端新增 Action={app.checkUpdate, settings.setUpdateCheck}，零臆造 | WinUI3 PageSpec §12/§13 ↔ Linux PageSpec §12/§13 ↔ handlers.go |
| AL-005 错误码前端可识别 | Windows 按 `Code.Contains("REVISION")`、Linux 按全码匹配冲突并重拉复位 | `SettingsViewModel.cs`（两端 ChangeUpdateCheckAsync/SetUpdateCheckAsync 冲突分支） |

### 2. 规则语义落在服务端且正确——PASS

| 规则 | 结论 | 证据 |
|------|------|------|
| manual 恒实时 | trigger=manual 不进窗口/门禁分支，两次 manual 出站 2 次 | `updatecheck.go:147-170`；`TestManualAlwaysRealtime` |
| auto 24h 窗口（窗口内不出站、fromCache=true） | 窗口判定 `now.Sub(state.LastCheckedAt) < AutoCheckWindow`；命中即缓存返回；过期恢复出站 | `updatecheck.go:156-165`；`TestAutoWindowNoOutbound`（断言 hits==1、fromCache、checkedAt=上次时间）+ `TestAutoWindowExpiredFetchesAgain`（stepClock 25h） |
| 开关门禁两路径均不出站 | auto+关闭：有上次结果→缓存原样（不做追平复核）；无→unknown+「自动检查已关闭…」+fromCache=true；manual 不受开关影响 | `updatecheck.go:148-155`；`TestGateClosedNoOutbound`（断言 0 出站、两路径、manual 直通） |
| INV-6 追平复核 | 缓存 updateAvailable 且当下版本 ≥ 缓存 latest → 按 upToDate 返回并覆盖 lastResult；lastCheckedAt 保留（经 cachedResult 的 CheckedAt 继承，record 不动窗口锚点） | `updatecheck.go:160-164,274-290`；`TestAutoWindowCatchUpRecheck`（断言不出站、状态覆盖、三次自洽）；澄清⑥证实 |
| 取消随 ctx 透传 | `http.NewRequestWithContext(callOrBackground(call))`；连接断开取消出站 | `methods_update.go:29`、`fetch` updatecheck.go:246-253；`TestCancelledContext` |
| 10s 超时 | `http.Client{Timeout}` + 常量 `OutboundTimeout`；超时归类 MsgTimeout | `updatecheck.go:37,117-131`；`TestTimeout`（注入 20ms 验证归类路径） |
| 并发检查串行化（读代码判定） | **成立**：并发性在「写」层面——每次写走 `lock()`（O_EXCL 锁文件 10s/50ms 轮询）→ 锁内 read → 锁内原子替换写（tmp+chmod 0600+Sync+Rename），读-改-写全程持锁；两个并发检查各自出站后写状态按锁序后写覆盖先写，与设置写方法（SetAutoCheckUpdates）之间无丢失更新；契约「幂等/后者覆盖前者」口径成立。读侧 `clientsettings.Get()` 无锁，取的是快照语义（门禁按调用时刻判定） | `clientsettings/store.go:77-98,100-130`；`clientsettings/updatecheck.go:18-22,47-51`；`updatecheck.go:320-331`（注释同口径） |
| 语义化版本比较边界 | 前导 v/V 容忍；非三段/空段/非数字/预发布后缀/构建元数据/超 9 位数一律不合法（→unknown 不猜有更新）；逐段数值比较（0.10.0 > 0.9.9、2.0.0 < 10.0.0） | `version.go:12-53`；`TestVersionParseAndCompare` 合法 4 例 + 非法 8 例 + 比较序 5 例 |

### 3. 出站与隐私（ER-05 / 产品纪律 5）——PASS

- 请求只发往写死常量 `ReleaseURL = https://api.github.com/repos/xyztony999/dev-toolbox/releases/latest`（`updatecheck.go:34`），测试经 `WithBaseURL` 注入本地服务器，生产不可配置（契约 §3.4）。
- 匿名：仅 `Accept: application/vnd.github+json` 与 `User-Agent: DevToolbox/<currentVersion>` 两个头，无 token/无凭据/无本机信息（`updatecheck.go:246-253`）；测试断言 UA 与 Accept 精确值（`updatecheck_test.go:148-154`）。默认 transport=系统代理生效（`updatecheck.go:116-124` 注释与实现一致）。
- 日志零载荷：updatecheck 包无任何日志输出；服务 debugf 只写生命周期摘要（`service.go:129-134`，INV-4 注释在案）；结果对象不含本机信息。
- 客户端零规则复制：窗口/门禁/版本比较只在 Go 侧（`updatecheck.go` 全部逻辑）；两端 VM 只有状态推进（`UpdateCheckStore.cs` 两端）与文案插值；WinUI3 PageSpec §3/§13 与 Linux PageSpec §3/§13 显式声明「窗口判定与开关门禁在服务端，客户端只触发与展示」——产品纪律 4、WU-02 达成。
- 无自动下载/执行：fetch 只 GET+解析 JSON，LimitReader 1MB 防御（`updatecheck.go:260`）；不写文件、不起进程。
- 「打开发布页」复用 `app.open` kind=repo 白名单：`helpers.go:173-198`（https + github.com + `/xyztony999/dev-toolbox` 前缀），target 一律经守卫，客户端传任何值都不出前缀；前缀无尾边界属既有形态（Gate 1 I-9，未变化、不在本次范围）。

### 4. 测试充分性（契约 §5.1 十一项）——PASS（11/11 有对应且断言有效）

| # | 契约要求 | 对应测试 | 断言有效性 |
|---|---------|---------|-----------|
| ① | 有更新 | `TestUpdateAvailableFullShape`（updatecheck 包） | 状态/版本/URL/时间/message=null/fromCache=false + UA/Accept + 落盘状态 + revision 不动 |
| ② | 已是最新 | `TestUpToDate` | 状态 + message=null |
| ③ | 预发布/草稿不进入结果 | `TestPrereleaseAndDraftIncomparable`（两子例） | unknown + 三个发布字段全 null |
| ④ | 限流 | `TestRateLimited`（403+429 两子例） | failed + 限流文案 + 字段 null |
| ⑤ | 超时 | `TestTimeout`（挂起服务器+注入短超时，不等真实 10s） | failed + 超时文案 |
| ⑥ | 畸形响应 | `TestMalformedResponses`（非 JSON/缺 tag_name/缺 html_url/500 四子例） | failed + 不猜 latestVersion |
| ⑦ | 尚无发布 404 | `TestNoReleases` | unknown + 文案 + 字段 null |
| ⑧ | 窗口命中不联网 | `TestAutoWindowNoOutbound` | **出站计数==1**、fromCache=true、checkedAt 相等 |
| ⑨ | 追平复核 | `TestAutoWindowCatchUpRecheck` | 不出站 + upToDate + 状态覆盖 + 缓存自洽 |
| ⑩ | 开关读写与乐观锁冲突 | `TestSetAutoCheckUpdatesPersistsAndBumpsRevision`/`TestSetAutoCheckUpdatesRevisionConflict`（clientsettings 包）+ IPC 层 `TestSettingsSetUpdateCheckSandbox`（enabled 缺参 -32602、事件推送、冲突码、0-skip、零出站） | 精确断言 ErrConflict / CLIENT_SETTINGS_REVISION_CONFLICT |
| ⑪ | CLI stdout 与退出码 | `TestUpdateUsageExit2`/`TestUpdateExitZeroAndStdoutShape`/`TestUpdateExitCodesFailedAndConclusions` | json.Valid、八键齐全、null 不省略、0/2/5、failed 时 stdout JSON 仍唯一结果载体 |

零真实网络：全部出站经 `httptest.NewServer` + `WithBaseURL`/`Options.UpdateBaseURL`（`updatecheck_test.go:86-95`、`ipc/update_test.go:21-32`、`update_cli_test.go:26-35`）；无一处访问 api.github.com。环境隔离：ipc 侧全量 `isolateEnv`（HOME/USERPROFILE/APPDATA/XDG_CONFIG_HOME/GIT_CONFIG_GLOBAL/DEVTOOLBOX_SETTINGS 等，`ipc/testutil_test.go:13-30`）；updatecheck/CLI 侧经 `DEVTOOLBOX_SETTINGS` 重定向（`SettingsPath` 重定向优先于 `os.UserConfigDir`，真实配置不可达——见 INFO I-2）。两端 Core 新增测试：Windows `UpdateModelsTests` 5 例 + `OpCatalogTests` 落位 1 例（47/47 复跑过）；Linux `UpdateCheckContractTests` 6 例（45/45 复跑过，含 MockGoService 回环验证 trigger camelCase 与类型化结果）。

### 5. 前端与 PageSpec 一致（含主题资源键）——PASS（2 WARN 见问题清单）

| PageSpec 要求 | Windows | Linux |
|--------------|---------|-------|
| 页五态呈现 | 状态行（检查中/upToDate/updateAvailable/unknown 直显）+ failed 走 InfoBar 直显 message（AboutPage.xaml:46-55 + AboutViewModel.cs:133-151） | 同构（AboutPage.axaml 增量段 + AboutViewModel.cs UpdateStatusText/HasFailure） |
| 提示条只在 updateAvailable 显示 | `UpdateBannerOpen = HasUpdate && !BannerDismissed`（store HasUpdate 仅 updateAvailable 置位） | `BannerVisible`（store `_hasUpdate && !_bannerDismissed`，粘性 UpdateSource 作文案） |
| 「打开发布页」只在有新版本出现 | `HasReleaseUrl` 要求 status==updateAvailable（AboutViewModel.cs:130；XAML :52-53）——**修正③确认到位** | `ReleaseUrl => HasUpdate ? … : null` + `HasReleaseUrl`（AboutViewModel.cs） |
| 服务端 message 直显不包装 | unknown→UpdateMessage 原文；failed→InfoBar Message（无二次包装） | 同构（unknown 兜底文案仅在 message 为 null 时出现，契约保证恒有值，防御性） |
| 自动检查每次运行至多一次、重连不重复 | `_autoUpdateCheckScheduled` 守卫（ShellViewModel.cs ScheduleAutoUpdateCheck）；握手成功路径触发 | `_autoCheckScheduled` + CTS（Linux ShellViewModel.cs）；两端重连均复走同一路径被守卫挡住 |
| 失败静默 | catch-all 吞异常不碰 UI（RunAutoUpdateCheckAsync） | 同（catch (Exception) 注释「失败静默」） |
| 红点出现/消失时机 | updateAvailable 点亮（手动+自动均经 store.Apply）；upToDate 清除；unknown/failed 不推翻（store.Apply switch default）——「粘性」与 Gate 1 后裁定一致 | ApplyResult 同构；进入关于页回显 Latest（LoadAsync）；文案粘性来源 UpdateSource |
| 设置开关初值与乐观锁 | 初值 `Settings?.AutoCheckUpdates ?? true`；setUpdateCheck expectedRevision；冲突重拉+人话提示（SettingsViewModel.cs ChangeUpdateCheckAsync） | 同构 + Busy 弹回守卫；冲突文案与 PageSpec §12 v1.3 回填逐字一致（「设置刚在其他窗口被改动，开关已按最新状态复位，请重新拨动。」） |
| x:Bind 纪律（WU-04） | 新增绑定全部为 VM 计算属性 OneWay/TwoWay；零函数绑定、零 UpdateSourceTrigger、零 Run x:Bind（SettingsPage 既有 Run x:Bind 为 HEAD 已有，非本次引入）；可空深路径在 VM 扁平化（Info 深 path 绑定为 HEAD 已有） | Avalonia 全功能 Binding（A-4），不适用 |
| 新增 XAML 主题资源键 | 核对全过：`DtLinkishButton/DtMutedText/DtSectionTitleText/DtCodeText/DtAccentStrongBrush/DtRailInkBrush` 在 `Themes/ThemeResources.xaml`，`DtRailButton` 在 MainWindow.xaml:19；`AccentFillColorDefaultBrush` 为 WinUI 标准键（本机 1.6 包 `Microsoft.WinUI/Themes/generic.xaml` 92 处命中，InfoBadge 默认背景即该键；2.6.5 本地包无 lib payload 无法直核 generic.xaml，以 1.6 包键名 + 真机 GUI 零崩溃佐证）；**InfoBadge 不再指定任何不存在的样式键**（默认样式即圆点，XAML 注释备案踩坑）——**修正①确认到位** | `DtAccentBrush` 在 `Themes/ThemeResources.axaml`（:6,:29 两主题）；红点 8px Ellipse（A-11）；NoticeBar ActionLabel/Closed（A-12） |
| 不写死色值 | 红点用 `AccentFillColorDefaultBrush` 主题资源 | 红点用 `DtAccentBrush` DynamicResource |
| 事件订阅成对解除 | ShellViewModel 构造/Dispose 成对（含 store）；AboutPage Unloaded→VM.Detach→store 退订（AboutPage.xaml.cs:18、AboutViewModel.cs:38）——页面重建不泄漏 | ShellViewModel 成对 + CTS 取消；**AboutViewModel 构造订阅 store 无解除**（见 WARN W-2） |
| 红点承载与选中态下钻 | InfoBadge 悬浮按钮外层 Grid 右上（MainWindow.xaml diff）；选中态处理下钻一层取按钮（MainWindow.xaml.cs diff，`Grid{Children.Count>0}` 判别）——与备案裁定一致 | Ellipse 叠加 + `AboutBadgeVisible`（Binding，FallbackValue=false） |

另确认：A-13（rail 去竖条）为独立 /fix 任务且已备案（linux-client.md:63,230,244），不属本增量。两端 message 文案与 PageSpec 引例存在句末句号差异，见 INFO I-4。

### 6. 文档如实性（DR-03）——PASS

| 文档 | 陈述 | 核实 |
|------|------|------|
| README.md / README.en.md | 关于页检查更新（每天自动一次可关、只读、不上传、不自动下载）；命令表加 `dev-toolbox update`；安全边界加匿名只读 | 与实现一致（auto 每次运行至多一次+服务端 24h 窗口≈「每天最多一次」口径沿 D0 决策 1） |
| docs/security.md / .en.md | 方法计数 73→**75**；出站=写死 URL 匿名只读 GET、UA 只含产品名与版本、不上传、不可改写、不换地址重试、每天最多一次可关 | 75 与 `handlers.go` 注册+hello（契约 §4.4.1 口径）一致；出站描述与 `updatecheck.go` 逐条吻合 |
| docs/handbook.md / .en.md | 功能清单第 9 条；命令表 `dev-toolbox update` 退出码 0=检查完成/5=失败/2=用法 | 与 `update.go` 退出码映射一致 |
| docs/RELEASING.md | 内嵌版本号五处（ServiceVersion + 两端 Directory.Build.props Version + 两端 RpcClientOptions ClientDefaults.Version）+ 非 semver tag→unknown 提示 | 五处实查全部存在且同为 0.2.1（protocol.go:47、windows/linux Directory.Build.props:9、两端 RpcClientOptions.cs:47/49）；非 semver→unknown 与 parseSemver 行为一致 |
| clients/windows/README.md | 计数 73→75 ×2；检查更新落点说明；测试 47/47（41+6）；主题资源键踩坑注记 | 全部属实（复跑 47/47） |
| clients/linux/README.md | 计数 75 ×2；测试 45/45（39+6）；A-12 行；落点说明；A-13 rail 说明 | 计数与测试属实（复跑 45/45）；A-12 行尾「未写入 PageSpec §17」已过时（见 INFO I-7） |

### 7. 代码质量——PASS（1 WARN 见 W-2）

- Go：无死代码（`_ = p.Note` 等为既有兼容形态）；`record()` 忽略写错误已注释（INFO I-1）；错误处理沿 ErrXxx 首 token；资源关闭完整（resp.Body defer Close、tmp 文件 defer Remove + 逐错误分支 Close，store.go:108-129）；`io.LimitReader` 防超长。
- 共享状态线程约定：两端 store 均为进程单例、仅 UI 线程触达（Windows 变更经 `DispatcherQueue.TryEnqueue` 回 UI；Linux 全链 UI 线程），注释明示不加锁的理由；Go 侧 Checker 无内存状态、窗口真值单源在文件（契约 §4.1）。
- 空捕获：Linux Dispose 的 `catch { }`（CTS Cancel/Dispose 尽力而为，INFO I-6）；Windows/Linux 自动检查的 catch-all 是「失败静默」的规格要求，非吞错。

## 二、门控检查表（激活链组装）

| 编号 | 检查项 | 结果 | 证据 |
|------|--------|------|------|
| GR-01 | 激活链规则扫描必执行 | ✅ | 本报告 §一/§二即为逐规则扫描记录（ER-04/05、GC、WU、产品纪律） |
| GR-02 | 编译必过 | ✅ | `go build ./...`、`GOOS=linux go build ./...` 退出码 0；`dotnet build` 两端 Release 0 错误（Windows 201 警告均为既有 WMC1506 类） |
| GR-03 | 新增接口必须补 E2E | ✅（工具类裁剪） | 本功能无 CRUD 链路；契约 §5.1 十一项测试要求 11/11 有对应且断言有效（§一.4 映射表）；IPC 层沙箱测试覆盖 RPC 全帧形态 |
| GR-04 | 测试编译必过 | ✅ | `go test ./... -count=1` 13 包全 ok；`dotnet test` 47/47 与 45/45 |
| GR-05 | 前后端契约逐一对齐 | ✅ | §一.1 全表 + AL-001~005 逐项 |
| GR-06 | 对齐检查必须记录 | ✅ | 本报告即记录 |
| ER-04 | 人话文案 | ✅ | 八条服务端文案 + 两端新增按钮/开关/冲突/空态文案逐句审：直白、说结果与下一步、无感叹号堆叠/空洞夸赞/系统腔；message 直显不包装 |
| ER-05 | 敏感信息零明文 | ✅ | 出站匿名无凭据；测试夹具无真实地址 token；日志无载荷；新增代码无敏感模式（git status 无 .env/key 类新增） |
| GC-01/16 | 单一服务、CLI 复用 | ✅ | IPC 处理器与 CLI 同调 `updatecheck.Checker`（update.go:20、methods_update.go:29）；CLI stdout 纯 JSON/诊断 stderr/退出码沿承 |
| GC-04 | 原子替换与注入点 | ✅ | settings.json tmp+Rename；`WithBaseURL/WithTimeout/WithNow`、`Options.UpdateBaseURL` 注入点齐备 |
| GC-05/产品纪律 9 | 测试沙箱 | ✅ | §一.4；ipc 侧全量 isolateEnv |
| GC-08 | gofmt/vet/test/build | ✅ | gofmt -l 仅既有未改文件 keys_test.go（CRLF 本机误报）；vet 0 输出 |
| GC-15 | 无新增稳定码 | ✅ | 检查失败走业务结果；errors.go 未动；冲突码沿承已登记 |
| WU-02/03 | 契约先行、DTO 进 Core | ✅ | 两新方法先进契约再进两端；CheckUpdateResult 在 Core Models（两端），App 只消费 |
| WU-04 | x:Bind 纪律 | ✅ | §一.5 行；新增绑定零违例 |
| WU-10 | 凭据不入 UI/日志 | ✅ | 检查更新不涉凭据；result 字段全为发布元数据 |
| WU-11 | 编译+Core 测试，真实联测不冒充 | ✅ | 复跑全绿；真实服务往返由主会话完成（44 项断言），本报告如实引用不重跑（约束禁网） |
| 产品纪律 4/5 | 规则单一来源、共享要求分离 | ✅ | §一.3；快照不含 updateCheck/autoCheckUpdates（隔离测试在案） |

## 三、问题清单

### WARN（待用户拍板，确认后可关闭）

| # | 位置 | 事实 | 影响 | 建议 |
|---|------|------|------|------|
| W-1 | `clients/windows/src/DevToolbox.App/ViewModels/ShellViewModel.cs:187-190`；`clients/linux/src/DevToolbox.App/ViewModels/ShellViewModel.cs:180-183`；`clients/linux/src/DevToolbox.App/ViewModels/SettingsViewModel.cs:117` | 两端都在「设置同步路径」上按**开关当前状态**清红点/提示条（重拉 settings 后只要 `autoCheckUpdates==false` 就 Clear/ApplyAutoCheckEnabled(false)），而非只在「关闭动作」发生时清 | 开关关闭 + 手动检查查到新版本（红点点亮，此为 PageSpec 认可路径）之后，任一**无关**设置变更（改主题/源项目/快照导入，经 event.settings→重拉）会把红点与提示条再次清掉；与 Linux PageSpec §13 v1.3 已备案的「开关关闭后再手动查到新版本，红点会重新点亮」组合后，红点呈现变脆弱（点亮后被下一次任意设置同步抹掉），两端与 WinUI3 PageSpec §3 字面消失时机（①关闭动作 ②upToDate）不符 | 三选一请用户裁定：(a) 收窄为迁移触发（记录上次开关值，仅 true→false 时清除，两端同步改）；(b) 把「开关处于关闭态即不保留红点」写成两端 PageSpec 的显式裁定（行为不改，补文档）；(c) 维持现状不改不记（不建议——与 §13 v1.3 备案互相矛盾）。裁定后 Gate 报告补记 |
| W-2 | `clients/linux/src/DevToolbox.App/ViewModels/AboutViewModel.cs:189`（构造订阅）+ `clients/linux/src/DevToolbox.App/Views/MainWindow.axaml.cs:84`（每次导航 `new AboutPage()`） | Linux 关于页 VM 在构造器强订阅进程单例 `UpdateCheckStore.PropertyChanged`，全文件无解除路径；页面随导航重建，旧 VM 被单例引用持活 | 每次进入关于页泄漏一个 AboutViewModel（含其观察者回调），store 每次状态变化会持续通知全部陈旧 VM；长时间反复导航累积。Windows 同场景已用 Detach/Unloaded 成对解除（`AboutPage.xaml.cs:18`、`AboutViewModel.cs:38`），Linux 漏配对——属「事件订阅成对解除」纪律的单侧缺口 | 给 Linux AboutViewModel 补 Detach（退订 store）并在 AboutPage `Unloaded`/`DetachedFromLogicalTree` 调用，与 Windows 同构；一行级修复 |

### INFO（不阻塞）

| # | 位置 | 内容 |
|---|------|------|
| I-1 | `internal/updatecheck/updatecheck.go:320-331` | `record()` 忽略 `SaveUpdateCheckState` 错误（代码已注释「写入失败不改变本次返回」）：设置文件写失败时本次结果照常返回但缓存未落，窗口失效下次多一次出站。契约未规定写失败行为，可接受；如要更严可在 result.fromCache 语义上补一句备案 |
| I-2 | `internal/updatecheck/updatecheck_test.go:26-32`、`cmd/dev-toolbox/update_cli_test.go:21-24` | 这两处测试仅经 `DEVTOOLBOX_SETTINGS` 重定向隔离，未显式隔离 HOME/USERPROFILE/APPDATA/XDG——因 `SettingsPath` 重定向优先于 `os.UserConfigDir`（store.go:22-31），真实用户配置不可达，隔离目的达成；ipc 侧用全量 isolateEnv。契约 §5.1「全部测试隔离 HOME/…」严格读与实略有出入，知悉即可 |
| I-3 | 契约 §4.4.2b 澄清③ | 「按 unknown 处理，message 同②」中的「②」并不定义 message（②讲 publishedAt 容忍），实现取 MsgBadLatestVer（语义合理）；建议契约把「同②」改为「同版本不可辨文案」 |
| I-4 | WinUI3/Linux PageSpec §13 引例 vs 服务端文案 | PageSpec 引例的 unknown/failed 文案带句末句号（如「…没法判断有没有更新。」），服务端集中文案（被 TestMessageCopyVerbatim 锁定）不带；契约/D0 与服务端一致。界面直显服务端原文，实际呈现无句号。建议 PageSpec 引例去句号或加注「服务端文案不含句末标点，引例为排版示意」 |
| I-5 | `internal/updatecheck/version.go:22-37` | parseSemver 容忍段内前导零（`01.2.3` 视作 1.2.3），比严格 semver 宽；只会多比较、不会误判「有更新」，测试表未覆盖该形态。可接受，知情即可 |
| I-6 | Linux `ShellViewModel.Dispose` | CTS Cancel/Dispose 外的空 `catch { }`（尽力而为取消，无功能影响） |
| I-7 | `clients/linux/README.md` A-12 行 | 行尾「未写入 PageSpec §17（PageSpec 回填留给主会话）」已过时——PageSpec §17 现已含 A-11/A-12（linux-client.md:228-229）。建议顺手删该括注 |
| I-8 | 两端 Operations.cs | `settings.setUpdateCheck` 在 settings 段内位置两端不同（Windows 段末、Linux setTheme 之后）：方法身份是名字非位置，契约不约束段内次序，两端测试各自锁定自身位置（`OpCatalogTests.cs:38-40`、`UpdateCheckContractTests.cs:30-36`），总数 101/75 与 session.open 段末两端一致。确认为可接受差异 |
| I-9 | `clients/windows/src/DevToolbox.App/Views/AboutPage.xaml`（Info 深路径）、`SettingsPage.xaml`（Run x:Bind） | 与 WU-04 字面相悖的绑定全部为 HEAD 既有（`git show HEAD` 核实），本次增量未新增任何此类绑定；新增绑定全部合规。沿承项不判级，备案备查 |

## 四、已知实现裁定的独立确认（与设计不冲突）

- 契约 §4.4.2b 六条澄清逐条与代码一致：① upToDate 带发布字段（`updatecheck.go:219-241` 字段先于状态赋值）；② publishedAt 缺失/畸形→null 不判 failed、tag_name/html_url 缺失才 failed（:211-214,224-226）；③ prerelease/draft→unknown（:206-210）；④ 门禁两路径 fromCache=true、checkedAt 语义（:148-155,292-315）；⑤ 设置损坏按缺省继续（:139-144）；⑥ 追平复核只改 lastResult、保留窗口锚点（:274-290 + record）。
- 两端 store 语义（粘性文案/回显/unknown-failed 不推翻红点/关闭后再手动查到新版本重新点亮）与 PageSpec v1.3/v1.6 回填一致——其中「重新点亮」与 W-1 的张力见问题清单。
- 两端 `Op.All` 101、client-framework 75、session.open 段末：Windows `OpCatalogTests.cs:35-49`、Linux `UpdateCheckContractTests.cs:17-47` 双锁定；段内位置差异见 I-8。
- Windows InfoBadge 悬浮外层 Grid + 选中态下钻取按钮：MainWindow.xaml/.cs diff 与备案一致。
- serve.go:13「75 个方法」、handlers.go 头注（69+4+2）与契约计数口径一致（service.hello 走 dispatch.go:40 握手路径，map 内 74+26=100，加 hello=75，自洽）。

## 五、主会话三处修正的复核确认

1. **不存在的主题样式键**：已修到位——InfoBadge 无 Style 属性，仅 Background 用标准键；全键核对见 §一.5；XAML 注释与两端 README 把「主题资源键编译期不校验」踩坑备案（clients/windows/README.md 工具链注记）。无同类遗漏（新增 XAML 的全部 ThemeResource/StaticResource 键逐一核对存在）。
2. **提示条「打开发布页」点了没反应**：已修到位——`OnOpenReleaseClick` → `OpenReleasePageAsync`（AboutViewModel.cs:241-253）：先取共享状态（自动检查发生在别页实例）再回退本页结果，都空不动作；两处按钮（提示条/结果行）均接同一处理器。
3. **「打开发布页」在 upToDate 也出现**：已修到位——两端按钮可见性都要求 status==updateAvailable（Windows HasReleaseUrl AboutViewModel.cs:130；Linux ReleaseUrl/HasReleaseUrl），未知/失败/已最新均不出现。

## 六、构建与测试独立复跑记录（本子代理实跑）

| 命令 | 结果 |
|------|------|
| `gofmt -l ./internal ./cmd` | 仅列 `internal/sshaccess/keys_test.go`（未改动既有文件，CRLF 本机误报，与主会话结论一致） |
| `go vet ./...` | 退出码 0 |
| `go build ./...` / `GOOS=linux go build ./...` | 均退出码 0 |
| `go test ./... -count=1` | 13 包全 ok，0 fail |
| `go test -race ./internal/updatecheck ./internal/clientsettings` | ok |
| `dotnet build clients/windows/DevToolbox.slnx -c Release` | 0 错误（201 既有警告） |
| `dotnet test ...windows...Core.Tests.csproj -c Release --no-build` | 47/47 通过 |
| `dotnet build clients/linux/DevToolbox.slnx -c Release` | 0 错误 0 警告 |
| `dotnet test ...linux...Core.Tests.csproj -c Release --no-build` | 45/45 通过 |

主会话已做、本子代理按约束未重跑（如实引用）：隔离 APPDATA 的真实服务联测 44 项断言（实时/窗口/门禁/乐观锁/事件/CLI 退出码/设置零触碰）；Windows GUI 实测（存活/零崩溃/文案/开关落盘/两档尺寸）；Linux WSLg 启动+握手+自动检查端到端落盘（首启 abort 为环境效应，HEAD 基线同样复现）。

## 七、未覆盖项

- 真实网络下的出站行为（本子代理禁网，未重跑；主会话联测已覆盖一次只读请求）。
- 红点点亮与提示条显示的真实数据目测（当前线上无新版本，upToDate 路径已 GUI 实测）；Linux 侧按钮点击/设置开关/窄窗口（WSL 无输入注入工具）。
- Windows App SDK 2.6.5 的 `Microsoft.WinUI/Themes/generic.xaml` 直核（本机 nuget 缓存 2.6.5 包无 lib payload）；以 1.6 包 generic.xaml 键名核对 + 干净重编译 + 真机 GUI 零崩溃佐证。
- 范围外并行改动（`.claude/**`、`profiles/go-core|windows-winui3`、`.archived/`、`tools/installer/**`、`.github/workflows/release.yml`、`doc-center.json`）未复核，按任务书不评。
- WU-06 的窄窗三档实测本次仅引主会话两档（1280/约 1069），第三档（宽窗 1920）本次未重测（壳层结构未变，红点为按钮附加物非结构性改动，风险低）。

## 八、判定与门控语义

- **判定：WARN**（engine-rules §四：无 CRITICAL → 不构成 FAIL；列建议项由用户确认后继续）。
- W-1 是一次行为语义与 PageSpec 字面的偏差确认（功能可用、自愈于下一次检查，但呈现时机比设计弱）；W-2 是 Linux 单侧订阅配对缺口（一行级修复）。两项都不阻断已验证的功能正确性与测试充分性。
- 本报告为只读复核产物：W-1/W-2 处置（修代码、改 PageSpec、或备案接受）由用户裁定；裁定后在本节补记确认记录并关闭 WARN。INFO 项默认知情接受，其中 I-3/I-4/I-7 为文档级小修，可随下次触及相关文档顺手处理。

## 九、确认记录（2026-12-25，主会话补记）

用户裁定（逐项）：

- **W-1 采纳「只在关闭动作时清除」**：红点与提示条的清除只发生在「启动后自动检查更新」从开到关的那一次迁移上；开关处于关闭期间，手动检查点亮的红点保留到下一次检查返回 upToDate，不因之后的设置同步（如改主题）被抹掉。落地：Windows `ShellViewModel` 记住上一次同步到的开关值，只在开→关迁移时调用 `UpdateCheckStore.Clear()`；Linux `UpdateCheckStore.ApplyAutoCheckEnabled` 同样只在迁移时清除。本出口的关闭动作与其他出口（经 `event.settings` 重拉）都走这条判定。两端 PageSpec §3 补写为显式裁定（WinUI3 v1.7 / Avalonia v1.5）。
- **W-2 现在修**：Linux `AboutViewModel` 增 `Detach()` 解除对共享状态的订阅，`AboutPage` 在 `DetachedFromLogicalTree` 时调用，与 Windows 侧 `Detach` / `Unloaded` 的成对做法一致。
- **INFO 九项处置**：I-3（契约澄清③指代）、I-4（PageSpec 引例句末句号）、I-7（Linux README A-12 括注）三条文档措辞已修正；I-1 / I-2 / I-5 / I-6 / I-8 / I-9 知情接受（已备案或可接受现状），不另处理。

修复后复验（主会话实跑）：

- 构建与测试：`clients/windows` 全解决方案 0 错误、Core 47/47；`clients/linux` 全解决方案 0 错误、Core 45/45。
- W-1 反向验证：用真实 `UpdateCheckStore` 源文件做的回归场景（6 步 9 项断言）——修复前按「开关当前为关」清除的版本，在「关闭期间一次无关的设置同步」处抹掉红点与提示条（2 项失败）；修复后 9 / 9 通过。该场景工程是临时件、未入库（客户端 App 层目前没有单测工程，见待跟进）。
- 真实启动实测：Windows（UI 自动化 + 隔离配置）启动存活、零崩溃事件、设置页开关关→开两向写入正常；Linux（WSLg）启动存活、握手、自动检查落盘。红点点亮与提示条仍因当前无新版本未获目测。
- 判定：**WARN 关闭**（两项建议均已按用户裁定落地并复验）。全量门控未重跑；要升级用 `/validate`。

待跟进：客户端 App 层逻辑（如共享更新状态）没有单测工程承载，回归场景只能在临时工程里跑；Linux 侧按钮点击 / 设置开关 / 窄窗口仍待用户真机复核。

## 更新记录

| 版本 | 日期 | 更新说明 |
|------|------|---------|
| v1.0 | 2026-12-25 | 初版：检查更新增量 Gate 2 只读复核，7 项核实全过、契约 §5.1 十一项 11/11 有对应且断言有效、构建测试独立复跑全绿；2 WARN + 9 INFO，判定 WARN（待用户裁定） |
| v1.1 | 2026-12-25 | §九 确认记录：用户裁定 W-1 采纳「只在关闭动作时清除」、W-2 现在修；两项已修入两端并复验（构建、测试、回归场景红/绿对照、真实启动实测），INFO 三条文档措辞修正——WARN 关闭 |
