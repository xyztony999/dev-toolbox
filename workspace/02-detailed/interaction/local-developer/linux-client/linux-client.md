# DevToolbox Linux 客户端 交互设计规格（PageSpec · Avalonia）

| 属性 | 值 |
|------|-----|
| 版本 | v1.5 |
| 状态 | 草稿 |
| 最后更新 | 2026-12-25 |
| 模块 / 域 | linux-client / platform |
| 用户类型 | 本机开发者（唯一；目录 `local-developer` 为其 slug，映射裁定见 §2 确认项 1，与 Windows 侧一致） |
| UI 技术 | Avalonia 11 XAML（`.axaml`）+ CommunityToolkit.Mvvm；非 Web 控件集合 |
| Action 事实源 | `workspace/02-detailed/api/linux-client/api-linux-client.md`（= `api-client-framework.md` 方法集合零改名；v1.2 增量起含检查更新两方法 app.checkUpdate / settings.setUpdateCheck，总数 75 方法 + 2 通知） |
| 等价基线 | `workspace/02-detailed/interaction/local-developer/client-framework/client-framework.md`（WinUI3 PageSpec v1.7）——本规格逐页等价，差异仅承载控件与文件选择器 |

## 0. 组件映射表（Avalonia 等价映射）

> 本表由 WinUI3 PageSpec §0 映射到 Avalonia（D4 裁定）；Avalonia 控件可用性以实现期 NuGet 实际版本为准（2026-12-12 本机尚未安装 Avalonia 模板/包，装机时核对）。

| 抽象组件 | Avalonia 承载 | 与 WinUI3 侧差异 |
|---------|--------------|----------------|
| 应用壳/导航 | `Window` + 自绘壳：chrome-bar（`Grid`）+ rail（`Button` 列表）+ stage（`ContentControl` + DataTemplates） | WinUI3 侧同为自绘壳（NavigationView 已退役），结构一致 |
| 窗口标题栏 | `ExtendClientAreaToDecorationsHint` + 自绘 chrome-bar | Windows 侧 `ExtendsContentIntoTitleBar`/`SetTitleBar` |
| 模态对话框 | 独立 `Window.ShowDialog<T>`（主题化） | WinUI3 侧 `ContentDialog` |
| 行内通知 | 自定义通知条（`Border` + 图标 `Path` + 文案 `TextBlock`，Severity 四态） | WinUI3 侧 `InfoBar` |
| 表单输入 | `TextBox`（PasswordChar）/ `NumericUpDown` / `ComboBox` / `ToggleSwitch` / `DatePicker` | 同构 |
| 列表 | `ListBox` + 项模板；表格型数据 `DataGrid` | WinUI3 侧曾用 CommunityToolkit DataGrid，后改 ListView 行模板；**Linux 侧统一 ListBox/DataGrid**，列头用 Grid 行呈现（偏差备案 §17） |
| 分组折叠 | `Expander`；页签 `TabControl`/`TabItem` | 同构 |
| 进度 | `ProgressBar IsIndeterminate` / `Value` | 同构 |
| 命令区 | `Button` + `MenuFlyout`（单击展开） | 与 WinUI3 侧 v1.2 裁定一致（不用 CommandBar，规避 ∞ 约束排布问题；Avalonia 无 CommandBar） |
| 空状态 | 通知条（Info）+ 引导按钮 | 同构 |
| 确认选择器 | 对话框 Window（主按钮=动作文字） | 同构 |
| 文件/目录选择 | `TopLevel.StorageProvider.OpenFolderPickerAsync` / `SaveFilePicker` / `OpenFilePicker` | Windows 侧 FolderPicker/FileSavePicker |
| 品牌/图标 | `UserControl`（BrandMark、RuntimeMark 等价移植，`Path` 数据直接用旧 SVG path） | 同构 |
| 主题 | `Application.RequestedThemeVariant`（Default/Light/Dark）+ `ResourceDictionary`（Light/Dark）+ accent 资源覆盖 | Windows 侧 RequestedTheme + ThemeDictionaries |

## 1. 模块元信息（FX 第 1 节）

