# DevToolbox 客户端框架 交互设计规格（PageSpec · WinUI3）

| 属性 | 值 |
|------|-----|
| 版本 | v1.7 |
| 状态 | 草稿 |
| 最后更新 | 2026-12-25 |
| 模块 / 域 | client-framework / platform |
| 用户类型 | 本机开发者（唯一；目录 `local-developer` 为其 slug，映射裁定见 §2 确认项 1） |
| UI 技术 | WinUI3 XAML 原生控件、NavigationView 导航、ResourceDictionary 主题（非 Web 组件） |
| Action 事实源 | `workspace/02-detailed/api/client-framework/api-client-framework.md` §4.4（75 方法 + 2 通知；v1.5 增量起含检查更新两方法 app.checkUpdate / settings.setUpdateCheck） |
| 等价基线 | `frontend/src/` 14 个 .vue 视图 + `internal/desktop/desktop.go` 桥接操作 |

## 0. 组件映射表（WinUI3 等价映射）

> D4 分册的组件映射适用于 vue3-engine 栈；WinUI3 栈 profile 尚未建档（AA 附录D 治理项）。本表为本模块的**事实等价映射**（D4 裁定），winui3 栈资产建档后转正为栈规约。

| 抽象组件 | WinUI3 承载控件 | 备注 |
|---------|----------------|------|
| 应用壳/导航 | `NavigationView`（Left 模式）+ `Frame` | 五导航区， PaneDisplayMode=LeftCollapsed |
| 窗口标题栏 | `TitleBar`（WinAppSDK）/系统默认 | 自绘标题栏（旧 WindowControls.vue）退役 |
| 模态对话框 | `ContentDialog` | 替代旧自绘 dialog 与 preview-sheet 浮层 |
| 行内通知 | `InfoBar`（Severity/Error-Warning-Info-Success） | 替代旧 page-alert |
| 表单输入 | `TextBox` / `PasswordBox`（RevealButtonHidden） / `NumberBox` / `ComboBox` / `ToggleSwitch` / `CalendarDatePicker` | 字段绑定见各页 |
| 列表 | `ListView` / `GridView`；表格型数据用 CommunityToolkit `DataGrid` | 仓库/远程/凭据清单用 DataGrid |
| 分组折叠 | `Expander`；页签 `TabView`；向导区 `Pivot` | 按页标注 |
| 进度 | 不确定=`ProgressRing`；确定=`ProgressBar`（Value=receivedBytes/totalBytes） | 长时操作 |
| 命令区 | `CommandBar` + `AppBarButton`；ProjectsPage 例外用「常驻按钮 + MenuFlyout」（v1.2，island ∞ 约束下 CommandBar 溢出计算产生 Infinity 排布，见 §4 备案） | 页顶右侧，对齐 D4 按钮区规则 |
| 空状态 | `InfoBar`（Info）+ 引导按钮文案 | 文案见各页 |
| 确认选择器 | `ContentDialog`（主按钮=动作文字，非"确定"） | confirm 参数配对 |
| 文件/目录选择 | `Windows.Storage.Pickers.FolderPicker` / `FileSavePicker` | 替代 app.pickFolder（已退役） |
| 品牌/图标 | `UserControl`（BrandMark、RuntimeMark 复刻） | 纯展示 |
| 主题 | `RequestedTheme` + `ThemeDictionaries`（Light/Default=深色）+ accent 资源覆盖 | §13 主题语义 |

## 1. 模块元信息（FX 第 1 节）

| 项 | 值 |
|----|-----|
| 模块编码 | client-framework（platform 域） |
| App | DevToolbox Desktop（WinUI3，单窗口） |
| 业务类型 | 工具类（无业务单据状态机；页面均为 config/hybrid，无审批流） |
| 页面清单 | 壳 + 9 页 + 3 内嵌区/对话框（§4~§13），覆盖旧 14 视图 |
| 页面类型标记 | ProjectsPage/RuntimeSettingsPage/RuntimeInstallPage/GitIdentityPage=hybrid；SessionManagerPage/SettingsPage/AboutPage=config；ProfileEditor=Dialog；KeygenPanel/RemoteManager/ChangeTable=内嵌区 |

## 2. 七项交互确认（裁定记录）

> 本流水线无交互式用户在场；以下七项按"API 文档 + 旧视图实现事实"逐项裁定，分歧点显式列出备审（沿 D1~D3 裁定惯例）。

| # | 确认项 | 裁定 | 依据 |
|---|--------|------|------|
| 1 | 模块元信息 | 见 §1；usertype 目录用 slug `local-developer`（中文目录名在 CI/工具链易出编码问题） | FL 用户类型唯一 |
| 2 | 查询条件 | 无服务端分页查询（本机数据量级小）；列表过滤为客户端本地过滤（如项目名/仓库路径 contains，沿承 App.vue:249-264 前端 filter） | 契约无 list 分页参数 |
| 3 | 表格列 | 各页列定义=契约响应字段直出，顺序沿旧视图（见各页）；无服务端排序，DataGrid 本地排序 | 旧视图实现 |
| 4 | operList | 无后端 operList；按钮全集由本 PageSpec 固定，可见性由**页面状态计算**（加载中/进行中任务/选定项），破坏性动作一律二次确认（ContentDialog）→ 调用带 `confirm:true` | 契约 §3.1 权限守卫 |
| 5 | 表单分组 | <5 字段用 ContentDialog（ProfileEditor、快照导入、凭据写入），≥5 字段独立页（档案编辑若展开 customKv/insteadOf 则独立页） | D4 表单类型规则 |
| 6 | 详情 Card | 项目详情=四 Tab（概览/仓库/模块/问题，沿旧 App.vue:236 detailTab）；会话预览=只读环境卡 | 旧视图事实 |
| 7 | hybrid/code 覆盖 | 四页 hybrid（多区块组合）；无 code 型页面（无画布/拖拽/实时试算） | 各页结构 |

