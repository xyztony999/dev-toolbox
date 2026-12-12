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
│   │   ├── Operations.cs              #   73 个方法名常量（与 D3 §4.4.1 一一对应）
│   │   ├── ServiceLauncher.cs         #   服务拉起（dev-toolbox serve；先连既有端点）
│   │   ├── UnixTransport.cs           #   socket 拨号 + 端点路径回退链（D-LNX-2）
│   │   └── RpcException.cs            #   稳定码 error.data.code + partial（D-IPC-4）
│   ├── Models/                        # 73 方法参数/结果 DTO（camelCase 对齐 Go 字段）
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
NDJSON 帧协议（往返/顺序/超限/EOF/空行）、主题归一化。**39/39 通过（2026-12-12）**。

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
