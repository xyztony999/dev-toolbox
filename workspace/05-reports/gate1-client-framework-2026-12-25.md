# Gate 1 增量复检报告 — 检查更新（契约 v1.2 / PageSpec v1.5，linux-client 同步增量）

| 属性 | 值 |
|------|-----|
| 模块 | client-framework（主）/ linux-client（同步增量），均 platform 域 |
| 复检时间 | 2026-12-25 |
| 执行者 | validation skill · Gate 1（门控检查员，只查不改） |
| 编号源 | `.claude/rules/engine-rules.md` G1-01~G1-11（唯一编号源）；validation skill 的 PRD/API/契约三块按本仓命名管道 JSON-RPC 契约做**工具类裁剪**（CH 系列的 HTTP/CRUD 条目——三级路径、POST、Result\<T\>、乐观锁 data_version、DDL 等——不直接适用，只采用语义对应部分：路径规范→点分方法命名规范、CT-001→PageSpec Action↔方法名、CT-002→字段对齐、CT-003→枚举一致、GL-021/022→枚举池登记、GL-001a→文档头日期≥最新 changelog 日期） |
| 口径 | 受影响项复检（/pipeline 增量，按 pipeline-definition §7.3 映射）。本次变更类型=interface_added + enum_added + rule_added + flow_added，触及 D1 三文档、D2 PRD/领域模型、D3 契约、枚举池、两端 D4 PageSpec 与 INDEX，故 G1-01~G1-11 全部在受影响面内逐条复检；D0 为新增澄清报告（§3 五项决策经用户确认、§5 九条规则为硬约束、§6 为未逐项确认默认） |
| **判定** | **WARN** —— 无 CRITICAL 阻断项（G1-01~G1-11 逐项全过，14 项设计断言独立到代码核实无一不属实）；2 项建议（W-1/W-2）待用户确认后进 B/F，其余 8 项观察（I-1~I-8）不阻塞。按索引 schema 无 warn 档，gate1 以 pass + note 承载 |

## 变更范围（git diff 实测，16 文件 +349/-103）

| 阶段 | 文档 | 本次修订 |
|------|------|---------|
| D0 | `00-architecture/client-framework/00-requirement-clarification-check-update.md`（新增） | 检查更新澄清报告：§3 五项决策（用户逐项确认）、§5 九条业务规则、§6 七项默认做法、§8 设计输入 |
| D1 | client-framework `{business-arch v1.1, application-arch v1.2, function-list v1.1}` | BA +L4「检查更新」；AA +P-02-05 子模块与 P-04「更新检查引擎」功能点、P-03 扩含 `update` 子命令；FL +4 菜单（15+4=19）；树与术语表同步 |
| D1 | linux-client `{business-arch v1.1, application-arch v1.1, function-list v1.1}` | 同步等价：BA +L4、AA +更新检查与提示子模块、FL +4 菜单（8+4=12）、附录C 方法计数随上游演进 |
| D2 | client-framework `{prd v1.1, domain-model v1.1}` | PRD +FR-P02-05/FR-P03-03、§7.4 五态流转、规则 10–18、E-11、N1-8 修订、C-4 增运行时只读触点；领域模型 +LatestRelease/UpdateCheckResult/UpdateCheckState 三值对象（不新建聚合根）、§3.1 状态流转、§5 同文件存放备案、§6 GitHub Releases 改「遵奉者只读查询」 |
| D2 | linux-client `{prd v1.1, domain-model v1.1}` | PRD +FR-LNX-10、E-6、FR-LNX-04 计数口径随上游；**prd.md 补建「更新记录」节**（原文件缺失，v1.0/v1.1 两行）；领域模型 +三值对象同源复用声明 |
| D3 | `api/client-framework/api-client-framework.md` **v1.2（核心）** | §4.4.2b app.checkUpdate / settings.setUpdateCheck 方法详情；§4.4.1 计数 73→75（退役 app.pickFolder 序号 74→76）；D-IPC-13 决策、INV-6、UpdateCheckState 值对象；§4.4.3 settings 视图 +autoCheckUpdates（缺省 true）；§4.5 event.settings 触发场景扩含；§3.4 出站查询规约 + 两枚举；§5.1 CLI `update` 子命令契约 + 检查更新测试要求 11 项；§6 变更摘要含下游受影响处清单 6 项 |
| D3 | `api/linux-client/api-linux-client.md` v1.1 | 引用同步：上游 v1.2 计数 73→75、§1.1/§4.1/§5.1 三处、传输层零变更声明 |
| 共享 | `01-solution/common-spec/enum-pool.md` | client-framework 节登记 `app.updateCheckStatus`（upToDate/updateAvailable/unknown/failed）、`app.updateCheckTrigger`（manual/auto） |
| D4 | `interaction/local-developer/client-framework/client-framework.md` **v1.5** | §3 自动检查触发（握手后延迟 5s、trigger=auto、失败静默、每次运行至多一次）与 rail「关于」项红点（InfoBadge Dot、出现/消失时机、ShellViewModel 计算属性）；§12 设置页第 6 条自动检查开关；§13 关于页顶部提示条/检查按钮/五态文案/打开发布页 + x:Bind 扁平化 VM 要求；头表 Action 事实源计数 75 |
| D4 | `interaction/local-developer/linux-client/linux-client.md` v1.2 | 与 WinUI3 v1.5 等价：§3/§12/§13 同款语义，A-11 备案（8px Ellipse 承载红点，Avalonia 无 InfoBadge） |
| 索引 | `workspace/INDEX.md` | pipeline 新增 `client-framework-update-d0` 条目；两模块 requirement/api/interaction note 追加增量说明（gates 未动，本次 Gate 后由门控写回） |