## 3. 壳（SHELL：MainWindow）

**等价关系**：承载旧 `App.vue`（壳/导航/F5 与右键拦截——拦截随 WebView 退役删除）、`WindowControls.vue`（退役，原生 TitleBar 取代）、`BrandMark.vue`（保留为 pane 头部 UserControl）、`desktop.go` frame_windows/dialog_windows 自绘补丁（退役）。

- 布局（v1.3 修订，1:1 移植旧 App.vue/style.css）：`Window` → chrome-bar 40px（BrandMark + wordmark + 分隔 + 当前位置，`SetTitleBar` 拖拽区）→ workbench 横向 `Grid`[rail 68px 固定列 + stage `*` 列]，rail=5 个 `Button`（`DtRailButton`：52 高、图标在上文字在下、圆角 6；上部 项目/运行时/Git，spacer，下部 设置/关于；选中态=rail-on 底色 + accent-strong 文字 + 左侧 2px accent 竖条），stage=`Frame` 直接承载页面。**不用 NavigationView**：其 pane 内容区产生菜单与内容间的多余空槽（用户反馈的异常 gap），且内容区以 ∞ 约束测量子元素——是改窗口尺寸后内容折出窗口的根因（实测 Frame.ActualWidth 冻结在首次布局值，钉扎/Canvas/MaxWidth 钳制均无效）。时序对照旧客户端：先完成 service.hello 握手再进项目页。实测 @1069/@1280/@1920 三档缩放：项目页双列随窗口收缩、长文本换行、命令区完整、padding 对称，无内容折出。
- 启动接入：启动即显示接入层（`ProgressRing` + 文案"正在连接 DevToolbox 服务…"）；`service.hello` 成功→进入项目页；失败→`InfoBar`(Error) 文案"DevToolbox 服务没有启动起来。点重试再连接一次。" + `Button`"重试"（重新 hello）。
- 单实例：第二次启动不产生新窗口，激活并前置既有窗口（进程互斥，PRD FR-P02-01）。
- 保活：后台 `DispatcherTimer` 每 15s `service.ping`；断开→全局 `InfoBar`(Error)"与服务的连接断了。正在重连…"，重连成功自动消失。
- **自动检查更新触发（v1.5 增量，D0 检查更新报告 §6）**：`service.hello` 成功后延迟 5 秒发起一次 `app.checkUpdate`（trigger=auto）——不阻塞界面（后台异步），每次运行至多触发一次，断线重连不重复触发；结果只驱动壳层状态：`status=updateAvailable` 时点亮 rail「关于」项红点（见下），其余状态（含 failed/unknown）**静默**，不弹提示、不改界面其他部分。客户端不复制窗口与开关判定：24 小时窗口、`autoCheckUpdates=false` 时的无请求门禁都在服务端（契约 §4.4.2b 开关门禁），客户端照常调用、按返回结果驱动 UI（关闭自动检查时调用返回缓存/说明，天然静默）。
- **rail「关于」项红点（v1.5 增量）**：呈现为 rail 按钮右上角的 `InfoBadge`（Dot 模式，accent 色，`AutomationProperties.Name` 不变）；**出现**：本次运行内任一检查结果 `status=updateAvailable`（自动或关于页手动）；**消失**：①设置页关闭「启动后自动检查更新」（`settings.setUpdateCheck` enabled=false 成功后本出口立即清除；其他出口经 `event.settings` 同步清除）；②检查结果 `status=upToDate`（升级追平后的下一次检查）。**清除只发生在「关闭」这个动作上**（2026-12-25 Gate 2 W-1 用户裁定）：即开关从开到关的那一次迁移——本出口的关闭动作与其他出口经 `event.settings` 到达的关闭都算；开关处于关闭期间，手动检查点亮的红点与提示条保留到下一次 `upToDate`，不会因为之后的设置同步（如改主题）被抹掉。红点不提供手动清除（提示条可关、红点保留）；服务断连时保留最后已知状态。红点状态由 ShellViewModel 持有（`ObservableProperty` 布尔量，rail 按钮绑定其计算属性 `AboutBadgeVisible`——x:Bind 禁函数绑定，可空深路径经 VM 计算属性扁平化，WU-04）。实现事实（v1.6）：`InfoBadge` 悬浮在 rail 按钮外层 `Grid` 的右上角（不进按钮内容树，选中态处理下钻一层取按钮）；不设 Value/Icon 时它的默认样式就是圆点形态，不要再给它指定主题样式键——WinUI 只有 `DefaultInfoBadgeStyle`、`InformationalDotInfoBadgeStyle` 这类带 `Style` 后缀的键，并不存在 `DotInfoBadge`；主题资源键在编译期不校验，缺失时主窗口加载即崩（实现期实测发现并修正）。
- 主题切换：`settings.get` 读取后应用 RequestedTheme/accent（§13）；`event.settings` 订阅→收到即重拉 `settings.get` 同步（其他出口改的设置这里也跟着变；v1.5 起自动检查开关变更同样经此通道同步红点状态）。
- 窗口生命周期：关闭即退出客户端进程；服务按空闲策略自行退出，运行中的会话终端不受影响（INV-3，呈现层无提示义务）。
- 键盘：Tab 焦点顺序=导航→页内容→命令区；`NavigationView` 支持方向键。