| 项 | 值 |
|----|-----|
| 模块编码 | linux-client（platform 域） |
| App | DevToolbox Desktop（Avalonia，单窗口） |
| 业务类型 | 工具类（无业务单据状态机；页面均为 config/hybrid，无审批流） |
| 页面清单 | 壳 + 9 页 + 3 内嵌区/对话框（§4~§13），与 WinUI3 侧逐项等价 |
| 页面类型标记 | 与 WinUI3 侧一致：ProjectsPage/RuntimeSettingsPage/RuntimeInstallPage/GitIdentityPage=hybrid；SessionManagerPage/SettingsPage/AboutPage=config；ProfileEditor=Dialog；KeygenPanel/RemoteManager/ChangeTable=内嵌区 |

## 2. 七项交互确认（裁定记录）

> 本流水线无交互式用户在场；七项裁定与 WinUI3 侧保持同一结论（等价性优先），差异点显式备审。

| # | 确认项 | 裁定 | 依据 |
|---|--------|------|------|
| 1 | 模块元信息 | 见 §1；usertype 目录沿用 slug `local-developer` | 与 Windows 侧一致（中文目录名在 CI/工具链易出编码问题） |
| 2 | 查询条件 | 无服务端分页；客户端本地过滤 | 契约无 list 分页参数（与 WinUI3 侧一致） |
| 3 | 表格列 | 列定义=契约响应字段直出，顺序沿旧视图；本地排序 | 与 WinUI3 侧一致 |
| 4 | operList | 无后端 operList；按钮全集由本 PageSpec 固定，可见性由页面状态计算；破坏性动作二次确认 → `confirm:true` | 契约 §3.1 权限守卫（与 WinUI3 侧一致） |
| 5 | 表单分组 | <5 字段用对话框 Window；≥5 字段独立页 | D4 表单类型规则（与 WinUI3 侧一致） |
| 6 | 详情 Card | 项目详情=四 Tab；会话预览=只读环境卡 | 与 WinUI3 侧一致 |
| 7 | hybrid/code 覆盖 | 四页 hybrid；无 code 型页面 | 与 WinUI3 侧一致 |

## 3. 壳（SHELL：MainWindow.axaml）

**等价关系**：WinUI3 PageSpec §3 的 chrome-bar + rail + stage 壳层 1:1 移植（v1.3 结论）；本平台不引入 NavigationView（WinUI3 侧已因 ∞ 约束测量缺陷退役，Avalonia 无对应控件，天然规避）。

- 布局：`Window` → chrome-bar 40px（BrandMark + wordmark + 分隔 + 当前位置，拖拽区）→ workbench 横向 `Grid`[rail 68px 固定列 + stage `*` 列]，rail=5 个 `Button`（图标在上文字在下、圆角 6；上部 项目/运行时/Git，spacer，下部 设置/关于；WinUI3 侧选中态=底色 + accent-strong 文字 + 左侧 2px accent 竖条；**本平台自 v1.4 起不显示左侧竖条**，选中态只靠底色区分——用户裁定，差异备案 A-13），stage=`ContentControl` + `DataTemplate` 映射承载页面。
- 启动接入：启动即显示接入层（`ProgressBar IsIndeterminate` + 文案「正在连接 DevToolbox 服务…」）；`service.hello` 成功→进入项目页；失败→通知条(Error)「DevToolbox 服务没有启动起来。点重试再连接一次。」+「重试」按钮。
- 单实例：第二次启动不产生新窗口，激活并前置既有窗口（进程互斥 PRD FR-LNX 对应项；服务端单实例语义见 D-LNX-4）。
- 保活：后台定时器每 15s `service.ping`；断开→全局通知条(Error)「与服务的连接断了。正在重连…」，重连成功自动消失。
- **自动检查更新触发（v1.2 增量，与 WinUI3 PageSpec §3 v1.5 同款语义）**：`service.hello` 成功后延迟 5 秒发起一次 `app.checkUpdate`（trigger=auto），后台异步不阻塞界面，每次运行至多一次、重连不重复触发；`status=updateAvailable` 点亮 rail「关于」项红点（见下），其余状态静默。窗口判定与开关门禁在服务端（契约 §4.4.2b），客户端只触发与按结果驱动 UI。
- **rail「关于」项红点（v1.2 增量）**：rail「关于」项（RadioButton）右上角叠 8px 圆点 `Ellipse`（accent 填色，`IsVisible` 绑 ShellViewModel 计算属性 `AboutBadgeVisible`；AutomationProperties.Name 不变）。**出现**：本次运行内任一检查结果 `status=updateAvailable`（自动或手动）；**消失**：①设置页关闭自动检查开关（`settings.setUpdateCheck` enabled=false 成功后本出口立即清除，其他出口经 `event.settings`）；②检查结果 `status=upToDate`。**清除只发生在「关闭」这个动作上**（2026-12-25 Gate 2 W-1 用户裁定）：即开关从开到关的那一次迁移；开关处于关闭期间，手动检查点亮的红点与提示条保留到下一次 `upToDate`，不会因为之后的设置同步被抹掉（实现=`UpdateCheckStore.ApplyAutoCheckEnabled` 记住上一次同步到的开关值、只在迁移时清除）。红点无手动清除；服务断连时保留最后已知状态。
- 主题切换：`settings.get` 读取后应用 RequestedThemeVariant/accent（§14）；`event.settings` 订阅→收到即重拉 `settings.get`（v1.2 起自动检查开关变更同样经此通道同步红点状态）。
- 窗口生命周期：关闭即退出客户端进程；服务按空闲策略自行退出，运行中的会话终端不受影响。
- 键盘：Tab 焦点顺序=导航→页内容→命令区。

