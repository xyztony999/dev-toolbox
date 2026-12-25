# DevToolbox Linux 客户端（Avalonia）

Linux 原生桌面客户端（D1 ADR-011：每平台一个原生客户端 + Go 常驻服务）。D0 决策基准见
`workspace/00-architecture/linux-client/00-requirement-clarification.md`；UI 规格见
`workspace/02-detailed/interaction/local-developer/linux-client/linux-client.md`（D4 PageSpec）；
RPC 契约见 `workspace/02-detailed/api/linux-client/api-linux-client.md`（D3，与 Windows 侧
`api-client-framework.md` **零改名**，仅传输介质不同）。

Windows 侧客户端见 `clients/windows`（WinUI3）。两侧是**等价实现而非共享工程**（D1 附录D
裁定 / Gate 1 W1 终裁）：OS 差异经小型适配器隔离（GC-02），契约由 D3 文档统一。

## 技术基线

| 项 | 版本 | 说明 |
|----|------|------|
| .NET | 8.0（net8.0） | Core 层可被 net10.0 引用；App 层保持 net8.0 |
| Avalonia | 11.2.3 | `Avalonia` + `Avalonia.Desktop` + `Avalonia.Themes.Fluent` + `Avalonia.Fonts.Inter` |
| CommunityToolkit.Mvvm | 8.4.2 | 与 Windows 侧同版本 |
| 传输 | Unix domain socket | 与 Windows 命名管道平行（D-LNX-1~9） |
| 部署 | 自包含 / 框架依赖均可 | 打包 deb/rpm/tar.gz 由 `tools/packaging` 承担 |

## 布局

```
clients/linux/
├── DevToolbox.slnx
├── src/DevToolbox.Client.Core/        # 无 UI 核心层（net8.0）
│   ├── Rpc/                           # Unix socket JSON-RPC 客户端（F4）
│   │   ├── DevToolboxRpcClient.cs     #   握手(service.hello)/保活(service.ping 15s)/订阅/重连/事件分发
│   │   ├── FrameIO.cs                 #   NDJSON 帧（UTF-8 单帧 8MB 上限，D-IPC-1）
│   │   ├── Operations.cs              #   75 个方法名常量（与 D3 §4.4.1 一一对应；v1.2 检查更新增量 +2）
│   │   ├── ServiceLauncher.cs         #   服务拉起（dev-toolbox serve；先连既有端点）
│   │   ├── UnixTransport.cs           #   socket 拨号 + 端点路径回退链（D-LNX-2）
│   │   └── RpcException.cs            #   稳定码 error.data.code + partial（D-IPC-4）
│   ├── Models/                        # 75 方法参数/结果 DTO（camelCase 对齐 Go 字段；含 CheckUpdateResult）
│   └── Theme/AccentPalette.cs         # 主题归一化（与 clientsettings 同规则）
├── src/DevToolbox.App/                # Avalonia 壳与页面
│   ├── Views/                         # MainWindow 壳 + 7 个页面
│   ├── Controls/                      # NoticeBar(BrandMark/RuntimeMark/ChangeTable/RemoteManager/KeygenPanel)
│   ├── Dialogs/                       # RegisterDialog / ProfileEditorDialog / ConfirmWindow
│   ├── ViewModels/                    # MVVM（与 Windows 侧同名同类）
│   ├── Services/                      # RpcService/ThemeService/FilePicker/SingleInstance/WindowHost/DialogService
│   └── Themes/ThemeResources.axaml    # 深浅色 + accent（ThemeVariants）
└── tests/DevToolbox.Client.Core.Tests/# Core 单测（socket 回环 mock 服务 + 帧协议 + 主题）
```

## 构建 / 测试

```bash
# 全解决方案构建（需 .NET 8 SDK）
dotnet build clients/linux/DevToolbox.slnx -c Release

# Core 单元测试
dotnet test clients/linux/tests/DevToolbox.Client.Core.Tests/DevToolbox.Client.Core.Tests.csproj
```

覆盖：`service.hello` 首帧门禁与版本配对、请求乱序 id 匹配、稳定错误码 + partial、
`event.install` 订阅推送、断线重连 + 重订阅、`service.ping` 保活、取消幂等透传、
NDJSON 帧协议（往返/顺序/超限/EOF/空行）、主题归一化、检查更新契约（v1.2：两方法常量在
Op.All 的域段位置、CheckUpdateResult 含 null 字段反序列化、autoCheckUpdates 缺省、
app.checkUpdate 回环触发与类型化结果）。**45/45 通过（2026-12-25；基线 39 + 检查更新增量 6）**。