## 4. ProjectsPage（hybrid · 旧 App.vue 项目主视图 + preview-sheet）

**等价关系**：旧项目视图内嵌于 App.vue 无独立文件（AA 附录B #1）；preview-sheet 浮层→`ContentDialog`；`ChangeTable.vue` 复用于本页仓库变更与 Git 页。

- 布局：`Grid` 两列——左 `ListView`（已登记项目，项模板=displayName + scanStatus 徽标 InfoBadge）；右 `TabView` 四页签（概览/仓库/模块/问题，沿旧 detailTab）。
- 顶栏：主操作按钮常驻 + 「更多」MenuFlyout（v1.2 修订，原实现为 5 按钮横排 StackPanel；不采 CommandBar——其动态溢出计算在 island ∞ 约束下产生 Infinity 排布，窄窗实测按钮消失）：常驻=扫描登记（FolderPicker→scanPreview，主操作）、重新扫描（project.rescan）；MenuFlyout=会话（导航入口）、移除（project.unregister，二次确认）、打开目录（app.open kind=config）。裁定依据：island 布局引擎按自然宽度排布且约束不传导（工具链缺陷，2026-12-11 实测备案），命令区收纳后自然宽度恒小于窗口宽度；用户确认方案 A+B（2026-12-11 /pipeline 增量）。
- 字段绑定（概览 Tab）：displayName/rootPath/scanStatus（ScanStatus 徽标：complete=Success、partial=Warning，沿用旧语义）/createdAt/lastScanAt/revision/binding；问题 Tab=issues[]（ScanIssue）。
- 仓库/模块 Tab：DataGrid 列=repositories[]{path,…}/modules[]{relativePath,…}；本地过滤 TextBox（placeholder"按路径筛选"）沿旧 App.vue:249-264。
- 扫描登记流：FolderPicker 选目录→`project.scanPreview`→ContentDialog 展示候选（displayName 可改，placeholder"项目显示名称"）→主按钮"登记"→`project.register`（candidateId+expectedEvidenceDigest）；取消登记→Dialog 关闭无副作用。v1.2 窄化：Dialog `MinWidth` 420→360（默认窗口下不遮不裁，用户无需拉大窗口即可完整操作登记流；同上备案同批确认，方案 B）。
- Action→API：project.list / project.scanPreview / project.register / project.get / project.rescan / project.unregister / project.scanToolVersion / app.open。
- 状态文案：空态"还没有登记项目。点上方"扫描登记"选一个项目文件夹。"；扫描失败 InfoBar(Error) 显示返回 message；移除成功 InfoBar(Success)"已移除项目登记。"。

## 5. RuntimeSettingsPage（hybrid · 旧 RuntimeSettings.vue + RuntimeMark）

**等价关系**：RuntimeSettings.vue 的 candidate-list / 全局默认编辑（go-readonly→go-edit）/ group-actions 全量重写；RuntimeMark.vue→RuntimeMark UserControl（各工具行图标）。

- 布局：每工具一个 `Expander`（头=RuntimeMark+工具名+当前全局默认徽标；沿旧 tool-heading）；内含：已登记实例 DataGrid（id/version/label/localHome/source）、候选区（discover 后 candidate-row）、全局默认区（只读卡+"修改"→ComboBox 选 installationId+"设为默认"→`runtime.setGlobalDefault` confirm）。
- 工具配置区：`runtime.toolConfigRead` 读→只读 kv 表；"编辑"→NumberBox/TextBox 行（key/value）+ `ToggleSwitch` dryRun 默认开→`runtime.toolConfigWrite`（dryRun 结果 InfoBar 展示，"应用改动"需 confirm:true）。
- 移除安装：实例行命令 `runtime.removeInstallation`（先 dryRun 预览删除范围→ContentDialog"将删除清单记录与目录（如勾选）。继续？"→confirm:true）。
- Action→API：runtime.getUserState / runtime.discover / runtime.inspectPath / runtime.register / runtime.setGlobalDefault / runtime.toolConfigRead / runtime.toolConfigWrite / runtime.removeInstallation / legacy.inspectDevSwitch / legacy.previewDevSwitchImport / legacy.importDevSwitch。
- 状态文案：未发现实例"没有在这个工具下找到已安装的版本。可以指定目录检查，或去"获取运行时"装一个。"；版本未知沿承纪律显示 unknown，不用 latest 顶替。
- **DevSwitch 迁移区块**（对应旧 RuntimeSettings.vue 首屏检查与备份导入流；Gate 1 W2 补）：页底 `Expander`"从 DevSwitch 迁移"——进入时调 `legacy.inspectDevSwitch` 只读探测旧状态（未检测到旧数据→折叠态显示"这台机器上没有发现 DevSwitch 的旧数据，不需要迁移。"）；检测到→展开显示旧状态摘要（工具数/全局选择/清单条数）→"预览要导入的内容"（`legacy.previewDevSwitchImport`，只读）→预览列表（差异逐项）→"导入"走两步确认 ContentDialog：`ToggleSwitch`"导入前先备份"默认开 + 主按钮"确认导入"→`legacy.importDevSwitch`（expectedSourceDigest+confirmBackup+confirmImport:true）→结果 InfoBar(Success)"迁移完成，备份在 <backupPath>。"；摘要不符时错误直显并提示重新预览。旧数据全程只读发现、不自动改写（产品纪律 8，沿承旧版 :44-80 备份导入流语义）。
- **实现偏差备案（L-1 同型收尾，2026-12-11 交付复核）**：本区块「导入前先备份」ToggleSwitch 撤销——裁定：备份为必须项，客户端恒发 `confirmBackup:true`（confirmImport:true 不变），页签不提供关闭备份的开关；确认对话框明示备份目的地与备份不可跳过。依据：服务端继承门禁（internal/userstate/userstate.go:265，`!ConfirmBackup||!ConfirmImport` 必拒，备份无条件执行），"不备份"选项不可兑现；产品纪律 8（迁移必须备份）。等价性不受影响：备份语义沿承旧基线导入即带备份的行为。