## 4. ProjectsPage（hybrid）

**等价关系**：WinUI3 PageSpec §4；Action 集合完全一致。

- 布局：`Grid` 两列——左 `ListBox`（已登记项目，项模板=displayName + 扫描状态徽标）；右 `TabControl` 四页签（概览/仓库/模块/问题）。
- 顶栏：主操作按钮常驻 + 「更多」`MenuFlyout`：常驻=扫描登记（`OpenFolderPickerAsync`→scanPreview，主操作）、重新扫描（project.rescan）；MenuFlyout=会话（导航入口）、移除（project.unregister，二次确认）、打开目录（app.open kind=config）。与 WinUI3 侧 v1.2 裁定同构（island ∞ 约束问题在本平台不存在，但收纳方案保持跨平台一致的交互）。
- 字段绑定（概览 Tab）：displayName/rootPath/scanStatus/createdAt/lastScanAt/revision/binding；问题 Tab=issues[]。
- 仓库/模块 Tab：列表列=repositories[]/modules[]；本地过滤 TextBox（placeholder「按路径筛选」）。
- 扫描登记流：`OpenFolderPickerAsync` 选目录→`project.scanPreview`→对话框展示候选（displayName 可改，placeholder「项目显示名称」）→主按钮「登记」→`project.register`（candidateId+expectedEvidenceDigest）。
- Action→API：project.list / project.scanPreview / project.register / project.get / project.rescan / project.unregister / project.scanToolVersion / app.open。
- 状态文案：空态「还没有登记项目。点上方"扫描登记"选一个项目文件夹。」；扫描失败通知条(Error)显示返回 message；移除成功通知条(Success)「已移除项目登记。」

## 5. RuntimeSettingsPage（hybrid）

**等价关系**：WinUI3 PageSpec §5（含 DevSwitch 迁移区块与 L-1 收尾备案）。

- 布局：每工具一个 `Expander`（头=RuntimeMark+工具名+当前全局默认徽标）；内含：已登记实例列表（id/version/label/localHome/source）、候选区（discover 后）、全局默认区（只读卡+「修改」→ComboBox 选 installationId+「设为默认」→`runtime.setGlobalDefault` confirm）。
- 工具配置区：`runtime.toolConfigRead` 读→只读 kv 表；「编辑」→NumericUpDown/TextBox 行（key/value）+ `ToggleSwitch` dryRun 默认开→`runtime.toolConfigWrite`。
- 移除安装：`runtime.removeInstallation`（先 dryRun 预览删除范围→对话框「将删除清单记录与目录（如勾选）。继续？」→confirm:true）。
- Action→API：runtime.getUserState / discover / inspectPath / register / setGlobalDefault / toolConfigRead / toolConfigWrite / removeInstallation / legacy.inspectDevSwitch / legacy.previewDevSwitchImport / legacy.importDevSwitch。
- 状态文案：未发现实例「没有在这个工具下找到已安装的版本。可以指定目录检查，或去"获取运行时"装一个。」；版本未知显示 unknown。
- **DevSwitch 迁移区块**：页底 `Expander`「从 DevSwitch 迁移」——进入时调 `legacy.inspectDevSwitch` 只读探测；检测到→展开摘要→「预览要导入的内容」（`legacy.previewDevSwitchImport`）→「导入」两步确认对话框：主按钮「确认导入」→`legacy.importDevSwitch`（expectedSourceDigest+confirmBackup+confirmImport:true）。
- **备份必须备案（Unix/L-1 同型）**：恒发 `confirmBackup:true`，不提供关闭备份的开关；对话框明示备份目的地与不可跳过。依据：服务端门禁 `internal/userstate/userstate.go:265` 与产品纪律 8（与 WinUI3 侧同一裁定）。

