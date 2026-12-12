# 修复报告（第 3 轮）— linux-client：RuntimeMark 图标不显示

| 属性 | 值 |
|------|-----|
| 模块 | linux-client（platform 域） |
| 执行方式 | fix skill · 会话轨（§7.2 默认会话轨，未派多代理） |
| 变更类型 | 纯代码缺陷（GUI 层；文档描述的期望行为=D4 §5 工具行图标，代码不符） |
| 日期 | 2026-12-12 |

## 问题陈述与根因（实查）

**现象**：运行时页各工具（node/java 等）的 logo 图标不显示（用户实测）。
**根因（实查）**：上一轮修复（e683066）给 `RuntimeMark` 构造器加了 `DataContext = this`
——而外部用法是 `<controls:RuntimeMark RuntimeName="{Binding Name}" .../>`（DataContext
= ToolRow）。Self 化后 `{Binding Name}` 找 **RuntimeMark 自身**（无 Name 属性）→ 绑定
失败 → RuntimeName 恒为默认空串 → `Render()` 只画 18px 灰色「·」回退小点 → 用户所见
「图标没有了」。
**对照**：RuntimeLogos 键与 Windows 侧完全一致（android/go/gradle/maven/node/python/rust；
java 两侧均为首字母回退徽标——非 Linux 回归）；RuntimeMark.axaml 自身无绑定（Render
为命令式绘制，由 RuntimeName 属性变更 + Loaded 驱动）→ 修复=移除 DataContext=this 即可。

## 改了什么

| 文件 | 变更 |
|------|------|
| `clients/linux/src/DevToolbox.App/Controls/RuntimeMark.axaml.cs` | 移除 `DataContext = this`，注释说明原因（外部 RuntimeName 绑定依赖父级 DataContext） |

## 验证了什么（§7.4）

1. **编译**：全解决方案 0 错误；publish（linux-x64 self-contained）成功并部署
   dist/guirun（22:41，文件时间实证）。
2. **受影响的测试**：无 Core 层改动（Core 39/39 结论沿用）。
3. **运行验证**：App 于 WSLg 启动运行中、0 Unhandled（app.log 实证）；
   Git 身份页渲染正常（用户截图所见）。
4. **范围内规则扫描**：改动单文件，ER-04 零命中。

## 没验证什么（移交用户复核）

- **运行时页视觉**：点击 rail「运行时」→ 7 个工具行的 RuntimeMark 图标
  （node/maven/gradle/android/go/python 的 Simple Icons 路径 + java 首字母回退）、
  每工具空态文案（HasNoInstallationRows NoticeBar）——远程模拟点击因窗口移动未命中
  （不再自动点击，避免干扰）。
- 未跑全量门控（未改服务端/Core）。

## 待跟进项

1. java 无品牌 logo：两侧一致为首字母回退（非回归）；如需 Java 官方 logo 可后续补
   RuntimeLogos["java"]（注意商标使用）。
2. 用户复核其余页面（Git 身份/设置/关于）如有视觉差异，发截图继续 /fix。