## 6. RuntimeInstallPage（hybrid · 旧 RuntimeInstall.vue"获取运行时"）

**等价关系**：RuntimeInstall.vue 的 selector-input/版本通道/plan-card/task-card 全量重写；**长时操作反馈为框架级页面**（FR-P02-04），进度源从桥接直推改为 `event.install` 订阅（语义等价，PRD FR-P02-04）。

- 布局：三段——①选择（ComboBox 工具、TextBox/ComboBox selector=版本或通道 placeholder"例如 20 LTS"、ComboBox 镜像）→"生成计划"；②计划卡（plan-card：待装包清单 PackageResult 预览、镜像、预计体积）→主按钮"开始安装"（confirm:true）；③任务卡（task-card：ProgressBar determinate=receivedBytes/totalBytes、phase 文案、分包状态列表、`Button`"取消"）。
- 事件流：进入页面→`channel.subscribe(eventType=install)`；`event.install` params.task 直接渲染（state/progress/packages，sequence 降序去重）；离开页面 unsubscribe。
- 断线对齐：重连后调 `runtime.install.status(taskId)` 恢复任务卡（不补发历史事件）。
- 取消：`runtime.install.cancel`（幂等——任务已结束再点返回当前终态不报错）；取消后 InfoBar(Warning) 沿任务 error/partial 呈现，**部分失败如实显示**（如"两个包装好了，一个被取消"）。
- 重试：失败终态显示"重试"→重新 `runtime.install.preview`→start（防抖：进行中隐藏按钮，沿 WV-06 沿承要求）。
- Action→API：runtime.install.options / preview / start / status / cancel + channel.subscribe/unsubscribe + event.install。
- 状态文案：空态"选一个运行时和版本，先生成安装计划再看要不要装。"；phase 文案按 progress.phase 直出（值沿用运行时上下文，不翻译改义）。

## 7. GitIdentityPage（hybrid · 旧 GitIdentity.vue）

**等价关系**：GitIdentity.vue 的 git-tabs（档案/全局默认/写入仓库/查询/目录规则）+ ChangeTable 全量重写；首屏聚合沿用 `git.bootstrap` 一次拉齐。

- 布局：`TabView` 七页签：
  1. **档案**：DataGrid（Profile：id/name/email/gpgSign 徽标）；`CommandBar`：新建/编辑（ProfileEditorDialog）、删除（git.removeProfile confirm）、收编全局（git.importGlobalIdentity confirm）。
  2. **全局默认**：只读当前全局身份（git.effectiveIdentity path="" 或 bootstrap.marks.globalId）+ ComboBox 选档案→"设为全局默认"（git.applyProfile scope=global，先 dryRun 预览 changes）。
  3. **写入仓库**：多行 TextBox（仓库路径，可多个，沿 aria-label"仓库路径，可以填多个"）+ ComboBox 档案 + `ToggleSwitch` dryRun 默认开→`git.applyProfile` scope=local repos=[...]；dryRun 结果用 ChangeTable 呈现（列：action/key/scope/target/from/to）→"应用改动"（confirm:true）。
  4. **查询生效身份**：TextBox 仓库路径→`git.effectiveIdentity`（prompt=true）→kv 展示 resolved/profileId（沿"查某个仓库用的是谁"）。
  5. **目录规则/绑定**：目录路径+档案→"绑定"（git.bindProfile confirm）；已绑定列表→"解除"（git.unbindProfile，drift 非正常时 InfoBar(Warning)"绑定文件和记录不一致，解除前先看一下差异。"，列 drift/missing/unknown/keys）→"清除身份"（git.clearIdentity confirm，scope+path）。
  6. **扫描与体检**：根目录 TextBox+NumberBox 深度→"扫描"（git.scanRepos）；发现列表勾选→"导入所选"（git.importScanFindings dryRun→confirm）；"审计此仓库"（git.auditRepo）；"Git 体检"（git.gitDoctor）→报告 DataGrid；扫描根保存（git.saveScanRoot confirm）。
  7. **迁移**（对应旧 GitIdentity.vue「迁移与凭据」页签的迁移流；Gate 1 W2 补）：进入即调 `git.legacyPreview` 只读探测旧 gitid 配置→预览区列出将收编的档案与差异（sourceDigest 显示）→"导入"走两步确认 ContentDialog：`ToggleSwitch`"导入前先备份"默认开 + 主按钮"确认导入"→`git.legacyImport`（sourceDigest+profileIds[]+confirmBackup+confirmImport:true）→结果 InfoBar(Success)"导入完成，备份在 <backupPath>。"；旧配置保持只读发现，不与原工具同时写（产品纪律 8）。