## 6. RuntimeInstallPage（hybrid）

**等价关系**：WinUI3 PageSpec §6；长时操作反馈为框架级页面。

- 布局：三段——①选择（ComboBox 工具、TextBox/ComboBox selector placeholder「例如 20 LTS」、ComboBox 镜像）→「生成计划」；②计划卡→主按钮「开始安装」（confirm:true）；③任务卡（`ProgressBar` determinate=receivedBytes/totalBytes、phase 文案、分包状态列表、「取消」按钮）。
- 事件流：进入页面→`channel.subscribe(eventType=install)`；`event.install` params.task 直接渲染（sequence 降序去重）；离开页面 unsubscribe。
- 断线对齐：重连后调 `runtime.install.status(taskId)` 恢复任务卡。
- 取消：`runtime.install.cancel`（幂等）；部分失败如实显示（如「两个包装好了，一个被取消」）。
- 重试：失败终态显示「重试」→重新 preview→start（防抖：进行中隐藏按钮）。
- Action→API：runtime.install.options / preview / start / status / cancel + channel.subscribe/unsubscribe + event.install。
- 状态文案：空态「选一个运行时和版本，先生成安装计划再看要不要装。」

## 7. GitIdentityPage（hybrid）

**等价关系**：WinUI3 PageSpec §7（七页签 + L-1 备案）；Action 集合完全一致。

- 布局：`TabControl` 七页签（档案/全局默认/写入仓库/查询生效身份/目录规则绑定/扫描与体检/迁移），字段与交互逐项对应 WinUI3 §7。
- Action→API：git.bootstrap / listProfiles / saveProfile / removeProfile / importGlobalIdentity / applyProfile / effectiveIdentity / bindProfile / unbindProfile / clearIdentity / scanRepos / saveScanRoot / importScanFindings / auditRepo / gitDoctor / legacyPreview / legacyImport。
- **迁移页签备份必须备案**：恒发 `confirmBackup:true`（依据 `internal/gitidentity/legacy.go:156-158`，与 WinUI3 侧同一裁定）。
- 远程/镜像/凭据管理 → 内嵌区 §9。
- 等价要点：全量覆盖语义不变（dryRun 与实跑同结构，changes 逐键展示）。

## 8. ProfileEditorDialog（对话框 Window · 旧 ProfileEditor.vue）

- 分组：基本信息（name*/email*）；签名（signingKey、gpgSign ToggleSwitch、gpgFormat ComboBox）；高级 `Expander`（customKv 键值行集合、insteadOf 列表、accounts 列表、gitdirs 列表）。
- 保存：主按钮「保存档案」→`git.saveProfile`（profile + confirm:true）；校验失败逐字段错误文案直出。
- ≥5 字段展开高级后超出对话框合理密度→对话框内「在完整页编辑」链接。

## 9. RemoteManager（内嵌区 · 宿主 GitIdentityPage「远程与凭据」页签）

- 远程：仓库路径 TextBox→`git.remoteList` 列表（name/url）→行命令 重命名/改 URL/删除（remoteRename/remoteSetUrl/remoteRemove，均 confirm）→「添加远程」（remoteAdd）。
- 镜像：`git.mirrorList`→「设置镜像」（mirrorSet）「清除镜像」（mirrorUnset）→结果 pushUrls/removed 直出。
- 凭据：`git.credentialList`（仅 host/username，**无密文**）；「登录」（credentialLogin，走系统 helper）；「写入凭据」（credentialSet）→对话框：`TextBox` PasswordChar（placeholder「粘贴访问令牌，粘贴后不会显示也不会保存原文」）→主按钮「写入」（confirm:true）→成功即清空输入；「擦除」（credentialRemove confirm）。
- 等价要点：token 一次性通道沿承（产品纪律 3）。

## 10. KeygenPanel（内嵌区 · 宿主 GitIdentityPage「密钥」页签）