## 一、G1-01~G1-11 逐项判定

| 编号 | 检查项 | 结果 | 依据（本次实查） |
|------|--------|------|------|
| G1-01 | 架构文档是否与模块设计一致 | ✅ | AA v1.2 P-02-05（触发与展示）↔ P-04 更新检查引擎（查询/比较/窗口/状态持有，GC-01 与 CLI 共用）↔ D-IPC-13 七项子决策同源；P-03 `update` 子命令（进程内直调、纯 JSON）↔ 契约 §5.1 CLI 行一致；BA L4「检查更新」/FL P-02-05 三菜单/P-03 一菜单与 PRD FR-P02-05/FR-P03-03 一一对应；linux-client 侧 AA 2.1.2.5 显式声明「只触发与展示，规则在共用 Go 服务」（产品纪律 4），与 Windows 侧等价 |
| G1-02 | PRD 是否覆盖所有业务场景和角色 | ✅ | 角色唯一（本机开发者）；FR-P02-05 七个子项覆盖 D0 §3 五项决策全部场景（手动/自动/提示/打开/开关/比较口径/只读），验收行覆盖红点出现与消失、关闭开关即清、断网/限流/畸形响应、窗口内不联网；E-11 覆盖异常；FR-P03-03 覆盖 CLI 场景；边界（不下载/不安装/无忽略版本/无预发布通道/无可配置源/无托盘）与 D0 §4 一致 |
| G1-03 | API 设计是否完整（请求/响应/错误码） | ✅ | §4.4.2b 两方法 params/result 逐字段表齐备（含可空性与 failed/unknown 时的 null 约定）、副作用/幂等/取消/超时行为/开关门禁/触发纪律/复核规则齐备；错误面=仅 -32602（INVALID_REQUEST），检查失败走业务结果 status=failed + 人话 message，**无新增稳定码（GC-15 一致，见断言⑤）**；§5.1 CLI 子命令契约（stdout/stderr/退出码 0/2/5、3/4/6 不使用）齐备；测试要求 11 项含注入点与环境隔离 |
| G1-04 | 交互设计是否覆盖新增页面元素 | ✅ | 红点（rail 按钮右上 InfoBadge，任何页面可见=D0 决策 5）、提示条（InfoBar Info、可关闭、重启恢复）、检查按钮（防抖+进行中禁用+ProgressRing）、五态呈现表、设置开关区块，两端各就各位；「不改壳层结构」守住——红点为按钮附加物非结构性改动；unknown 双文案、failed 直显 message 并保留重试 |
| G1-05 | API 字段与交互规格字段是否对齐 | ✅ | PageSpec↔契约逐字段比对：§12 开关初值=settings.get 新增 `autoCheckUpdates` 字段、写入={enabled, expectedRevision} 与契约 params 一致；§13 文案插值字段 latestVersion/publishedAt/currentVersion/message/releaseUrl 与 §4.4.2b result 字段名逐一相同；status 四取值与池定义一致；fromCache/checkedAt 不进 UI（无对应文案，合理）；「打开发布页」绑定 app.open(kind=repo, target=releaseUrl)、releaseUrl=null 按钮不出现——与契约「仅 updateAvailable 保证有值」一致 |
| G1-06 | 状态机定义是否完整 | ✅ | PRD §7.4 ↔ domain-model §3.1 ↔ PageSpec §13 状态表三处同构：未检查/检查中（UI 态，不持久化，domain-model §1 已过滤）→ 四终态持久化进 UpdateCheckState；任一终态可再查；updateAvailable→追平复核→upToDate（INV-6）三处均载；「未检查/检查中是 UI 过程态、不是实体生命周期」分类口径显式（不误立聚合根） |
| G1-07 | 枚举定义统一且无冲突 | ✅ | `app.updateCheckStatus`/`app.updateCheckTrigger` 已登记枚举池 client-framework 节，取值（upToDate/updateAvailable/unknown/failed；manual/auto）与契约 §4.4.2b、两端 PageSpec 引用逐一相同；grep common-spec 无重复定义（updateCheck 仅此 2 行）；池条目注明事实源=§4.4.2b 与登记日期，符合池「先登记后引用」约定 |
| G1-08 | 接口命名符合规范（按 RPC 映射口径） | ✅ | 契约形态为本地 IPC JSON-RPC，HTTP 三段式不适用（沿首轮口径）；新方法名 `app.checkUpdate`/`settings.setUpdateCheck` 遵守「点分命名空间 + 动作词居末 + camelCase」既有惯例（同 app.info/app.open、settings.setTheme）；CLI 子命令名 `update` 与既有 top-level 命令表形态一致 |
| G1-09 | 设计文档 changelog 已填写 | ✅（带 I-1） | 16 份被改文档更新记录全部追加本次条目，版本号与文档头表同步（契约 v1.2、BA v1.1、AA v1.2、FL v1.1、PRD v1.1、DM v1.1、PageSpec v1.5；linux-client 六文档 v1.1/v1.2）；GL-001a 全过（头表日期=最新条目日期=2026-12-25）；枚举池两行带日期标注（池无 changelog 惯例）；D0 报告无 changelog 与既有 D0 模板一致。**I-1：PageSpec v1.5 行插在 v1.0 与 v1.1 之间破坏日期升序（内容完整，仅排版）** |
| G1-10 | 状态索引已更新 | ✅ | INDEX.md 两模块 requirement/api/interaction note 增量追加、pipeline 新增 client-framework-update-d0 条目，均符合 §4 schema 行形态；gates 未动（本次由 Gate 写回）；`engine-cli check` 首跑 11 pass / 0 warn / 0 fail（C-10 读 profile 树旧副本 14 模块——gate1-linux-client-2026-12-12 W4 既有分歧，非本次引入） |
| G1-11 | 跨阶段模型一致性 | ✅（带 I-2/I-3） | PRD 值对象（LatestRelease{version,releaseUrl,publishedAt}）↔ 领域模型三值对象 ↔ 契约 result 字段（latestVersion/releaseUrl/publishedAt）↔ PageSpec 状态表四处一致；状态五态四处一致（见 G1-06）；linux-client 对上游的引用计数 73→75 在 PRD FR-LNX-04、api 文档头表/§1.1/§4.1/§5.1、AA 附录C 五处同步；PageSpec 新增 Action（app.checkUpdate/settings.setUpdateCheck）均在契约 §4.4.2b 有定义，零臆造。**I-2：契约 §6 下游清单 ③「两端 Core 测试 OpCatalogTests」——Linux 侧实无该测试文件；I-3：契约 result 的 fromCache 字段未进领域模型值对象（响应元数据，可接受）** |