- **实现偏差备案（L-1，2026-12-11 交付复核）**：§7 第 7 条「导入前先备份」ToggleSwitch 撤销——裁定：备份为必须项，客户端恒发 `confirmBackup:true`（confirmImport:true 不变），迁移页签不提供关闭备份的开关；确认对话框明示备份目的地与备份不可跳过。依据：服务端继承门禁（internal/gitidentity/legacy.go:156-158，`!confirmBackup||!confirmImport` 必拒 GIT_LEGACY_CONFIRMATION_REQUIRED，备份无条件执行），"不备份"选项不可兑现；产品纪律 8（迁移必须备份）。等价性不受影响：备份语义沿承旧基线导入即带备份的行为。
- 远程/镜像/凭据管理 → 内嵌区 §9（RemoteManager）。
- Action→API：git.bootstrap / listProfiles / saveProfile / removeProfile / importGlobalIdentity / applyProfile / effectiveIdentity / bindProfile / unbindProfile / clearIdentity / scanRepos / saveScanRoot / importScanFindings / auditRepo / gitDoctor / legacyPreview / legacyImport。
- 等价要点：**全量覆盖语义不变**（applyProfile 干跑与实跑同结构，changes 逐键展示，让用户看清会清掉哪些旧键）。

## 8. ProfileEditorDialog（ContentDialog · 旧 ProfileEditor.vue）

**等价关系**：ProfileEditor.vue 弹窗表单重写为 ContentDialog；字段=Profile 结构逐项。

- 分组：基本信息（name*/email*）；签名（signingKey、gpgSign ToggleSwitch、gpgFormat ComboBox）；高级 `Expander`（customKv 键值行集合、insteadOf 列表、accounts 列表、gitdirs 列表）。
- 保存：主按钮"保存档案"→`git.saveProfile`（profile 对象 + confirm:true）；校验失败（Profile.Validate）逐字段错误文案直出（message 已用户视角，直显）。
- ≥5 字段展开高级后超出 Dialog 合理密度→若用户展开高级区则转独立页（ContentDialog 内"在完整页编辑"链接；D4 表单类型规则的落地）。

## 9. RemoteManager（内嵌区 · 旧 RemoteManager.vue，宿主 GitIdentityPage 第八页签"远程与凭据"）

- 远程：仓库路径 TextBox→`git.remoteList` DataGrid（name/url）→行命令 重命名/改 URL/删除（remoteRename/remoteSetUrl/remoteRemove，均 confirm）→"添加远程"（remoteAdd）。
- 镜像：`git.mirrorList`→"设置镜像"（mirrorSet，remote 默认 origin）/"清除镜像"（mirrorUnset）→结果 pushUrls/removed 直出。
- 凭据：`git.credentialList`（仅 host/username，**无密文**）；"登录"（credentialLogin，走系统 helper，弹 helper 自有交互）；"写入凭据"（credentialSet）→ContentDialog：`PasswordBox`（RevealButtonHidden，placeholder"粘贴访问令牌，粘贴后不会显示也不会保存原文"）→主按钮"写入"（confirm:true）→成功即清空输入；"擦除"（credentialRemove confirm）。
- 等价要点：token 一次性通道沿承——原文不进状态、不进日志、不回显（产品纪律 3）。

## 10. KeygenPanel（内嵌区 · 旧 KeygenPanel.vue，宿主 GitIdentityPage"密钥"页签）

- **v1.4 恢复备案**：本控件初始交付时为规避 2.7.2 XamlCompiler codegen NRE 被剥离为空壳（仅两条 InfoBar），密钥页签因此空白；已按旧 KeygenPanel.vue 全量恢复（生成卡+选用卡），规避 2.6.5 codegen 雷：string 列表 DataTemplate 用 classic `{Binding}`（无路径 x:Bind 触发 WMC9999 NRE）、keyType/SelectKeyType 用 ComboBox 绑 ObservableProperty 字符串（RadioButton IsChecked 绑手写 setter CLR bool 同触发 NRE）。
- **页签宿主形态的档案上下文**（v1.4 增补裁定）：旧版 KeygenPanel 由抽屉入口注入 profileId；页签直入无上下文，故生成卡顶部增「写入哪个档案」ComboBox（`git.listProfiles`），选中即注入 ProfileId/Name/Email（等价 BindProfile 语义）。
- 能力探测：`git.keygenOptions`→可用算法/有效期 ComboBox 数据源。
- 生成：表单（keyType ComboBox ssh/openpgp、algorithm、expiry、comment、passphrase=PasswordBox、outputPath 可选）→"生成预览"（keygenPreview）→"生成"（keygenCreate confirm:true）→KeygenResult 卡（fingerprint/publicKeyPreview/警告 Warning 直显）。
- **部分失败呈现**：`GIT_KEYGEN_PROFILE_WRITE_FAILED` 时 InfoBar(Warning)"密钥已经生成到本机，但写进档案时失败了。" + partial.data（KeygenResult）照常展示 + "重试写档案"按钮（keySelect 路径），沿承旧版"部分成功不吞结果"行为。
- 选用：`git.keyList`（LocalKeySummary 表）→行"选用到档案"（keySelect，enableGpgSign ToggleSwitch，confirm）。
- 导出：`git.keyExport`（FileSavePicker 选 writePath；overwrite 需 confirm）→PublicKeyExport.text 预览 + writtenPath 提示。

## 11. SessionManagerPage（config · 旧 SessionManager.vue）

**等价关系**：SessionManager.vue 的 tool-list/session-section/session-launch 重写；宿主可为项目详情内嵌区或独立页（D4 裁定：独立页，导航"项目"区二级入口，沿旧挂载于项目上下文）。