**等价关系**：WinUI3 PageSpec §10 v1.4 全量恢复结论（生成卡 + 选用卡）；Avalonia 侧无 WinUI3 XamlCompiler codegen NRE 雷，绑定可用完整 x:Bind 等价物（`{Binding}` 全功能），**两处 NRE 规避备案在本平台不再需要**（差异备案 §17）。

- 页签宿主形态：生成卡顶部「写入哪个档案」ComboBox（`git.listProfiles`）注入 ProfileId/Name/Email（等价 BindProfile 语义）。
- 能力探测：`git.keygenOptions`→可用算法/有效期 ComboBox 数据源。
- 生成：表单（keyType ComboBox ssh/openpgp、algorithm、expiry、comment、passphrase=PasswordChar、outputPath 可选）→「生成预览」（keygenPreview）→「生成」（keygenCreate confirm:true）→KeygenResult 卡。
- 部分失败呈现：`GIT_KEYGEN_PROFILE_WRITE_FAILED` 时通知条(Warning)「密钥已经生成到本机，但写进档案时失败了。」+ partial.data 照常展示 + 「重试写档案」按钮。
- 选用：`git.keyList`→行「选用到档案」（keySelect，enableGpgSign ToggleSwitch，confirm）。
- 导出：`git.keyExport`（`SaveFilePicker` 选 writePath；overwrite 需 confirm）→PublicKeyExport.text 预览 + writtenPath 提示。

## 11. SessionManagerPage（config）

- 布局：项目/目录路径选择→「预览环境」（session.preview）→只读环境卡：cwd、tools[]、javaHome、pathPrepends[]、gitIdentity{resolved,profileId}、terminals[]。
- 启动：ComboBox 选终端→主按钮「打开终端」（对话框「将按上面预览的环境打开一个新终端。环境只对这个终端生效。」）→`session.open`（confirm:true）→OpenResult{terminalId,pid} 通知条(Success)「终端已打开。」
- Action→API：session.preview / session.open。

## 12. SettingsPage（config）

- 五区块对应 WinUI3 §12：外观（client.themeMode + 强调色 ComboBox/自定义输入→`settings.setTheme` expectedRevision 乐观锁）、源项目清单（addSourceProject/removeSourceProject）、运行时工具状态（settings.toolStatuses 只读 kv）、会话快照（exportSnapshot/importSnapshot）、本机数据（app.info configDir + app.open kind=config）。
- **快照导入备份必须备案**：恒发 `confirmBackup:true`（依据 `internal/clientsettings/snapshot.go:111`，与 WinUI3 侧同一裁定）。
- **更新检查区块（v1.2 增量，等价 WinUI3 §12 第 6 条）**：`ToggleSwitch`「启动后自动检查更新」+ 说明文字「每天最多检查一次，只读取发布信息，不上传任何数据。」——初值=settings.get 的 `autoCheckUpdates`（缺省按开处理）；切换即调 `settings.setUpdateCheck`（`{enabled, expectedRevision}` 乐观锁，冲突提示重试口径与外观区块一致）；成功后本出口立即同步壳层红点与提示条；`event.settings` 到达自动重拉。
  - 实现事实（v1.3 回填）：冲突时重拉设置、把开关复位到服务端最新状态，并按 ER-04 给出人话提示「设置刚在其他窗口被改动，开关已按最新状态复位，请重新拨动。」——行为（重拉 + 可重试）与外观区块一致，文案比外观区块的原始错误码直出更贴合 ER-04。
- Action→API：settings.get / setTheme / setUpdateCheck / addSourceProject / removeSourceProject / exportSnapshot / importSnapshot / toolStatuses / app.info / app.open + channel.subscribe(eventType=settings)。

## 13. AboutPage（config）

- 三区块：「DevToolbox」（BrandMark+版本=app.info.version）、「来源」（源项目清单 linkish 项）、「这台机器」（os/arch/路径 kv=app.info）。
- 「查看项目主页」（app.open kind=repo；白名单守卫，非仓库页拒绝并错误直显）。

**检查更新增量（v1.2，等价 WinUI3 §13 v1.5，承载控件按差异备案 A-2/A-3）**：

