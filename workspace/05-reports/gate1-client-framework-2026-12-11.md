# Gate 1 增量复检报告 — ProjectsPage 布局适配（D4 v1.2）

**模块**：client-framework（增量模式 · 用户确认方案 A+B）
**复检时间**：2026-12-11
**口径**：受影响项复检（/pipeline 增量，按 pipeline-definition §7.3 映射——本次变更类型为交互布局调整，仅触及 D4 PageSpec；PRD/API/领域模型零变更，沿用 2026-12-10 首轮 Gate 1 结论）

## 变更范围

D4 `interaction/local-developer/client-framework/client-framework.md` 修订至 v1.2：

1. §4 顶栏：5 按钮横排 StackPanel 回归 D4 §0 既有 `CommandBar` 规约——PrimaryCommands=扫描登记/重新扫描，SecondaryCommands 溢出=会话/移除登记/打开数据目录
2. §4 登记流：RegisterDialog `MinWidth` 420→360
3. 备案依据：WinAppSDK island 布局引擎缺陷（自然宽度排布、约束不传导、改 Width 子树不重排、ActualWidth>Width；2026-12-11 实测，2.6.5/2.7.2 × .NET 8/10 四组合复现）；目标=默认 1280×720 逻辑窗口下项目页与登记流完整可用

## 受影响项复检结果

| 编号 | 检查项 | 结果 | 说明 |
|------|--------|------|------|
| G1-04 | 交互设计覆盖页面类型 | PASS | ProjectsPage 仍为 hybrid（两列列表+详情四页签），页面类型与页签结构不变 |
| G1-05 | API 字段与交互规格字段对齐 | PASS | 字段绑定条目（displayName/rootPath/scanStatus/createdAt/lastScanAt/revision/issues[]）未改动 |
| G1-09 | 设计文档 changelog 已填写 | PASS | 更新记录表新增 v1.2 条目（含裁定依据与备案引用） |
| G1-11 | 跨阶段模型一致性 | PASS | §4 Action→API 8 方法引用完整（project.list/scanPreview/register/get/rescan/unregister/scanToolVersion/app.open），与 D3 §4.4.1 一致；组件映射回归 §0 既有 CommandBar 行（实现回归设计，非设计变更） |

未触及项：G1-01/02/03/06/07/08/10（PRD/API 完整性/状态机/枚举/路径规范）——本次零变更，沿用首轮 PASS 结论。

## 判定

**PASS**（受影响项 4/4 全过，无建议项，无 WARN）

## 备注

- 实现回归 CommandBar 属 F 阶段（本报告后执行），其结果由 Gate 2 增量复检覆盖
- 引擎布局缺陷已备案于 D4 v1.2 与 `DevToolbox.App.csproj` 注释；根因缓解（壳层钉扎+WM_SIZE 微调）已在 MainWindow.xaml.cs 落地