- 布局：项目/目录路径选择（沿项目上下文带入）→"预览环境"（session.preview）→只读环境卡：cwd、tools[]（RuntimeMark+状态）、javaHome、pathPrepends[]、gitIdentity{resolved,profileId}、terminals[]（TerminalInfo 列表）。
- 启动：ComboBox 选终端（terminals 数据源）→主按钮"打开终端"（ContentDialog 确认文案"将按上面预览的环境打开一个新终端。环境只对这个终端生效。"）→`session.open`（confirm:true）→OpenResult{terminalId,pid} InfoBar(Success)"终端已打开。"
- 等价要点：环境只作用于新终端，不改已开终端（沿承 session-intent 文案语义）。

## 12. SettingsPage（config · 旧 SettingsView.vue）

**等价关系**：SettingsView.vue 五区块（外观/源项目清单/运行时工具状态/会话快照/本机数据）一一对应。

1. **外观**：RadioButtons 深色/浅色/跟随系统（client.themeMode）+ 强调色 `ComboBox`+自定义色输入（沿 aria-label"强调色，当前 …"）→改动即 `settings.setTheme`（expectedRevision 乐观锁；冲突 InfoBar"外观设置刚被别处改过，刷新后再改一次。"）；`event.settings` 到达自动重拉。
2. **源项目清单**：settings.get 的 sourceProjects[]（path/label/binding）；"添加"→FolderPicker+名称→settings.addSourceProject；行"移除"→settings.removeSourceProject（confirm）。
3. **运行时工具状态**：settings.toolStatuses 只读 kv（AllowPathLookup 语义沿承）。
4. **会话快照**：Label TextBox+`ToggleSwitch` 含共享项目→"导出快照"（settings.exportSnapshot）→payload 预览+FileSavePicker 落盘；"导入快照"→FileOpenPicker 读 payload→ContentDialog 显示将变更内容+`ToggleSwitch`"导入前先备份"→主按钮"导入"（importSnapshot confirm:true+confirmBackup）→record（backupPath/导入时间）InfoBar(Success)"快照已导入，备份在 <path>。"
5. **本机数据**：数据目录路径（app.info configDir）+"打开目录"（app.open kind=config）；app.info 版本/路径 kv。
6. **更新检查（v1.5 增量，置于「外观」区块之后）**：`ToggleSwitch`"启动后自动检查更新"+一句说明文字"每天最多检查一次，只读取发布信息，不上传任何数据。"——开关初值=settings.get 的 `autoCheckUpdates`（缺省按开处理）；切换即调 `settings.setUpdateCheck`（`{enabled, expectedRevision}`，乐观锁；冲突沿用外观区块同款冲突文案口径提示重试）；成功后本出口立即按开关值同步壳层红点与提示条（enabled=false 清除）；`event.settings` 到达自动重拉（其他出口改的开关这里也跟着变）。不做「忽略此版本」、更新源选择等更多设置项（D0 边界）。
- **实现偏差备案（L-1 同型收尾，2026-12-11 交付复核）**：第 4 条「导入快照」ContentDialog 内的"导入前先备份"ToggleSwitch 撤销——裁定：导入恒备份，客户端不发备份开关、恒发 `confirmBackup:true`。依据：服务端备份无条件执行（internal/clientsettings/snapshot.go:111，`ImportSnapshot` 签名不含 confirmBackup 参数，备份在锁内先行），该旗标仅被回显（methods_settings.go:123 `backedUp`），开关不可兑现；确认对话框文案已明示"导入会写入本机设置并备份原始文件"。等价性不受影响。
- Action→API：settings.get / setTheme / setUpdateCheck / addSourceProject / removeSourceProject / exportSnapshot / importSnapshot / toolStatuses / app.info / app.open + channel.subscribe(eventType=settings)。

## 13. AboutPage（config · 旧 AboutView.vue）

- 三区块沿旧："DevToolbox"（BrandMark+版本=app.info.version）、"来源"（源项目清单，linkish 项）、"这台机器"（os/arch/路径 kv=app.info）。
- "查看项目主页"（app.open kind=repo；白名单守卫，非 DevToolbox 仓库页会被拒绝，错误直显）。

**检查更新增量（v1.5，D0 检查更新报告 §8.4 文案起点）**：

- **顶部提示条**（页面标题下方、常驻于各区块之上）：`InfoBar`（Severity=Info，IsClosable=true）——仅当本次运行内检查结果 `status=updateAvailable` 时显示；文案"发现新版本 {latestVersion}，发布于 {publishedAt 日期}。"；右侧动作按钮"打开发布页"；用户可点关闭（本次运行内不再出现，重启后若仍有新版本继续显示——关闭标记是 UI 过程数据，不持久化）。
- **检查更新按钮**："检查更新"，置于版本信息附近（品牌头下方或「这台机器」卡内）；进行中禁用并显示不确定 `ProgressRing`（防抖：检查中重复点击无效）；与既有"Releases"linkish 项并存（后者固定打开发布列表页，前者按结果打开具体版本页）。
- **各状态呈现**（结果区，按钮下方一行 + InfoBar 承载失败态）：