**G1 判定**：11/11 全过、无 CRITICAL；建议项见 §三。

## 二、设计断言核实结果（独立到代码实读，14 项）

| # | 设计断言 | 结论 | 依据 |
|---|---------|------|------|
| 1 | `app.open` 白名单放行契约 releaseUrl 形态 | **属实** | `internal/ipc/helpers.go:171-196` openClientTarget：kind=repo 要求 https + host=github.com + path 前缀 `/xyztony999/dev-toolbox`；`https://github.com/xyztony999/dev-toolbox/releases/tag/vX.Y.Z` 的 path 命中前缀→放行；`internal/ipc/methods_project.go:93-105` handleAppOpen 解码 kind/target 后调用之，confirm 不要求（契约 app.open 行 confirm=白名单守卫，一致）。（附注：前缀匹配无尾斜杠边界，`/xyztony999/dev-toolbox-xxx` 亦命中——沿承 desktop.go:1059-1084 的既有形态，非本次引入，列观察 I-9 不判级） |
| 2 | 设置模型与乐观锁；同文件后快照导出不受影响 | **属实** | `internal/clientsettings/model.go:48-54` Settings={Schema,Revision,Theme,CustomAccent,Snapshots}（autoCheckUpdates/updateCheck 为待增字段，B 阶段落码）；`store.go:100-130` writeSettings=CreateTemp+Chmod 0600+Sync+Rename（原子替换）、`store.go:77-98` lock=O_EXCL 锁文件 10s 超时 50ms 轮询；**快照导出**：`snapshot.go:16-45` ExportSnapshot 只取 Theme/CustomAccent/Requirements 显式字段，Snapshot 结构（model.go:58-66）与 digest（:182-194 固定 payload 结构体）均不含新增字段→**updateCheck 状态不会被导出**；**快照导入**：`snapshot.go:99,132-144` ImportSnapshot 走 readSettings→改 Theme/CustomAccent/Revision/Snapshots→writeSettings(current) 全结构回写→只要新字段进 Settings 结构即被原样保留，**不会被覆盖或清掉**。设计「设置键与状态区块进 clientsettings.Settings」的实现路径恰是保住状态的前提，自洽 |
| 3 | event.settings 通知真实存在 | **属实** | `internal/ipc/events.go:74-82` Hub.PublishSettings(params={revision}，droppable=false)；发布方=`methods_settings.go:40,61,77,122`（setTheme/addSourceProject/removeSourceProject/importSnapshot 四处理器）；settings.setUpdateCheck 沿同一模式发布与既有写方法一致；`protocol.go:143-148` NotifySettings 常量在 |
| 4 | ServiceVersion 与 CLI 出口约定 | **属实** | `internal/ipc/protocol.go:47` ServiceVersion="0.2.1"（app.info version 同源，helpers.go:57）——契约 currentVersion=「当下服务版本同源」成立；`cmd/dev-toolbox/project.go:15-44` run() 命令表（runtime/git/session/settings/serve/ssh/mcp/project，无 update——新增子命令落点清晰）；stdout 纯 JSON=output()（:180-187 json.Encoder→os.Stdout）；诊断走 stderr=usage()/report()；退出码 0 成功、2=usage（:189-192）、3 取消/4 扫描权限类/5 其他（scanExitCode :169-178、report :194-207 默认 5）→契约 `update` 退出码 0/2/5、3/4/6 不使用与现状一致（**GC-16 合规**）；CLI 现状即进程内直调（run() 直接调 project/clientsettings 包），`update` 同路径成立 |
| 5 | 无新增稳定码、失败走业务结果；-32602 一致 | **属实** | GC-15=「新增错误码先登记契约再进代码」——设计不新增码，无登记义务，检查失败作为 status=failed 业务结果返回，规避新码且不掩盖部分失败语义（无部分失败场景）；参数无效：`internal/ipc/dispatch.go:22-31` decodeParams 失败→`&RPCError{Code:-32602, Data.code=INVALID_REQUEST}`，与契约 §4.4.2b「其他值 → -32602，data.code=INVALID_REQUEST」逐字一致 |
| 6 | 测试不访问真实网络、注入点写清 | **属实** | 契约 §5.1 检查更新测试要求：出站 HTTP 走**可注入 base URL**（本地测试服务器模拟 GitHub）——注入点已点名；环境隔离列出 HOME/USERPROFILE/APPDATA/DEVTOOLBOX_SETTINGS（该 env 覆盖点真实存在：`store.go:22-25`）；11 项场景（有更新/已最新/预发布草稿排除/限流/超时/畸形/404/窗口命中不联网/追平复核/开关与乐观锁/CLI stdout 与退出码）覆盖 GC-05 与产品纪律 9 |
| 7 | Op.All 顺序约束与设计 §6 说法 | **属实（措辞一处过宽，I-2）** | `clients/windows/src/DevToolbox.Client.Core/Rpc/Operations.cs`：Op.All 前 73 项=client-framework（service 4+settings 7+project 7+app 2+runtime 13+legacy 3+git 35+session 2=73），后 26 项=ssh.*；`clients/windows/tests/DevToolbox.Client.Core.Tests/OpCatalogTests.cs:26` 断言 `Op.All[Count-ssh.Length-1]==Op.SessionOpen`（session.open 紧邻 ssh 块）——契约 §6 下游 ③「新方法落位后需同步调整该断言」的判断准确（无论按域插入还是尾部追加，该断言都会失效需改）；Linux 侧 `clients/linux/src/.../Operations.cs:134-164` 有同构 Op.All 但 **tests 目录无 OpCatalogTests**，「两端 Core 测试」措辞过宽（实际仅 Windows 需调整，无遗漏风险） |
| 8 | D0 五项决策与九条规则完整承接；六处细化不冲突 | **属实（W-1 一处 §6 偏离待确认）** | 五项决策逐项对上（触发=手动+每日至多一次自动→D-IPC-13①/PageSpec §3；默认开可关→autoCheckUpdates 缺省 true+setUpdateCheck；提示+打开不下载安装→FR-P02-05①③⑤；范围=两端+CLI→两端 PageSpec+§5.1；形态=红点+提示条不改壳→PageSpec §3/§13）；九条规则逐条对上（只读→契约作用域行；24h 窗口→规则 11/D-IPC-13①；关闭即无请求→开关门禁「不做任何出站请求」；自动失败静默→PageSpec §3「其余状态静默」；semver 比较/非 semver→unknown；app.open 白名单复用→断言 1；无忽略版本→PRD 规则 16；CLI 纯 JSON→规则 17/§5.1；如实显示→规则 18/unknown/failed message）。设计自标六处细化逐项判定：①手动结果也写入状态并计入窗口——不违反 D0 规则 2（「每 24 小时最多一次」仍成立，锚点统一为「上次检查」只会少联网不会多联网），与 D0 §5「上次自动检查的时间与结果」字面有出入但属设计裁定权限（D0 §8.1），**接受**；②窗口内版本追平复核（INV-6）——实现 D0 §5「追平→已是最新」流转的更及时形态，无冲突，**接受**；③update 进程内直调且无子动作——与 D0 §2 概念匹配行（进程内直调应用服务）及现状一致，**接受**；④设置与状态同放 settings.json——D0 §8.2「进现有状态文件、不新建配置文件」可满足，断言 2 已证导出/导入不伤状态，domain-model §5 有显式备案，**接受**；⑤404 归入 unknown——符合 D0 规则 9（不猜有更新/不显示 latest），但 D0 §6「取不到版本时退回发布列表页」的按钮级行为未承接（见 W-1），**接受语义、偏离需用户知悉**；⑥linux-client prd.md 补建「更新记录」节——修复该文件缺失 changelog 的既有缺口，**接受** |
| 9 | 枚举登记（G1-07） | **属实** | 见 G1-07 行：两枚举池内有定义、取值一致、无重复；契约引用的其余枚举（ipc.*、client.themeMode 等）本轮未动沿用首轮结论 |
| 10 | 更新记录与头表同步（G1-09） | **属实（I-1 排版）** | 见 G1-09 行：16 文档 changelog+头表逐份核对同步 |
| 11 | INDEX 写回与 check（G1-10） | **属实** | 见 G1-10 行；`engine-cli check` 实跑汇总=「11 pass / 0 warn / 0 fail → 判定: PASS」 |
| 12 | 两端新增文案符合 ER-04 | **属实** | 逐句审：正在检查更新…／已是最新版本（{currentVersion}）。／发现新版本 {latestVersion}，发布于 {publishedAt 日期}。＋「打开发布页」／当前版本不是正式版本号，没法判断有没有更新。／GitHub 上还没有可查询的发布版本。／没能连上 GitHub，请检查网络后重试。／GitHub 暂时限制了访问次数，请一小时后再试。／设置项说明「每天最多检查一次，只读取发布信息，不上传任何数据。」——全部直白、说清结果与下一步；无感叹号堆叠、无空洞夸赞、无系统腔；与 D0 §8.4 起点文案一致或等价 |
| 13 | 跨阶段一致性（G1-11） | **属实（I-2/I-3）** | 见 G1-11 行 |
| 14 | 规则合规（产品纪律/栈规则） | **属实** | 产品纪律 4（规则单一来源在 Go 服务，两端只触发与展示）——AA/PRD/领域模型三处显式；纪律 9（测试隔离）——契约测试要求；GC-01/04/05/15/16 见断言 2/4/5/6；WU-02（新增页面操作先在契约定位方法）——两新方法先进契约 §4.4.2b 再进 PageSpec Action，Action 事实源头表计数同步；WU-03（DTO 进 Core Models）——PageSpec §13/§13(Linux) 显式要求 CheckUpdateResult 进 Core Models；WU-04（x:Bind 纪律）——PageSpec §3 红点经 ShellViewModel `AboutBadgeVisible` 计算属性、§13 列明七项 VM 计算属性并禁函数绑定/可空深路径/Run x:Bind，已转化为对 ViewModel 的明确要求；WU-09 长时操作纪律不适用（checkUpdate 非长时） |

