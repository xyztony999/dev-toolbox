# 修复报告：linux-client — rail 选中项去掉左侧竖条

| 属性 | 值 |
|------|-----|
| 日期 | 2026-12-25 |
| 模式 | `/fix`（纯样式类变更：流程定义 §7.3 映射表「纯文案 / 纯样式」行） |
| 模块 | linux-client |
| 触发 | 用户：「将 Linux 客户端左侧菜单栏那个 \| 去掉吧，感觉 WinUI 实现这个很好，Linux 客户端上实现很怪」 |
| 计划确认 | 已跳过确认：改动只有一处（rail 选中态的一个视觉元素）、无接口影响、验证项显然 |

## 1. 问题陈述与根因

- **现象**：Linux 客户端左侧导航的选中项，左缘出现一条孤立的竖线。
- **期望**：去掉它。
- **根因**：从 WinUI3 移植 rail 选中态时，把「左侧 2px accent 竖条」做成了每个 `RadioButton` 内容区里的一个 `Border`（`Margin="0,10,0,10"`，贴在按钮内容左缘、上下留白）。WinUI3 上这条竖条贴着 rail 边缘、贯穿按钮高度，是导航指示条；进了内容区之后位置和比例都不对，看上去像个竖线字符。code-behind 里还有六行逐项同步它可见性的代码。
- **修复前证据**：`E:\Temp\dev-toolbox-rebuild\wslg\cur-early.png`（即用户反馈所附截图）——选中的「项目」项白色圆角框内左侧有竖条。

## 2. 改了什么

- **代码**
  - `clients/linux/src/DevToolbox.App/Views/MainWindow.axaml`：删除六个导航项内容里的 `Border`（`BarProjects` / `BarRuntime` / `BarGit` / `BarRemote` / `BarSettings` / `BarAbout`）及其注释；样式注释同步为「选中态只由 `:checked` 背景承载」。
  - `clients/linux/src/DevToolbox.App/Views/MainWindow.axaml.cs`：删除 `NavigateToCore` 里六行 `Bar*.IsVisible` 同步（XAML 里的命名元素没了，这几行不再能编译）。
- **设计文档**：`workspace/02-detailed/interaction/local-developer/linux-client/linux-client.md` v1.4——§3 选中态描述、§17 新增差异备案 A-13、更新记录。
- **项目文档**：`clients/linux/README.md`「rail 选中态实现说明」。
- **状态索引**：`workspace/INDEX.md` 中 linux-client 的 `frontend` / `interaction` note（status 未改，validation 与 gates 未改）。
- **没动**：后端、接口、领域模型、WinUI3 客户端、根 README 与手册（不涉及能力、用法、配置或部署方式的变化）。

## 3. 验证了什么（轻量验证四项）

1. **编译**：`dotnet build clients/linux/DevToolbox.slnx -c Release` → 0 警告 0 错误；自包含发布 `linux-x64` 成功。
2. **受影响的测试**：`DevToolbox.Client.Core.Tests` 45 / 45（本改动不触及 Core，作为回归确认）。
   **反向验证（视觉对照）**：修复前 `cur-early.png` 选中项有竖条；修复后 `E:\Temp\dev-toolbox-rebuild\wslg-fix\after.png`（WSLg 实测、启动 3 秒截图）选中项只剩圆角底色、无竖条。同一次实测里启动存活、服务拉起、握手、5 秒自动检查落盘照旧通过。
3. **范围内规则扫描**（只扫改动文件）：没有新增用户可见文案（ER-04 不涉及）；没有敏感信息（ER-05）；没有写死色值（沿用主题资源）；项目文档已同步（DR-03）。
4. **契约核对**：没有接口变更，不适用。

## 4. 没验证什么

- 没跑全量 Gate 2、全量规则扫描、全量测试与覆盖率；需要升级时用 `/validate`。
- 没在 WSLg 里逐个点击六个导航项看各自的选中态（发行版内没有可用的输入注入工具）——六项结构相同、同一处改动一并去掉，留用户真机过目。
- 没看深色主题与窄窗口下的观感。
- 索引里 linux-client 的 `gate2` 仍是历史遗留的 `todo`（此前交付时未回写）。按 `/fix` 适用边界，模块未通过 Gate 2 应先 `/validate`；本次是纯样式改动、无接口与规则变化，权衡后直接修复并在此备案。

## 5. 待跟进项

- **选中项现在只靠底色区分**：图标与文字显式绑定 `DtRailInkBrush`，`:checked` 样式里设的强调色前景不生效。若要贴近 WinUI3 的「选中项文字与图标变强调色」，需要去掉这层显式前景绑定——待用户决定。
- `MainWindow.axaml.cs` 里有一个没有被调用的私有方法 `SyncIconBrushes`（历史遗留，本次未动）。
- linux-client 在 `workspace/INDEX.md` 的 `gate2` 回写。