| 检查结果 | 呈现 |
|---------|------|
| 检查中 | 文案"正在检查更新…"，按钮禁用 + ProgressRing |
| 已是最新（upToDate） | 文案"已是最新版本（{currentVersion}）。" |
| 有新版本（updateAvailable） | 文案"发现新版本 {latestVersion}，发布于 {publishedAt 日期}。" + `Button`"打开发布页"（DtLinkishButton 风格）；同时壳层红点点亮、顶部提示条出现 |
| 无法判断（unknown） | 按 message 直显、不包装（下列引例即服务端原文，句末不带句号）："当前版本不是正式版本号，没法判断有没有更新"（版本异常）/"GitHub 上还没有可查询的发布版本"（尚无发布）/"自动检查已关闭，可在关于页手动检查"（自动触发时开关已关且没有上次结果）；表外的 message 同样直显服务端原文 |
| 检查失败（failed） | InfoBar(Warning/Error) 直显服务端 message（如"没能连上 GitHub，请检查网络后重试""GitHub 暂时限制了访问次数，请一小时后再试"），保留检查按钮供重试 |

- **"打开发布页"动作绑定**：`app.open`（kind=repo，target=result.releaseUrl）——复用既有白名单通道（具体版本发布页在本产品仓库前缀内，天然通过）；releaseUrl 为 null 时按钮不出现。实现事实（v1.6）：按钮只在 updateAvailable 时呈现——upToDate 的结果同样带着当前版本的发布页，不能只按 releaseUrl 非空判；提示条上的按钮打开的是共享状态里的新版本页（自动检查的结果发生在别的页面实例，页面随导航重建后本页结果是空的），结果行的按钮打开本页手动检查的结果页。
- **手动检查与壳层联动**：手动检查结果 `status=updateAvailable` 时同样点亮 rail「关于」项红点（§3）；`status=upToDate` 时清除红点与提示条。
- **Action→API（增量）**：app.checkUpdate（trigger=manual）、app.open（kind=repo）、settings.get（开关初值经设置页承载，本页不直接读写设置）。
- **ViewModel 要求（x:Bind 纪律，WU-04）**：AboutViewModel 新增——`UpdateCheckStatus`（枚举的字符串计算属性）、`HasUpdate`/`IsChecking`/`HasFailure`（bool 计算属性）、`UpdateStatusText`（按状态拼好的整句文案，含版本号与日期插值）、`ReleaseUrl`（非空才启用按钮）、`UpdateMessage`（服务端 message 直显）。全部为 VM 计算属性扁平化——XAML 只绑这些属性（`Mode=OneWay`），禁函数绑定、禁 `result?.latest?.releaseUrl` 式可空深路径、`<Run>` 上不用 x:Bind；检查结果 DTO（CheckUpdateResult）进 Core Models（JsonPropertyName camelCase 对齐契约 §4.4.2b），不进 XAML。

## 14. 主题语义（沿用现有，等价迁移）

| 旧实现（frontend/src/theme.ts） | WinUI3 承载 |
|--------------------------------|-------------|
| ThemePref=system/light/dark/custom（localStorage 缓存退役） | `Application.Current.RequestedTheme`=Default(system)/Light/Dark；偏好真值在服务端 settings.get.theme |
| customAccent 默认 `#a34b2a`；归一化 #abc→#aabbcc 小写；非法输入不落盘（validAccent/normalizeAccent，与 clientsettings.NormalizeAccent 同规则） | 客户端同一校验规则实现；通过后 `settings.setTheme` 写服务端；本地 ThemeDictionaries["Custom"]["SystemAccentColor"]=归一化值 |
| 跟随系统 | RequestedTheme=Default + `UISettings` 高对比/系统主题变化监听（无主题切换事件依赖服务端） |
| 多出口一致 | event.settings → 重拉 settings.get 应用（壳层订阅） |

## 15. 导航/路由定义（FX 第 7 节）

| 导航项 | Page | Frame 导航参数 |
|--------|------|---------------|
| 项目 | ProjectsPage | 可选 projectId（列表选中态恢复） |
| 运行时 | RuntimeSettingsPage | 可选 tool（深链定位 Expander） |
| 获取运行时 | RuntimeInstallPage | 可选 tool |
| Git 身份 | GitIdentityPage | 可选 tabIndex |
| 会话 | SessionManagerPage | path（项目上下文带入） |
| 设置 | SettingsPage | — |
| 关于 | AboutPage | — |

## 16. 文案规范（ER-04 落地）

- 按钮写动作不写系统腔："登记"“保存档案”"开始安装"，不用"确定"当主按钮；
- 错误直陈结果与下一步："服务没有启动起来。点重试再连接一次。"，不写"操作失败请稍后再试"；
- 空态给引导："还没有登记项目。点上方"扫描登记"选一个项目文件夹。"；
- 禁感叹号堆叠、emoji 入功能性文案、空洞夸赞；敏感场景明确后果："粘贴后不会显示也不会保存原文"；
- 服务端 message 已用户视角的直显，不再二次包装。

## 17. 输出校验记录

**机械自检（本阶段已执行）**：

| # | 检查 | 命令/方法 | 结果 |
|---|------|----------|------|
| 1 | 结构完整（§0~§17、更新记录） | grep 标题 | 通过（见下） |
| 2 | Action ↔ API 方法名一致 | 文档中方法名与 api-client-framework.md §4.4.1 清单集合比对（脚本核对） | 通过 |
| 3 | 14 个旧视图全覆盖+等价标注 | 视图文件名逐一在文档出现 | 通过 |
| 4 | 主题语义沿用 | §14 对照表 | 通过 |
| 5 | ER-04 文案扫描 | 感叹号堆叠/空洞夸赞模式扫描 | 通过 |

**逐条核查说明**：FX-001~141 的逐条清单源文件未随 payload 分发（payload 内仅 d4-interaction.md 的编号索引表，`find`+`grep` 核实），本阶段执行其九个维度的自查（§1~§16 即按维组织）；141 项逐条核查按分册说明由 Gate 1 validation skill 汇总执行，如实标注**本阶段未逐条运行**。