## 三、建议项清单（WARN，待用户确认后进 B/F）

| # | 位置 | 问题 | 建议修法 |
|---|------|------|---------|
| W-1 | 契约 §4.4.2b result.releaseUrl 行 + PageSpec v1.5 §13 unknown 行 ↔ D0 §6 第 4 行 | D0 §6 默认做法「发布页地址……取不到版本时退回发布列表页」未被设计承接为按钮行为：unknown/failed 时 releaseUrl=null、按钮不出现。列表页入口由既有「Releases」linkish 项承接（固定打开发布列表页），功能无缺失，且「提示的版本与打开的页面一致」的初衷反而更严谨（unknown 态本无版本号可提示）。但 §6 是用户保留改判权的未确认默认，偏离须点出 | 三选一请用户裁定：(a) 维持设计现状（推荐——列表页入口既有，unknown 无版本可打开）；(b) unknown 态提示条附「查看发布列表」次按钮（app.open kind=repo + 列表页 URL，白名单天然放行）；(c) 恢复 D0 默认原文案。裁定后在契约 §4.4.2b 加一行备案 |
| W-2 | 契约 §4.4.2b 开关门禁行 + PageSpec v1.5/§12(Linux) §13 unknown 文案表 | unknown 的语义现覆盖三种子情形：①当前版本非合法 semver；②发布源尚无正式版；③auto 触发+开关关闭+无缓存（message=「自动检查已关闭」）。两端 PageSpec unknown 文案表只列 ①② 两种 message——③ 在 auto 静默路径下 UI 不可达，但字段映射表不完整，B 阶段照表实现时会漏一类 | PageSpec §13 unknown 行补第三可选 message（直显兜底），或加一句「message 语义不在表内时一律直显服务端 message 不包装」；契约侧可在 unknown 语义行把三子情形列全 |

