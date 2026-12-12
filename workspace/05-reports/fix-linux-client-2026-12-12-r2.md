# 修复报告（第 2 轮）— linux-client：GUI 用户实测四缺陷

| 属性 | 值 |
|------|-----|
| 模块 | linux-client（platform 域） |
| 执行方式 | fix skill · 会话轨（§7.2 默认会话轨，未派多代理） |
| 变更类型 | 纯代码缺陷（UI 层；文档描述的期望行为=WinUI3 侧等价迁移，代码不符） |
| 日期 | 2026-12-12 |

## 问题陈述与根因（用户 WSLg 实测四缺陷）

| # | 现象 | 根因（实查） | 修复 |
|---|------|------------|------|
| 1 | rail 只有图标没文字；点击任一按钮后**全部按钮隐形** | `UpdateRailSelection` 用 `Application.Current.Resources["key"]` 顶层索引取画刷——该索引**不搜索 ThemeDictionaries**（已实证全部 Dt*Brush 在主题词典内）→ 恒 null → Foreground/Stroke 被清 null → SyncIconBrushes 清空图标、文字无前景 | `ThemedBrush(key)` 助手：`TryGetResource(key, ActualThemeVariant)` 按变体解析、Default 兜底；UpdateRailSelection 全部改经该助手 |
| 2 | Tab 头显示 `DevToolbox.App.ViewModels.ShellViewModel`；按钮（扫描登记/扫描本机等）禁用；列表空；碎文本 | 页面 DataContext 继承 Window 的 ShellViewModel，XAML 绑定页面自身 `VM.*` → 全部解析失败；Tab 头绑定失败回退显示 DataContext 类型名（即用户所见） | `NavigateToCore` 创建页面后 `page.DataContext = page`（根治） |
| 3 | logo 缺失（对比 Windows 客户端） | 双重：`Assets/app.ico` 未随 Linux 发布（csproj 无 Content、目录不存在）；BrandMark `ForegroundBrush` 默认值依赖 Loaded 时机的 WinUI 资源键（Avalonia 无此键）→ Fill=null 白块 | 补拷贝 app.ico + csproj Content Include；StyledProperty 注册默认值=品牌陶土色 `#a34b2a`；Fill 绑定改 RelativeSource Self |
| 4 | WSLg 下深色模式 | 平台限制：WSLg 不透传 Windows 深色偏好，`system` 解析为 Light | 非 App 缺陷；README 备案 + 设置页可手动切换；真机 Linux 桌面深色会跟随 |

## 连带修复（同根因/同机制）

- 内嵌控件（KeygenPanelControl/RemoteManagerControl/ChangeTable/RuntimeMark）构造器
  `DataContext = this`（各自 XAML 绑自身 VM/属性，同 #2 根因）
- rail 按钮样式从 `Grid.Resources` 移入 `Grid.Styles`（Avalonia 样式必须在 Styles
  集合；Resources 里的 Style 不生效——rail 无样式渲染的来源）
- BrandMark `Fill` 绑定改 `RelativeSource Self`

## 验证了什么（§7.4）

1. **编译**：全解决方案 0 错误；publish（linux-x64 self-contained）成功。
2. **受影响的测试**：无 UI 层测试（Core 39/39 不受影响，此前已过）。
3. **范围内规则扫描**：改动文件 ER-04/装饰符扫描零命中。
4. **部署实证**：dist/guirun 含 Assets/app.ico（ls 实证）；ThemedBrush 修复经
   编译验证；资源解析机制对照 Avalonia API（IResourceDictionary.TryGetResource）。

## 没验证什么（移交用户真机复核）

- **运行期视觉复核**：logo（chrome-bar + 任务栏）、页签标题（应显示「问题 N」）、
  按钮可用性、点击 rail 后选中态、深色切换——App 启动/保活依赖常驻 WSL 会话，
  我的 Windows 侧短会话启动被 WSL 空闲回收反复终止（行为已备案 README），
  **请从你的 WSL 终端启动**：`cd /mnt/d/Project/dev-toolbox/dist/guirun && DISPLAY=:0 ./DevToolbox.App`
- 未跑全量门控（未改 Core/服务端逻辑；win-x64 publish 0 错误即本轮编译口径）。

## 待跟进项

1. 用户复核后如仍有视觉差异（排版细节与 WinUI3 侧的像素级对齐），逐项发截图按 /fix 处理。
2. `layout 对比 Windows` 的系统性像素对齐（间距/字号/圆角）留 Gate 2 专项。