- **顶部提示条**：自定义通知条（Border+图标+文案，A-3 形态，Severity=Info，可关闭）——仅当本次运行内检查结果 `status=updateAvailable` 时显示；文案「发现新版本 {latestVersion}，发布于 {publishedAt 日期}。」+ 动作按钮「打开发布页」；本次运行内关闭后不再出现，重启后若仍有新版本继续显示（关闭标记为 UI 过程数据）。
- **检查更新按钮**：「检查更新」置于版本信息附近；进行中禁用并显示 `ProgressBar IsIndeterminate`；与既有「Releases」linkish 项并存（后者固定发布列表页，前者按结果打开具体版本页）。
- **各状态呈现**（与 WinUI3 §13 表格逐行一致）：检查中「正在检查更新…」；已是最新「已是最新版本（{currentVersion}）。」；有新版本「发现新版本 {latestVersion}，发布于 {publishedAt 日期}。」+「打开发布页」；无法判断按 message 直显（下列引例即服务端原文，句末不带句号：「当前版本不是正式版本号，没法判断有没有更新」/「GitHub 上还没有可查询的发布版本」/「自动检查已关闭，可在关于页手动检查」），表外的 message 同样直显服务端原文不包装；检查失败通知条(Warning)直显服务端 message（「没能连上 GitHub，请检查网络后重试」/「GitHub 暂时限制了访问次数，请一小时后再试」）并保留检查按钮重试。
- **「打开发布页」动作绑定**：`app.open`（kind=repo，target=result.releaseUrl）——复用既有白名单通道；releaseUrl 为 null 时按钮不出现。按钮只在 updateAvailable 时呈现（契约澄清：upToDate 的结果也带 releaseUrl，不能只看地址非空）。
- **手动检查与壳层联动**：`status=updateAvailable` 点亮 rail「关于」项红点（§3）；`status=upToDate` 清除红点与提示条。
- **Action→API（增量）**：app.checkUpdate（trigger=manual）、app.open（kind=repo）。
- **ViewModel 要求**：AboutViewModel 新增 `UpdateCheckStatus`/`HasUpdate`/`IsChecking`/`HasFailure`/`UpdateStatusText`/`ReleaseUrl`/`UpdateMessage` 计算属性（与 WinUI3 侧同名同语义）；Avalonia 绑定为全功能 `{Binding}`（无 codegen NRE 雷，A-4），DTO（CheckUpdateResult）进 Core Models，camelCase 对齐契约 §4.4.2b。
- **实现事实（v1.3 回填）**：
  - 红点与提示条的联动收敛在 App 层 `Services/UpdateCheckStore`（进程内单例）：壳层自动检查与关于页手动检查的结果都落进去，红点由 `ShellViewModel.AboutBadgeVisible` 计算属性驱动，开关关闭时本出口立即清除、其他出口经 `event.settings` 重拉后清除。
  - 进入关于页时回显本次运行内已有的检查结果（含壳层自动检查），结果行不必先手动点一次才出现。
  - 提示条文案取「粘性」来源：已显示的更新提示，只有 upToDate、关闭开关或用户关闭提示条才清除；之后的手动检查得到 unknown / failed 不把它清空（PageSpec 未规定该组合，取对用户更稳妥的解释）。
  - 开关关闭后再手动查到新版本，红点会重新点亮，并保留到下一次 upToDate——不会因为之后的设置同步被抹掉（2026-12-25 Gate 2 W-1 用户裁定）。
  - 离开关于页时 VM 解除对共享状态的订阅（`AboutViewModel.Detach`，页面 `DetachedFromLogicalTree` 时调用）：页面随导航重建，不解除的话旧 VM 会一直被进程单例持有（2026-12-25 Gate 2 W-2）。

## 14. 主题语义（沿用现有，等价迁移）

| 旧实现（theme.ts / clientsettings） | Avalonia 承载 |
|------------------------------------|---------------|
| ThemePref=system/light/dark/custom | `Application.RequestedThemeVariant`=Default(system)/Light/Dark；偏好真值在服务端 settings.get.theme |
| customAccent 默认 `#a34b2a`；归一化 #abc→#aabbcc 小写；非法输入不落盘 | 客户端同一校验规则实现；通过后 `settings.setTheme` 写服务端；本地资源字典 accent 覆盖为归一化值 |
| 跟随系统 | RequestedThemeVariant=Default + 平台主题变化监听（Linux 侧经 `PlatformSettings`/`Settings.ApplySystemTheme` 等价物，实现期核对） |
| 多出口一致 | event.settings → 重拉 settings.get 应用（壳层订阅） |