## 四、观察项（INFO，不阻塞）

| # | 位置 | 内容 |
|---|------|------|
| I-1 | `interaction/.../client-framework.md` :245-251 | PageSpec changelog v1.5 行插在 v1.0 与 v1.1 之间，破坏原表日期升序（12-10→12-25→12-11×3→12-11）；内容完整不违反 G1-09，建议挪到表尾或统一最新在上 |
| I-2 | 契约 §6 变更摘要下游 ③ | 「两端 Core 测试 OpCatalogTests 的落位断言」——实查仅 Windows 侧有 OpCatalogTests.cs（断言 session.open 紧邻 ssh 块，需随增量调整属实）；Linux 侧有 Op.All 无对应测试，无需调整。建议 B 阶段按「仅 Windows」执行，契约文字不必回改 |
| I-3 | 契约 §4.4.2b result ↔ 领域模型 §3 | fromCache 为每次响应的缓存标志，未进 UpdateCheckResult 值对象字段表；语义上属响应元数据而非持久化结果，可接受，建议领域模型补一句备注防 B 阶段对不齐 |
| I-4 | 契约 §4.4.2b settings.setUpdateCheck params | expectedRevision 标必填（uint64*），但既有 settings 写方法家族（setTheme/importSnapshot，theme.go:60/store.go:103）语义是 0=跳过冲突检查，且 uint64 缺参解码即 0，「必填」在 wire 层不可强制。建议 B 阶段二择一：显式校验非 0，或沿家族 0-skip 语义并在契约注明 |
| I-5 | 契约 §4.4.2b unknown 语义行 | 触发条件未显式含「最新 tag 本身非合法语义化版本」（D0 规则 9「解析不了」精神已覆盖）；建议补一短语 |
| I-6 | 契约 §3.4 配置项 | 发布源写「最新正式版端点（常量）」但未落字面 URL（api.github.com/repos/xyztony999/dev-toolbox/releases/latest，语义=预发布与草稿天然排除）；由仓库可唯一推导，建议 B1 前在契约补字面值防两处实现不一致 |
| I-7 | 契约 §4.4.2b 触发纪律行 | 「auto 仅由 clientKind=client 桌面出口调用」为文档纪律，服务端不强制（24h 窗口已兜底限频）；服务端已有 clientKind 通道（events.go:86），B 阶段可酌情加防呆或维持纪律 |
| I-8 | 契约 §4.4.2b 开关门禁 | message「自动检查已关闭」对 auto 调用方偏简；auto 结果静默故 UI 不可达，可选优化为「自动检查已关闭；可在关于页手动检查更新」 |

