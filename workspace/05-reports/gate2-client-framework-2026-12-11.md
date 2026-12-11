# Gate 2 增量复检报告 — ProjectsPage 布局适配实现（D4 v1.2 → F）

**模块**：client-framework（增量模式 · /pipeline 会话编排 · WARN 策略=继续并记录）
**复检时间**：2026-12-11
**口径**：受影响面复检（GR-01 /pipeline 增量口径=本次交付改动文件：`ProjectsPage.xaml`、`MainWindow.xaml`、`MainWindow.xaml.cs`、`DevToolbox.App.csproj` 注释、D4 v1.2）

## 变更范围（F 实现）

1. §4 顶栏命令区收纳：常驻=扫描登记/重新扫描（普通 Button），次操作收「更多」MenuFlyout（会话/移除登记/打开数据目录）——原方案 CommandBar 经窄窗实测否决（Infinity 排布，见文末增补节）
2. RegisterDialog 内容 `MinWidth` 420→360
3. TabView 动态 MaxWidth（LayoutMetrics 随窗口广播，见文末增补节）+ `HorizontalAlignment=Left`（内容区自然宽度钳制）
4. 壳层布局缺陷缓解保留：RootGrid/ContentHost 钉扎（Win32 GetClientRect/GetDpiForWindow 事实源）+ 500ms 校准与漂移哨兵 + 导航/数据就绪时点 ±1px 交替 WM_SIZE 微调（不还原——还原动作本身触发坏通道重排，实测会再次弄坏布局）

## 复检结果

| # | 检查项 | 结果 | 证据 |
|---|--------|------|------|
| GR-02 | 编译通过 | PASS | `dotnet build -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:SelfContained=true -p:WindowsAppSDKSelfContained=true -p:WindowsPackageType=None` exitCode=0（0 错误 336 警告均为既有 MVVMTK0045/CS8632/WMC1506） |
| 启动实测 | 命令区渲染 | PASS | UIA 实测：AppBarButton「扫描登记」「重新扫描」完整可见（120px，图标+文字）；溢出按钮「更多选项」在位；命令区自然宽度从 5 按钮横排（>640 逻辑）收敛至 ~260 逻辑 |
| 启动实测 | 溢出菜单交互 | PASS | UIA Invoke「更多选项」→ 菜单弹出，「会话」「移除登记」「打开数据目录」三项 AppBarButton 全部可达（197px 完整渲染） |
| 启动实测 | 内容区适配 | PASS | TabView 实测 1242px ≤ MaxWidth 1000 逻辑（原自然宽 1411px 被钳制）；概览卡长文本正常换行（"…改哪个由你决定。"完整）；卡片圆角边框完整、右缘 padding 恢复；更小窗口（客户端 ~1418 逻辑）下全部功能可见——用户原始诉求（拉大窗口才能看全）解除 |
| ER-04 | 文案自然性 | PASS | 新增用户可见文案=按钮/菜单标签（扫描登记/重新扫描/会话/移除登记/打开数据目录）全部为动作文字；grep 感叹号堆叠/空洞夸赞/系统腔 0 命中 |
| GR-05 | 前后端契约 | PASS | 零接口变更：5 个命令绑定同一 VM Command→同一 RPC 方法（project.scanPreview/register/rescan/unregister、app.open、session 导航），仅 UI 容器更换；D4 v1.2 §4 Action→API 8 方法引用完整 |
| 产品纪律 3/4/8 | 凭据/逻辑归属/迁移备份 | PASS | 本次为纯 XAML 布局改动，不触及凭据、业务逻辑与迁移流 |
| 测试 | 受影响测试 | PASS（采信口径） | 本次改动为 App 层 XAML+壳层布局代码，Core 层（Rpc/Models/Theme）零改动——Core 34 测试结论沿用（W-5 裁定跳过 dotnet test 沿用）；App 层无单测基建，验证以编译+启动实测承担 |

## 已知残留（如实回报）