## 15. 导航/路由定义（FX 第 7 节）

| 导航项 | Page | 导航参数 |
|--------|------|---------|
| 项目 | ProjectsPage | 可选 projectId |
| 运行时 | RuntimeSettingsPage | 可选 tool |
| 获取运行时 | RuntimeInstallPage | 可选 tool |
| Git 身份 | GitIdentityPage | 可选 tabIndex |
| 会话 | SessionManagerPage | path |
| 设置 | SettingsPage | — |
| 关于 | AboutPage | — |

## 16. 文案规范（ER-04 落地）

与 WinUI3 PageSpec §16 逐条一致：按钮写动作不写系统腔；错误直陈结果与下一步；空态给引导；禁感叹号堆叠、emoji 入功能性文案、空洞夸赞；服务端 message 直显不再二次包装。中英文案随客户端语言资源（Avalonia `ResourceDictionary` + `ITranslator` 机制）承载；**当前客户端仅中文**（与 Windows 侧一致，无 i18n 需求登记）。

## 17. 输出校验记录

**机械自检（本阶段已执行）**：

| # | 检查 | 方法 | 结果 |
|---|------|------|------|
| 1 | 结构完整（§0~§17、更新记录） | 标题 grep | 通过 |
| 2 | Action ↔ API 方法名一致 | 本文档方法名与 `api-client-framework.md` §4.4.1 清单（73+2）集合比对 | 通过（零改名；未出现清单外方法名） |
| 3 | 14 视图全覆盖 + 等价标注 | 与 WinUI3 PageSpec §3~§13 逐节对照 | 通过（9 页 + 3 内嵌区/对话框逐项对应） |
| 4 | 主题语义沿用 | §14 对照表 | 通过 |
| 5 | ER-04 文案扫描 | 感叹号堆叠/空洞夸赞模式扫描 | 通过 |

**与 WinUI3 侧的差异备案（设计层，全部不影响行为）**：

