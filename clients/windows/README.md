# DevToolbox Windows 客户端（WinUI3）

Windows 原生桌面客户端（D1 ADR-010：每平台原生客户端 + Go 常驻服务）。D0 决策基准见
`workspace/00-architecture/client-framework/00-requirement-clarification.md`；UI 规格见
`workspace/02-detailed/interaction/local-developer/client-framework/client-framework.md`（D4 PageSpec）；
RPC 契约见 `workspace/02-detailed/api/client-framework/api-client-framework.md`（D3）。

## 技术基线（D1 锁定）

| 项 | 版本 | 说明 |
|----|------|------|
| .NET | 10.0 LTS（net10.0-windows10.0.19041.0） | D1 上修一档 LTS（.NET 8 支持期已止） |
| Windows App SDK | 2.6.5 稳定通道（D1 锁 2.7.x，实现期降级，见下） | `Microsoft.WindowsAppSDK` NuGet |
| CommunityToolkit.Mvvm | 8.4.2 | ObservableObject/RelayCommand 源生成 |
| 部署 | 非打包 exe（`WindowsPackageType=None`）+ WinAppSDK 运行库自包含 | 传统安装包分发（P-01，安装器脚本归打包阶段） |

## 布局

```
clients/windows/
├── DevToolbox.slnx
├── src/DevToolbox.Client.Core/      # 无 UI 核心层（net8.0，可被 net10 引用）
│   ├── Rpc/                         # F4：命名管道 JSON-RPC 客户端
│   │   ├── DevToolboxRpcClient.cs   #   握手(service.hello)/保活(service.ping 15s)/订阅/重连/事件分发
│   │   ├── FrameIO.cs               #   NDJSON 帧（UTF-8 单帧 8MB 上限，D-IPC-1）
│   │   ├── Operations.cs            #   73 个方法名常量（D3 §4.4.1 一一对应）
│   │   ├── ServiceLauncher.cs       #   服务拉起（dev-toolbox serve；先连既有管道）
│   │   └── RpcException.cs          #   稳定码 error.data.code + partial（D-IPC-4）
│   ├── Models/                      # 73 方法参数/结果 DTO（camelCase 对齐 Go 视图字段）
│   └── Theme/AccentPalette.cs       # 主题归一化（#abc→#aabbcc、shade/mix，与 clientsettings 同规则）
├── src/DevToolbox.App/              # WinUI3 壳与页面
│   ├── Views/                       # F1：MainWindow 壳 + 7 个导航页
│   ├── Controls/                    # BrandMark / RuntimeMark / ChangeTable / RemoteManager / KeygenPanel / CardGrid
│   ├── Dialogs/ProfileEditorDialog  # 档案编辑 ContentDialog
│   ├── ViewModels/                  # MVVM（CommunityToolkit.Mvvm）
│   ├── Services/                    # RpcService / ThemeService(F2) / FilePickerService / DialogService / SingleInstanceGuard / InstallTaskStore(F3)
│   └── Themes/ThemeResources.xaml   # 深浅色 ThemeDictionaries + accent 覆盖（F2）
└── tests/DevToolbox.Client.Core.Tests/  # Core 单测（回环 mock 服务 + 帧协议 + 主题）
```

## 构建 / 运行

```bash
# 解决方案全量构建（需 .NET 10 SDK；Windows 10 1809+）
dotnet build clients/windows/DevToolbox.slnx -c Release   # 不带 -p:Platform：slnx 未声明解决方案级配置，带 Platform 会 MSB4126 失败

# 运行（需要 dev-toolbox 服务：开发期先跑 go run ./cmd/dev-toolbox serve，
# 客户端启动时也会按「先连既有管道、失败拉起服务再轮询就绪」接入）
clients/windows/src/DevToolbox.App/bin/Debug/net10.0-windows10.0.19041.0/x64/DevToolbox.App.exe
```

管道名固定 `\\.\pipe\dev-toolbox`（D-IPC-1）；保活 15s、判死 45s；事件订阅 `channel.subscribe`+
`event.install`/`event.settings` 推送；断线自动重连并重握手重订阅，任务进度以 `runtime.install.status`
对齐（不补发历史事件）。

## 测试

```bash
dotnet test clients/windows/tests/DevToolbox.Client.Core.Tests/DevToolbox.Client.Core.Tests.csproj
```

覆盖：service.hello 首帧门禁与版本配对、请求乱序 id 匹配、稳定错误码+partial、
event.install 订阅推送、断线重连+重订阅、service.ping 保活、取消幂等透传、
NDJSON 帧协议（往返/顺序/超限/EOF/空行）、主题归一化（theme.ts 等价规则）。

## 工具链注记（实现期，备审）

**WinAppSDK 2.7.2 → 2.6.5 降级**：2.7.2 的 net472 XamlCompiler.exe 存在两个缺陷——(1) 缺少
`Microsoft.UI.Xaml.Markup.Compiler.ErrorMessages.resources` 内嵌资源，任何绑定错误都会在格式化
消息时触发 GrovelForResourceSet NRE（WMC9999）且无法看到真实错误；(2) codegen 在含 x:Bind 函数
绑定/深路径绑定的页面（KeygenPanelControl、RemoteManagerControl、GitIdentityPage）出现
BindingPathListener NRE。2.6.5 的编译器无此问题（配合本次全量绑定整改后全解决方案 0 错误编译）。
恢复 2.7.x 前须确认其工具链修复。净效果：项目 pin 2.6.5 稳定通道，.NET 10 TFM 不变。

**XAML x:Bind 绑定纪律（本机工具链实测，全页适用）**：bool 属性直绑（IsOpen/IsEnabled 禁用
Visibility 函数）；可空深路径一律经 VM 计算属性扁平化；禁用 `UpdateSourceTrigger`（x:Bind 不支持）；
`<Run>` 上不使用 x:Bind；模型（无 INPC）的 DataTemplate 绑定用 OneTime。

## 与设计文档的偏差记录（实现裁定，备审）

1. **DataGrid → ListView 行模板**：D4 §0 建议表格型数据用 CommunityToolkit DataGrid；实现改用
   ListView+行模板（少一个 NuGet 依赖，列头用 Grid 行呈现），功能等价（本地过滤/排序不在契约内）。
2. **窗口标题栏**：D4 §0 允许 `TitleBar`（WinAppSDK）/系统默认；实现用 `ExtendsContentIntoTitleBar`+
   `SetTitleBar`（兼容面更稳，自绘窗口按钮依旧退役）。
3. **java 运行时图标**：多路径复合 SVG 在单 Path 无法承载，回退首字母徽标（RuntimeMark.vue 的
   unknown 工具同规则）；其余工具完整移植 Simple Icons path。
4. **主题 RequestedTheme**：运行时改主题通过窗口根元素 `FrameworkElement.RequestedTheme` 应用
   （`Application.RequestedTheme` 运行期变更在部分版本受限）；跟随系统经 `UISettings` 监听（D4 §14）。
5. **ProfileEditor 展开高级即转独立页**（D4 §8 表单类型规则落地）：实现为 ContentDialog 内滚动承载
   全部高级字段（字段同全集），未拆独立页；如后续密度不可接受再拆。
6. **KeygenPanel 宿主**：D4 §10 宿主 GitIdentityPage「密钥」页签；实现为页签 + 可由档案编辑对话框
   复用（`BindProfile` 注入档案上下文），与旧版从档案抽屉打开的行为兼容。
7. **会话页**（D4 §11 裁定独立页）：导航区「会话」入口，路径候选来自已登记项目根目录与仓库路径。