## 五、设计未覆盖、建议 B1 前顺手定下（不构成 WARN）

- 更新检查引擎的 Go 落位包名（internal/ipc 内挂 handlers，或独立 internal/updatecheck 供 CLI 进程内直调复用）——AA P-04 已定性「平台能力非业务规则」，包名属 B1 任务分解事项。
- 并发 manual 检查（GUI+CLI 同时）会各自出站请求后写状态：文件锁串行化、后者覆盖前者，契约「幂等」已涵盖，无状态损坏风险，无需预设计。

## 六、判定与门控语义

- **判定：WARN**（engine-rules §四：无 CRITICAL → 不构成 FAIL；列出建议项，用户确认后继续，不回退已完成阶段）。
- W-1 是对 D0 §6 未确认默认的一处偏离确认（功能无缺失）；W-2 是文案映射表补全（一行级）。其余 I-1~I-9 为观察与 B 阶段执行提示。
- 确认记录（2026-12-25，主会话转达，用户逐项确认）：
  - **W-1 维持现状**：unknown / failed 时不出现「打开发布页」按钮，发布列表页入口由关于页既有「Releases」链接承接；裁定已备案进契约 §4.4.2b（发布页裁定一行）。
  - **W-2 采纳「补一行加兜底」**：两端 PageSpec §13 无法判断补「自动检查已关闭，可在关于页手动检查」情形，并写明表外 message 一律直显服务端原文；契约 unknown 触发条件同步列全四种情形。
  - **设计子代理标注的六处细化全部认可**：手动检查结果也写入状态并计入 24 小时窗口；窗口内版本追平即按 upToDate 返回并清红点；CLI `update` 进程内直调且无子动作；开关与上次检查记录同放 settings.json；404（尚无发布）归入 unknown；linux-client PRD 补建「更新记录」节。
  - **INFO 处置**：I-1 PageSpec 更新记录已按版本升序重排；I-2 契约措辞改为仅 Windows 侧有 OpCatalogTests；I-3 领域模型补 fromCache 备注；I-4 契约明确 expectedRevision 可省或为 0 = 不做乐观锁校验（沿既有 settings 写方法家族语义）；I-5 契约 unknown 触发条件列全；I-6 契约 §3.4 落发布源字面 URL 与测试注入要求；I-7 维持文档纪律，服务端不加防呆（24 小时窗口已兜底）；I-8 文案改为「自动检查已关闭，可在关于页手动检查」；I-9 沿承既有白名单形态，不在本次范围。
  - **结论**：WARN 经用户确认后关闭，进入 B/F。