## 与 Windows 侧的已知差异（D4 §0 备案）

| # | 差异 | 说明 |
|---|------|------|
| A-1 | 表格承载 | WinUI3 侧 DataGrid→ListView 行模板；本侧直接 ListBox/DataGrid |
| A-2 | 对话框 | WinUI3 `ContentDialog` → Avalonia 独立 `Window.ShowDialog` |
| A-3 | 通知条 | WinUI3 `InfoBar` → 自定义 `NoticeBar`（Severity 四态） |
| A-4 | codegen NRE 规避 | WinUI3 §10 两处规避在本侧不需要（Avalonia 绑定全功能可用） |
| A-5 | 文件选择器 | `Windows.Storage.Pickers` → `TopLevel.StorageProvider` |
| A-6 | 系统主题监听 | `UISettings` → Avalonia 平台设置等价物 |
| A-7 | 壳层 stage | WinUI3 `Frame.Navigate` → `ContentControl` + CurrentPage 切换 |
| A-8 | 剪贴板 | WinRT `DataPackage` → `TopLevel.Clipboard.SetTextAsync` |
| A-9 | 单实例 | 命名 Mutex（Windows `Local\` 语义在 Linux 不可移植） |
| A-12 | **检查更新提示条承载（v1.2）** | WinUI3 侧 InfoBar 自带动作按钮与 Closing 事件；本侧 `NoticeBar`（A-3）扩展 `ActionLabel`/`ActionRequested`/`Closed` 承载关于页提示条的「打开发布页」与关闭同步；rail 红点按 A-11 用 8px Ellipse。已回填 PageSpec §17（A-12）。 |

检查更新（v1.2）落点：Core `Models/UpdateModels.cs`（CheckUpdateResult + trigger/status 常量）与
`Rpc/Operations.cs` 两个新方法常量（settings.setUpdateCheck 在 settings 域段、app.checkUpdate 在
app 域段）；App `Services/UpdateCheckStore.cs`（运行期红点/提示条共享状态）、壳层握手后延迟 5s
自动检查 trigger=auto 每次运行至多一次（`ShellViewModel`）、关于页检查按钮与五态呈现
（`AboutPage`/`AboutViewModel`）、设置页第 6 区块「启动后自动检查更新」开关（`SettingsPage`/
`SettingsViewModel`）。窗口判定、开关门禁、版本比较都在服务端，客户端只触发与展示。

## 待办（Gate 2 前后）

- 对真实 Go 服务的 RPC 往返冒烟（启动 `dev-toolbox serve` 后逐域跑通）；客户端窗口尺寸实测。
- Linux 打包链（`tools/packaging/build-linux-packages.sh` 的 GUI 依赖行按 Avalonia 运行时重写）。
- release.yml 的 Linux 目标恢复（GUI + CLI）。

## 真实链路冒烟（2026-12-12，WSL2 Ubuntu-24.04 真内核实测）

交叉编译 `dev-toolbox serve`（linux/amd64）与自包含冒烟客户端（`smoke/`，linux-x64
self-contained publish）在 WSL 内对跑：

- **14/14 方法往返 PASS**：service.hello（frame=1 compat=compatible）/ app.info /
  settings.get / settings.toolStatuses / project.list / runtime.getUserState /
  git.listProfiles / git.keyList / git.bootstrap / git.scanRepos / runtime.discover /
  runtime.install.options / channel.subscribe / channel.unsubscribe
- **稳定业务错误也正确传达**：git.keyList 未带 keyType → `GIT_KEYGEN_PARAMS_INVALID`
  （证明 error.data.code 在链路上完好）
- **权限实证**：socket 文件 `600`、目录 `700`（D-LNX-3）
- **单实例实证**：第二实例打印 `dev-toolbox service already running` 并**退出码 0**秒退，
  首实例不受影响（D-LNX-4）
- **诊断日志**：`listening on /home/<user>/.local/state/dev-toolbox/service.sock`
  （本次冒烟中发现并修复：此前恒打印 Windows 管道名，Linux 上误导排障）

未覆盖（留待真机桌面）：客户端窗口 UI 冒烟、三档窗口尺寸实测、敏感操作审计。

## GUI 冒烟（2026-12-12，WSLg + Windows 桌面实测）

`DevToolbox.App`（linux-x64 self-contained publish）经 WSLg 在 Windows 桌面渲染成功：

- 窗口存活（进程常驻，非会话内闪退）；chrome-bar + rail + stage 壳层渲染
- 服务进程被客户端自动拉起（`dev-toolbox serve`），`service.hello` 握手
  `kind=client version=0.2.0` 一次通过
- **RuntimeSettingsPage 全页渲染正常**（发现与登记 / DevSwitch 迁移区块 /
  运行时条目表头 / 确认导入流）——该页正是首轮 GUI 冒烟的崩溃点，
  修复函数绑定后渲染通过
- 运行期 0 Unhandled 异常

**GUI 冒烟揪出并修复的三处缺陷**（首轮 14/14 方法冒烟覆盖不到 UI 层）：
1. WinUI x:Bind 函数绑定（`{Binding local:Ui.X(args)}`，20 处）→ Avalonia
   `IValueConverter` 资源 / `!` 取反 / `x:Static`（规则已入 converter）
2. 页内联 `ContentDialog` → `Window` 嵌套非法（TopLevel 不能作子元素）→
   删除死代码块，改用独立 Window `ShowDialog`（converter 规则：RENAME 前整块移除）
3. rail 壳层 `Grid` 被 converter 包 `Border` 后 code-behind 强转崩溃 →
   按实际类型解包

修复过程中 converter 增补 6 组规则（函数绑定转换、内联对话框移除、转换器资源
自动注册、Style Selector 化保留 x:Key、StackPanel 视觉属性剥离、NumberBox/
MenuFlyoutSeparator/MenuItem.Text 等 WinUI 专有映射），移植工具具备可重复执行性。

## 已知 WSL 生命周期行为（非 App 缺陷）

- **WSL 发行版空闲回收**：从 Windows 侧以短会话（`wsl -e ... &`）启动 GUI，会话结束后
  WSL 回收进程树——App 会随之退出。**正确启动方式是从常驻 WSL 终端运行**：
  `DISPLAY=:0 ./DevToolbox.App`（或打包后的桌面入口）——终端会话期间 App 常驻。
- **深色模式**：WSLg 不透传 Windows 深色偏好，`system` 解析为 Light。真机 Linux
  桌面（GNOME/KDE 深色）会跟随；也可在 App 设置页手动切换。

## rail 选中态的资源解析（2026-12-12 修复）

`UpdateRailSelection` 此前用 `Application.Current.Resources["key"]` 顶层索引取
画刷——该索引**不搜索 ThemeDictionaries**，而全部 `Dt*Brush` 都在主题词典里，
恒返回 null → Foreground/Stroke 被清空 → 点击任一 rail 按钮后**全部按钮隐形**
（用户实测）。修复：`ThemedBrush(key)` 经 `TryGetResource(key, ActualThemeVariant)`
按变体解析，Default 兜底。

## rail 选中态实现说明（2026-12-12 四轮修复）

rail 按钮为 RadioButton（GroupName=DtRail）+ 模板覆写（去 Fluent 圆形指示器）：
选中态视觉完全由样式驱动——`:checked` 伪类设背景/文字色。code-behind 只做导航，
不操作画刷（此前 Resources 顶层索引/TryGetResource 取主题词典画刷两条路都不可靠，已弃用）。
**不再显示选中竖条**（2026-12-25 用户裁定，差异备案 A-13）：WinUI3 侧 rail 选中项
左侧有 2px accent 竖条（贴 rail 边缘、整段高度）；移植时把它放进了按钮内容区左缘并留了
上下边距，观感像一条孤立的竖线，已连同 code-behind 里同步其可见性的代码一并去掉。
注意图标与文字显式绑 `DtRailInkBrush`，选中项目前只靠底色区分（`DtAccentStrongBrush`
的前景色设置不生效）。

窗口基线：Width=1200/Height=800，MinWidth=1024/MinHeight=680。
WSLg 不透传 Windows 深色偏好与 DPI 缩放（系统主题解析为 Light、DPI 96）——
真机 Linux 桌面会跟随系统；深浅色也可在设置页手动切换。
