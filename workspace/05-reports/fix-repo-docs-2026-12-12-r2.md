# 修复报告（第 2 轮）— repo-docs：merge-direction 平台表述对齐代码事实

| 属性 | 值 |
|------|-----|
| 模块 | repo-docs（platform 域） |
| 执行方式 | fix skill · 会话轨（§7.2 默认会话轨，未派多代理） |
| 变更类型 | 纯文案（{engine.doc.pipeline-definition} §7.3 映射表末行） |
| 日期 | 2026-12-12 |
| 触发 | 上一轮交付时挂起待确认项：`docs/merge-direction.md:42` 的 Linux shell 表述 |

## 问题陈述与根因

**现象**：`docs/merge-direction.md`「第二批：可靠应用与兼容迁移」写「PowerShell/cmd/Git Bash/Linux shell **分别设计并验证**」，把 Linux 与三个 Windows 终端并列，读作已验证能力；而本仓库当前不提供 Linux 交付面。
**根因**：该句是早期分批计划的原文，计划里的 Linux 方向未随「旧客户端移除 + Windows/WinUI3 单平台交付 + Linux 分发暂不提供」的决策更新。
**代码事实核实**（先读代码再改文档，避免臆造）：
- `internal/session/terminal.go:16` `if runtime.GOOS == "windows"` —— 终端探测仅在 Windows 分支产出 PowerShell / cmd.exe / Git Bash 三类 TerminalInfo；
- `internal/session/sys_other.go`（`//go:build !windows`）仅 `getEnv` / `sessionSysProcAttr` / `startProcessSession` / `launchFor` 通用桩，非 Windows 无专用探测与 Windows 新控制台（`createNewConsole`）等价能力。

判为**文档落后（非代码缺陷）**：无接口、无行为需要改代码，按映射表归入纯文案类。

## 改了什么

| 文件 | 行 | 变更 |
|------|----|------|
| `docs/merge-direction.md` | 42 | 原句改为 grounded 表述：终端探测当前只覆盖 Windows（PowerShell / cmd / Git Bash）；非 Windows 仅编译桩与通用启动路径（`sys_other.go`），未验证、也暂无交付面，待 Linux 桌面客户端立项时再补齐 |

只改这一句；不重新生成整篇、不做 Gate 1；未动任何代码、接口、枚举、状态机。

## 验证了什么（§7.4 四项）

1. **编译**：`go build ./...` exit=0（本次无代码改动，作为未被波及的 sanity 检查）。
2. **受影响的测试**：不适用——改动仅一个 `.md` 文件，无测试面受影响。
3. **范围内规则扫描**（只扫本次改动文件的 CRITICAL 口径）：ER-04 禁用词表（操作成功完成 / 这是一个错误 / 太棒了）零命中；emoji/装饰符 scan 零命中。
4. **契约核对**：不适用——零接口变更（D3 契约未触碰，G1-11 不涉及）。

## 没验证什么

- 未跑全量规则扫描（GR-01 /fix 口径：只扫本次改动文件，范围外沿用上次 Gate 2 结论）。
- 未跑全量测试（`go test ./...`、客户端 `dotnet test`），本次也无代码改动。
- 未跑覆盖率，未调用 validation skill 的全量 Gate 2。要升级时用 `/validate`。

## 待跟进项

沿用第 1 轮报告（`fix-repo-docs-2026-12-12.md`）的 3 条，无新增：

1. `tools/packaging/build-linux-packages.sh`：release.yml 已不调用，按用户 2026-12-12 裁定**保留**（保留未来重新编译 Linux 客户端的能力；重新启用前大概率需调整，需先验证脚本与 `clients/windows` 当前布局的匹配性）。
2. 激活栈规则/编排 agent 挂载物（`.claude/rules/go-core-rules.md`、`webview-frontend-rules.md`、`webview-frontend-orchestrator.md`）仍含 WebView/Vue 专名，属 D0 §7 第 6 项的「栈资产治理」流水线外跟进（需按 engine-cli stack 流程建档，不随 /fix 修改）。
3. `NOTICE` 仍描述 `third_party/webview_go`（目录确实保留，陈述为真）；`internal/desktop/ui/index.html` 为旧宿主构建遗留（未纳入 git、已无人产出），`tools/icongen/main.go:175` 仍写 `internal/desktop/icon.ico`——均涉代码改动，未纳入本期 /fix。

## 交付与状态

- `workspace/INDEX.md` 的 repo-docs `requirement` note 已追加本轮记录（§7.5：note 追加、status 不回退）。
- 无领域划分/库表映射变更 → 未运行 `doccenter`。
- 本轮改动**尚未 commit**（本次仅执行 /fix）：工作区 1 个文件修改 + 索引/报告，待你确认后提交。