| # | 差异 | 说明 |
|---|------|------|
| A-1 | 表格承载 | WinUI3 侧 v1.1 起 DataGrid→ListView 行模板；Linux 侧直接用 `ListBox`/`DataGrid`，列头 Grid 行呈现，功能等价（本地过滤/排序不在契约内） |
| A-2 | 对话框形态 | WinUI3 `ContentDialog` → Avalonia 独立 `Window.ShowDialog`；主按钮文字与确认文案一致 |
| A-3 | 通知形态 | WinUI3 `InfoBar` → 自定义通知条（Border+图标+文案），四态 |
| A-4 | codegen NRE 规避 | WinUI3 §10 两处规避（classic Binding / ComboBox 替代 RadioButton）在本平台不需要，绑定可全功能使用 |
| A-5 | 文件选择器 | FolderPicker/FileSavePicker → `TopLevel.StorageProvider` 三 API |
| A-6 | 跟随系统监听 | `UISettings` → Avalonia 平台设置等价物（实现期核对并备案实际 API） |
| A-7 | 壳层 stage | WinUI3 `Frame.Navigate` → `ContentControl` + CurrentPage 切换（Avalonia 无 Frame） |
| A-8 | 剪贴板 | WinRT `DataPackage` → `TopLevel.Clipboard.SetTextAsync` |
| A-9 | 单实例 | 命名 Mutex（Windows `Local\` 语义在 Linux 不可移植） |
| A-10 | **Java 图标特例** | 原 Vue `RuntimeMark.vue` 的 java 分支（手绘咖啡杯 5 元素）移植时遗漏 → 回退首字母「J」（用户实测）。已在 RuntimeMark.axaml.cs 按原版 5 元素等价补齐（蒸汽×3 橙描边+杯身蓝+把手蓝描边+咖啡橙+托盘蓝） |
| A-11 | **红点承载（v1.2）** | WinUI3 侧 rail 红点用 `InfoBadge`（Dot）；Avalonia 无 InfoBadge，用 8px accent 圆点 `Ellipse` 叠加于 rail 按钮右上角，`IsVisible` 绑 VM 计算属性——语义与时机两侧一致 |
| A-12 | **通知条的动作按钮（v1.3）** | WinUI3 `InfoBar` 自带内容区（放动作按钮）与 `CloseButtonClick` 事件；Avalonia 侧为此给自定义通知条 `NoticeBar` 扩展了 `ActionLabel` / `ActionRequested` 与 `Closed` 事件，承载「打开发布页」与关闭回写——外观与行为按 A-3 的通知形态 |
| A-13 | **rail 选中态不显示左侧竖条（v1.4）** | WinUI3 侧选中项左侧有 2px accent 竖条（贴 rail 边缘、贯穿按钮高度）；Avalonia 侧原先把竖条放进按钮内容区左缘并留上下边距，观感像一条孤立的竖线。用户裁定（2026-12-25）：去掉竖条，选中态只靠底色区分；图标与文字仍用 `DtRailInkBrush`（`:checked` 的强调色前景不生效），是否也让选中项文字变强调色待用户另行决定 |

**逐条核查说明**：FX 逐条清单源文件未随 payload 分发；本阶段执行其九个维度自查（§1~§16 按维组织），逐条核查由 Gate 1 validation skill 汇总执行，如实标注**本阶段未逐条运行**（与 WinUI3 侧 W5 备案同口径）。

**七项交互确认**：无交互式用户，按 §2 裁定记录执行，分歧点与 WinUI3 侧一致并已显式备审。

## 更新记录

| 版本 | 日期 | 更新说明 |
|------|------|---------|
| v1.0 | 2026-12-12 | 初始生成：壳+9 页+3 内嵌区与 WinUI3 PageSpec 逐项等价；Avalonia 组件等价映射表（含 6 项差异备案）；Action 全部绑定同一契约（零改名）；主题语义等价迁移；七项确认沿用 WinUI3 侧裁定 |
| v1.1 | 2026-12-12 | F 阶段实现事实回填：差异备案由 6 项扩为 9 项（A-7 壳层 stage 用 ContentControl+CurrentPage 取代 Frame.Navigate；A-8 剪贴板用 TopLevel.Clipboard；A-9 单实例用命名 Mutex）；clients/linux 全解决方案 0 错误编译、Core 单测 39/39；转换器规则集落库 tools/port-xaml.py； specs 的契约对齐清单 6 项与验收清单 1/2 项已执行，3/4/5 项（真实 RPC 往返/三档窗口尺寸/敏感操作审计）留 Gate 2 |
| v1.2 | 2026-12-25 | 检查更新增量（D0 报告见 client-framework 模块，本模块同步）：§3 壳层补自动检查触发（握手后延迟 5s、trigger=auto、静默语义）与 rail「关于」项红点（A-11 备案：Ellipse 承载）；§12 更新检查开关区块（settings.setUpdateCheck）；§13 关于页提示条/检查按钮/五态文案/打开发布页与 VM 计算属性要求；新增 Action=app.checkUpdate；头表 Action 事实源计数同步 75 方法 + 2 通知；Gate 1 W-2（用户确认）：§13 无法判断补「自动检查已关闭」情形与表外 message 直显兜底 |
| v1.3 | 2026-12-25 | F 阶段实现事实回填：差异备案新增 A-12（NoticeBar 动作按钮与关闭事件）；§12 开关冲突的复位与人话提示；§13 联动收敛于 `UpdateCheckStore`、进入页面回显已有结果、提示条粘性文案、「打开发布页」只在有新版本时出现。验证：`clients/linux` 全解决方案 0 错误编译、Core 单测 45/45（基线 39 + 新增 6）；WSLg 实测启动存活、握手、自动检查端到端落盘（upToDate），未覆盖按钮点击 / 设置开关 / 窄窗口（WSL 内无输入注入工具）。 |
| v1.4 | 2026-12-25 | /fix：rail 选中项去掉左侧 accent 竖条（用户裁定「WinUI 实现很好，Linux 上很怪」）；§3 选中态描述同步，差异备案新增 A-13（含「选中项只靠底色区分、文字不变强调色」的现状说明）；报告 `workspace/05-reports/fix-2026-12-25-linux-client-rail-selected-bar.md` |
| v1.5 | 2026-12-25 | Gate 2 W-1 / W-2 裁定回填（用户：只在关闭动作时清除、泄漏现在修）：§3 红点「消失」时机补写为只认开关开→关的那一次迁移；§13 离开关于页解除对共享状态的订阅；§13 引例改为服务端原文（不带句末句号，I-4）。复验：全解决方案 0 错误、Core 45/45、真实 `UpdateCheckStore` 的回归场景红/绿对照（修复前 2 项失败→修复后 9/9）、WSLg 启动实测通过 |