- 内容宿主右缘 padding 在部分坏通道重排后仍可能被吞 40px（引擎 arrange 缺陷）；壳层哨兵+微调已覆盖启动与切页时点，用户手动拖拽窗口尺寸时由 WM_SIZE 通道自愈（实测）
- RegisterDialog 窄化的视觉验证需人工点「扫描登记」（FolderPicker 为原生对话框，无法安全自动化），XAML 编译已验证；留待用户首登时确认

## 判定

**PASS**（无 CRITICAL、无新增 WARN；ER-04 与产品纪律 3/4/8 过、GR-05 零契约变更、编译与启动实测过）

按入口确认的 WARN 策略（继续并记录）：本轮无 WARN 项需要记录。

## 增补（2026-12-12）：W-5 根因闭环

用户要求排查 W-5（testhost 收尾「崩溃/挂起」）。实测破案：

- **现象修正**：非崩溃，是**挂起**（单跑 FrameIOTests.MultipleFrames 100% 挂死 300s+；「测试主机进程崩溃」为外杀时的中止文案）。
- **根因（生产级）**：`FrameReader.ReadFrameAsync` 一次 `ReadAsync` 读到多条消息（NDJSON 多行合读）时只取首行，**换行后已读入 64KB 缓冲的字节直接丢弃**——后续帧丢失；对端不再补发时读循环永久等待。真实服务端连发响应+事件同样受影响。
- **历史「34/34」为假象**：FrameIOTests 5 项（首轮报告记「FrameIO 3 项」有误）从未跑完——xunit 汇总仅含已完成的 34 项（Accent 25 + Loopback 9）；挂死的 FrameIO 5 项被吞。修复后**39/39 真实通过**。
- **修复**：①FrameReader 跨调用保留换行后剩余字节（`_leftover`，NDJSON 标准读法）；②MockGoService/DevToolboxRpcClient 管道收尾竞态（pending IO 时抢先 Dispose 的 AV 风险 / 管道从不显式 Dispose 留给 finalizer）→ cancel → join（超时兜底）→ 显式收尾。
- **验证**：本地 8 轮 `dotnet test -c Release -p:Platform=x64` 全部干净退出（5s/轮，无中止无挂起）；CI 测试步骤恢复（commit 8c98ca1）。


## 增补（同日）：自适应缩放修复与 CommandBar 否决

用户实测反馈：改变窗口大小后内容消失、无法自适应。根因定位与修复：

1. **CommandBar 否决**：窄窗（1280）实测 CommandBar 整体被排布为 Infinity 矩形（UIA：应用栏/应用栏按钮 X/Y/W/H 全为 Infinity，按钮不可见）——其动态溢出计算在 island ∞ 约束通道下崩溃。改用普通 Button 组合：常驻=扫描登记/重新扫描，次操作收「更多」MenuFlyout（会话/移除登记/打开数据目录）。
2. **内容区真自适应**：引擎唯一可靠尊重的约束通道是 MaxWidth 钔制——新增 `LayoutMetrics`（命名空间级静态类）随窗口逻辑宽广播内容列上限（clientLogical-448，下限 360），ProjectsPage TabView.MaxWidth 动态消费。
3. **多尺寸实测**（SetWindowPos 模拟 + UIA）：client 1902→1262→1082→1902 四档，TabView 实际宽 1242→771→591→1242 跟随窗口、恒在客户区内，内容不再消失；1280×820 小窗截图确认全部功能可见。
4. **最小化/还原路径**：实测最小化（GetClientRect 0x0）→还原 1920 后 TabView 恢复 1242、右缘余量正常。
5. **哨兵移除**：ActualWidth 在坏通道下不可信（漂移时读数与渲染不符），哨兵无效果且在拖拽重排期间与引擎竞争，已移除；保留 500ms 钉扎校准（尺寸变化才赋值+强制重排）与导航/就绪时点 ±1px 交替微调。

改动面新增：`MainWindow.xaml.cs`（LayoutMetrics 类）、`ProjectsPage.xaml.cs`（消费广播）。判定维持 PASS。
