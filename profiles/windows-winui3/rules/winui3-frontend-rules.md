# Windows WinUI3 原生客户端工程规范

- WU-01：客户端为 Windows 原生 WinUI3 应用（.NET 10 LTS + Windows App SDK + CommunityToolkit.Mvvm）。不得回退 WebView/Electron 或跨平台 Web 宿主；平台差异只存在于 `clients/windows` 之内，Go 服务层不得引入客户端专有分支。
- WU-02：客户端与 CLI 共用同一个 Go 应用服务（命名管道 JSON-RPC）。客户端不得直读用户配置与状态文件、不得另建一份业务规则；契约事实源是 `{ws.api}` 的 RPC 设计文档（73 方法 + 2 通知），新增页面操作前先在契约里定位方法，逐方法对齐后才算完成（GR-05）。
- WU-03：分层纪律——`DevToolbox.Client.Core` 无 UI 依赖（DTO / Rpc / Theme 归一化），`DevToolbox.App` 只做展示与发起。新 RPC 方法先进 Core 的 Operations/Models，再进 App 的 ViewModel 与视图；不得把协议细节泄漏到 XAML 代码后置。
- WU-04：XAML `x:Bind` 绑定纪律（本机工具链实测，全页适用）：禁用函数绑定；禁用 `UpdateSourceTrigger`（x:Bind 不支持）；`<Run>` 上不使用 x:Bind；可空深路径一律经 VM 计算属性扁平化；无 INPC 的模型在 DataTemplate 里用 OneTime。违反会在 XamlCompiler codegen 阶段炸 NRE 而不是干净报错。
- WU-05：工具链版本钉住——Windows App SDK 锁 2.6.5 稳定通道（2.7.2 的 net472 XamlCompiler 存在内嵌资源缺失导致 WMC9999，以及 codegen 在函数绑定/深路径页面上的 BindingPathListener NRE）。升版必须先在真机跑全解决方案编译验证，并把结论写入 `clients/windows/README.md` 备案。
- WU-06：布局纪律——island 布局引擎在自然宽度排布上有缺陷，页面必须显式做宽度钳制与换行；默认 1280×720 逻辑窗口下主操作必须完整可达（次操作可收进溢出菜单）。改壳层或改卡片/命令区必须多尺寸实测（窄窗/默认/宽窗三档），不允许只看一档就宣称通过。
- WU-07：壳层纪律——现行壳层是 chrome-bar + rail + stage(Frame)；NavigationView 已因其内容区对 Frame 的 ∞ 约束测量缺陷退役，此前的钉扎、Canvas 包裹、LayoutMetrics、防抖重建等补丁一律不再回退使用。改导航结构需复测尺寸三档与服务握手时序。
- WU-08：主题纪律——深浅色走 ThemeDictionaries + accent 覆盖；运行期改主题经窗口根元素 `FrameworkElement.RequestedTheme`；跟随系统经 `UISettings` 监听。主题归一化（`#abc`→`#aabbcc`、shade/mix）规则与服务端 clientsettings 同源，两端不得各写一套。
- WU-09：长时操作纪律——进度经 `event.install` 订阅推送，取消幂等透传，重复触发有防抖；UI 线程不得被同步等待阻塞。断线自动重连并重握手、重订阅，任务进度以 `runtime.install.status` 对齐，不宣称补发历史事件。
- WU-10：凭据与敏感数据（token、签名私钥、账号选择结果）不得进入 UI 可观察状态、日志、事件广播或错误详情；敏感操作必须保留显式确认门禁（产品纪律 3、8）。
- WU-11：验证纪律——至少执行全解决方案编译 0 错误 + Core 单元测试；不得用「编译通过」冒充对真实 Go 服务的 RPC 往返验证（需对真实服务端 `serve` 命令联测，未做就如实标注未覆盖）。用户可见文案遵守引擎 ER-04：直白、说清结果与下一步，禁 AI 味。

前端根来自业务 slots.frontend_root（当前为 `clients/windows`）；构建命令以仓根为工作目录。