**七项交互确认**：无交互式用户，按 §2 裁定记录执行，分歧点（operList 由页面状态计算而非后端返回）已显式标注备审。

## 更新记录

| 版本 | 日期 | 更新说明 |
|------|------|---------|
| v1.0 | 2026-12-10 | 初始生成：壳+9 页+3 内嵌区覆盖旧 14 视图；WinUI3 组件等价映射表（待栈资产转正）；Action 全部绑定 api-client-framework.md §4.4 方法名；长时操作事件流（event.install）与断线对齐交互；主题语义等价迁移；七项确认按裁定记录 |
| v1.1 | 2026-12-11 | 补两处实现裁定备案（§5 DevSwitch 迁移、§8 快照导入：备份必须、开关撤销，恒发 confirmBackup:true，依据=服务端继承门禁与产品纪律 8）；同步 §7 已备案 L-1 与 GitIdentityPage 各页签恢复实现 |
| v1.4 | 2026-12-11 | §10 KeygenPanel 空壳恢复（用户报告"密钥页签空白"）：生成卡（档案选择/类型/算法/有效期/口令/签名开关/SSH 路径+预览盒+结果盒+部分失败重试）+选用卡（类型切换/工具警告/空态/密钥清单 选用·复制·导出）按旧 KeygenPanel.vue 全量恢复；复制公钥=git.keyExport 无 writePath→剪贴板；codegen NRE 两处规避备案（classic Binding 无路径、ComboBox 替代 RadioButton 组）；§3 rail Git 图标 1:1 移植原版 git-branch SVG（Viewbox+Path 描边，选中态 code-behind 同步 Stroke；AutomationProperties.Name 补全 rail 按钮） |
| v1.3 | 2026-12-11 | §3 壳层 1:1 移植旧客户端（用户指令"按原版实现全部移植"）：NavigationView 退役，改 chrome-bar + rail(5 个 Button + 选中态样式) + stage(Frame)；修复菜单与内容间异常 gap 与改窗口尺寸后内容折出窗口两问题（根因=NavigationView 内容区 ∞ 约束测量）；移除全部壳层补丁（钉扎/Canvas/LayoutMetrics/微调/页面重建）；主题资源补 rail/ink/on 三色对齐旧 CSS 变量；启动时序对齐旧客户端（握手后进项目页） |
| v1.2 | 2026-12-11 | §4 ProjectsPage 布局适配增量（/pipeline 增量，用户确认方案 A+B）：①顶栏命令区收纳（主操作=扫描登记/重新扫描常驻，次操作=会话/移除登记/打开数据目录收「更多」MenuFlyout），②RegisterDialog MinWidth 420→360，③TabView MaxWidth 随窗口尺寸动态钢制（LayoutMetrics 广播，实现层细节）；依据=island 布局引擎自然宽度排布缺陷（工具链备案：约束不传导/改 Width 子树不重排/ActualWidth>Width），目标=任意窗口尺寸下项目页与登记流完整可用；.CommandBar 方案否决备案：其动态溢出计算在 ∞ 约束通道下产生 Infinity 排布（窄窗实测按钮消失），改用普通 Button+MenuFlyout |
| v1.5 | 2026-12-25 | 检查更新增量（D0 报告 00-requirement-clarification-check-update.md）：§3 壳层补自动检查触发（握手后延迟 5s、trigger=auto、失败静默、每次运行至多一次）与 rail「关于」项红点（出现/消失时机、InfoBadge 承载、ShellViewModel 计算属性）；§12 SettingsPage 第 6 条自动检查开关（settings.setUpdateCheck 乐观锁 + 说明文案）；§13 AboutPage 顶部提示条/检查按钮/五态文案/打开发布页（app.open kind=repo 复用）与 x:Bind 扁平化 VM 要求；新增 Action=app.checkUpdate；头表 Action 事实源计数同步 75 方法；Gate 1 W-2（用户确认）：§13 无法判断补「自动检查已关闭」情形与表外 message 直显兜底 |
| v1.6 | 2026-12-25 | F 阶段实现事实回填：§3 红点的承载细节与「主题资源键在编译期不校验」的踩坑记录（InfoBadge 不存在的样式键会让主窗口加载即崩，实测发现并修正）；§13 提示条「打开发布页」打开的是共享状态里的新版本页、「打开发布页」只在有新版本时出现；unknown/failed 不推翻既有红点、publishedAt 解析不出时省略日期段（`clients/windows/README.md` 偏差记录第 8 条）。验证：全解决方案 0 错误编译（干净重编译）、Core 单测 47/47（基线 41 + 新增 6）；真实服务 GUI 实测——启动存活且零崩溃事件、关于页点检查显示「已是最新版本（0.2.1）。」、设置页拨动开关经 settings.setUpdateCheck 落盘、1280 与约 1069 逻辑像素两档截图无溢出；红点点亮与提示条显示因当前无新版本而未在真实数据下目测 |
| v1.7 | 2026-12-25 | Gate 2 W-1 裁定回填（用户：只在关闭动作时清除）：§3 红点「消失」时机补写为只认开关开→关的那一次迁移，关闭期间手动检查点亮的红点保留到下一次 upToDate；实现=壳层记住上一次同步到的开关值、只在迁移时清除；§13 无法判断与检查失败的引例改为服务端原文（不带句末句号，Gate 2 I-4） |