- 状态写回：client-framework 与 linux-client 的 gates.gate1.note 追加本次复检结论，status 维持 pass（WARN 以 pass + note 承载，schema 无 warn 档）；stage 状态不动；linux-client 的 backend/gate2 不动。

## 七、检查执行记录

1. 绑定第 0 步：读 `.claude/settings.json`（ACTIVE_PROFILE=dev-toolbox，ACTIVE_STACKS=go-core,windows-winui3）、三份 profile.yaml、engine-rules、product/go-core/winui3 三份规则、validation SKILL.md Gate 1 节、pipeline-definition §2/§7.3。
2. D0 全文 + 16 份被改文档 `git diff` 逐行 + 契约 §4.4.1/§4.4.2b/§4.4.3/§4.5/§5.1/§6 完整章节实读。
3. 代码独立核实 14 项：helpers.go（openClientTarget/settingsView/clientInfo）、methods_project.go（handleAppOpen）、methods_settings.go（四处理器+PublishSettings）、events.go（PublishSettings/HasClientSubscriber）、protocol.go（ServiceVersion/稳定码表/toRPCError）、dispatch.go（decodeParams -32602）、handlers.go（98 注册项实数：72 客户端框架+26 ssh）、clientsettings 五文件（Settings/Snapshot/ExportSnapshot/ImportSnapshot/SetTheme/store 原子写+锁）、cmd/dev-toolbox（main/project 命令表、output/usage/report 退出码）、serve.go:13、两端 Operations.cs 与 OpCatalogTests.cs、两端 README「73」引用位、枚举池全文。
4. G1-05/G1-11 字段核对：契约 §4.4.2b result 八字段 ↔ 两端 PageSpec 文案插值与绑定逐一比对；新 Action 集合={app.checkUpdate, settings.setUpdateCheck} 两端一致、零臆造。
5. `engine-cli check` 门控前实跑：11 pass / 0 warn / 0 fail → PASS（C-10 读 profile 树旧副本 14 模块条目，为 gate1-linux-client-2026-12-12 W4 既有分歧，本次未变化）。

## 更新记录

| 版本 | 日期 | 更新说明 |
|------|------|---------|
| v1.0 | 2026-12-25 | 初版：检查更新增量复检（契约 v1.2 / PageSpec v1.5 / linux-client 同步），G1-01~G1-11 全过、14 项代码断言核实、2 WARN + 9 INFO，判定 WARN |
| v1.1 | 2026-12-25 | 补记用户确认记录（§六）：W-1 维持现状、W-2 采纳、六处设计细化认可、INFO 处置；WARN 关闭 |
