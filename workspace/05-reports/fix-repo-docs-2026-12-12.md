# 修复报告 — repo-docs（陈旧状态表述与目录描述矛盾）

| 属性 | 值 |
|------|-----|
| 模块 | repo-docs（platform 域，本轮 /design 交付） |
| 执行方式 | fix skill · 会话轨（§7.2 默认会话轨，不派多代理） |
| 变更类型 | 纯文案（`{engine.doc.pipeline-definition}` §7.3 映射表末行） |
| 日期 | 2026-12-12 |

## 问题陈述与根因

**现象**：旧客户端已被移除、Windows 客户端（clients/windows）已交付并通过 Gate 1/2，但知识入口与仓库结构描述仍是「产品尚未实现」「WebView + Vue 3 + Ant Design Vue 技术路线」「未执行 Gate 1/2」；README 双语「仓库结构」同时把 `profiles/` 与 `workspace/` 描述为 D0–D4 设计与 Gate 报告的持有者，读者无法判断哪个是事实源。
**根因**：产品形态、交付状态与 workspace 布局先后变化（client-framework 流水线落地 → 设计工作区从 `profiles/dev-toolbox/workspace/` 迁到根 `workspace/`），而知识入口（`profiles/dev-toolbox/CLAUDE.md`，即 CLAUDE.md 的 @import 注入源）与 README 目录描述未随这些变化同步。它不是代码缺陷，是"文档落后于事实"。
**期望**：任何会话读知识入口或 README，拿到的都是当前事实——Windows/WinUI3、已交付、现行 {ws} 在根 `workspace/`。

## 改了什么

| 文件 | 小节 | 变更类型 |
|------|------|------|
| `profiles/dev-toolbox/CLAUDE.md` | 首段（技术路线与产品状态） | rule_added（文案） |
| `profiles/dev-toolbox/CLAUDE.md` | 末行（工作区状态） | rule_added（文案） |
| `profiles/dev-toolbox/knowledge/architecture-choices/index.md` | L5 技术路线陈述、L11 平台矩阵 | rule_added（文案） |
| `AGENTS.md` | 第 3 行 | rule_changed（文案） |
| `README.md` | 仓库结构 `profiles/` 与 `workspace/` 两行 | rule_changed（文案） |
| `README.en.md` | Repository layout 同两行 | rule_changed（文案） |

未改任何代码、接口、枚举、状态机；D0–D4 设计文档（本轮 repo-docs 产物）与 Gate 1 报告不变。

## 验证了什么（§7.4 四项）

1. **编译**：`go build ./...` exit=0（本次无代码改动，作为未被波及的 sanity 检查）。
2. **受影响的测试**：不适用——改动文件全部为 `.md`，无测试面受影响。
3. **范围内规则扫描**（只扫本次改动 14 个文件的 CRITICAL 口径）：ER-04 禁用词表（「操作成功完成 / 这是一个错误 / 太棒了」等）零命中；emoji/装饰符 scan 仅命中 README 原有的 `✓/✗/⚠/⊕` 扫描结果符号（既有行，非本次引入，属领域符号而非装饰性 emoji）。
4. **契约核对**：不适用——无接口变更（G1-11 不涉及，D3 契约零变更）。

## 没验证什么

- 未跑全量规则扫描（GR-01 /fix 口径：只扫本次改动文件，范围外代码沿用上次 Gate 2 结论）。
- 未跑全量测试（`go test ./...` 与客户端 `dotnet test`），本次也无代码改动。
- 未跑覆盖率，未调用 validation skill 的全量 Gate 2。要升级时用 `/validate`。

## 待跟进项

1. `tools/packaging/build-linux-packages.sh`：release.yml 已不再调用，但按用户 2026-12-12 裁定**保留**（保留未来重新编译 Linux 客户端的能力，重新启用前大概率需调整）；如届时启用需先验证脚本与当前 `clients/windows` 布局的匹配性。
2. 激活栈规则/编排 agent 挂载物（`.claude/rules/go-core-rules.md`、`webview-frontend-rules.md`、`webview-frontend-orchestrator.md`）仍含 WebView/Vue 专名，属 D0 §7 第 6 项的「栈资产治理」流水线外跟进（需按 engine-cli stack 流程建档，不随 /fix 修改）。
3. `NOTICE` 仍描述 `third_party/webview_go`（目录确实保留，事实陈述为真）；`internal/desktop/ui/index.html` 为旧宿主构建遗留（未纳入 git、已无人产出），`tools/icongen/main.go:175` 仍写 `internal/desktop/icon.ico`——均为 client-framework 模块的历史残留，改动涉及代码，未纳入本次 /fix。