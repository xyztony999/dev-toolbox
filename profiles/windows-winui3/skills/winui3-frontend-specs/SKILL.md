---
name: winui3-frontend-specs
description: Windows WinUI3 客户端的页面/控件/ViewModel/DTO 映射规格与契约对齐验收清单。
---

# Windows WinUI3 前端规格

先按引擎要求完成激活链绑定，读取 `{ws.interaction}`（D4 PageSpec，UI 事实源）、`{ws.api}`（D3 RPC 契约，接口事实源）、本栈规则与业务规则。以业务 slots.frontend_root（当前为 `clients/windows`）为工作目录。

## 目录与文件约定

| 层 | 位置 | 职责 |
|----|------|------|
| Core | `src/DevToolbox.Client.Core/Rpc`、`Models`、`Theme` | 无 UI 依赖：`DevToolboxRpcClient`（握手/保活/订阅/重连/事件分发）、`FrameIO`（NDJSON 帧）、`Operations`（方法名常量，与 D3 一一对应）、`ServiceLauncher`、`RpcException`（稳定码 + partial）、DTO、主题归一化 |
| App 壳 | `src/DevToolbox.App/Views/MainWindow` | chrome-bar + rail + stage(Frame)；导航项与 D4 壳规格一致 |
| App 页面 | `Views/<Name>Page.xaml` + `ViewModels/<Name>ViewModel.cs` | 一个页面一对文件，页面只绑定 VM |
| 内嵌区 | `Controls/<Name>Control.xaml` + 对应 ViewModel | 页签/对话框内复用的功能区（远程管理、密钥面板、档案编辑等） |
| 服务 | `Services/` | RpcService、ThemeService、FilePickerService、DialogService、SingleInstanceGuard、InstallTaskStore |
| 主题 | `Themes/ThemeResources.xaml` | 深浅色 ThemeDictionaries + accent 覆盖 |

## PageSpec → 实现映射规则

1. D4 每个页面条目必须落到一对 Page+ViewModel；页面类型（列表/表单/详情/内嵌区）决定骨架（ListView 行模板 / ContentDialog 表单 / 双列详情 / 页签内嵌）。
2. 每个 Action 必须绑定 D3 中存在的方法名；不得臆造方法名，也不得把退役方法当可用能力展示。
3. 列表型数据用 ListView + 行模板呈现（列头用 Grid 行）；过滤/排序不在契约内时不得自行加入隐含语义。
4. 表单型数据先预览后执行：破坏性操作必须带显式 confirm，文案写清结果与下一步（ER-04）。
5. 错误呈现：稳定码 → 用户可读文案的映射集中在一处；`partial` 结果必须展示已完成部分与失败部分，不得整体报错掩盖部分成功。

## 契约对齐清单（标记前端完成前逐项过）

- [ ] 方法名与 D3 §4.4.1 清单一一对应，无臆造、无遗漏（含通知订阅）
- [ ] 请求/响应字段与 DTO 一致（camelCase 对齐 Go 视图字段），无客户端侧私有字段伪装为服务端能力
- [ ] 错误码集合一致；confirm 门禁与服务端强制项一致（客户端多要求可以、少要求不行）
- [ ] 长时操作的进度事件、取消与重连语义一致；断线后以 status 对齐而不是补发
- [ ] 主题语义与旧客户端等价迁移，深浅色 + accent 三态齐备
- [ ] 空/加载/错误/冲突/部分失败/权限缺失六态覆盖

## 验收清单

1. `dotnet build clients/windows/DevToolbox.slnx -c Release` 全解决方案 0 错误。
   **不得带 `-p:Platform=x64`**：`.slnx` 未声明解决方案级配置，带 Platform 会 MSB4126 失败（2026-12-12 实测；错误写法曾写入本栈 profile，已回改为不带 Platform）。
2. Core 单元测试通过（握手与版本配对、帧协议、稳定码+partial、订阅推送、断线重连、保活、取消幂等透传、主题归一化）。
   **实测基线**（2026-12-12，.NET SDK 10.0.405）：`dotnet test clients/windows/tests/DevToolbox.Client.Core.Tests/DevToolbox.Client.Core.Tests.csproj -c Release` → 39 通过 / 0 失败 / 0 跳过。低于此数先怀疑自己改坏了，不要顺手改断言。
3. 对真实 Go 服务的 RPC 往返冒烟（启动服务端 `serve` 子命令，逐域跑通主路径）；未执行必须如实标注为未覆盖。
4. 窗口尺寸三档实测（窄窗/默认 1280×720/宽窗）：主操作完整可达、长文本换行、卡片换行与右缘 padding 正常。
5. 敏感操作不进日志与广播；卸载/安装路径不写注册表与 PATH。