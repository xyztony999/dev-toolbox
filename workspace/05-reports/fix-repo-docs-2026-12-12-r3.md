# 修复报告（第 3 轮）— repo-docs：栈资产治理（F2-C：WinUI3 栈建档并激活）

| 属性 | 值 |
|------|-----|
| 模块 | repo-docs（platform 域）+ client-framework 附录D 治理项 |
| 执行方式 | fix skill · 会话轨（§7.2 默认会话轨，未派多代理） |
| 变更类型 | 结构变更新（新增技术栈 profile 并切换激活链）——非接口/领域模型变更 |
| 日期 | 2026-12-12 |

## 问题陈述与根因

**现象**：`ACTIVE_STACKS` 仍挂着 `go-webview-vue3-antd`，其 `WV-01~09` 规则、前端规格与编排 agent 随旧客户端（Go WebView 宿主 + Vue 前端）一并退役，失去承载对象；同时 WinUI3 客户端已交付但没有对应栈资产——Gate 1 的 W5（FX-141 逐条核查无法执行）与 Gate 2 的相关备案都因此挂着。
**根因**：client-framework D1 附录D 把两项治理列为「流水线外跟进」：摘除退役栈、新建 WinUI3 栈；截至本轮均未执行。
**期望**：激活链反映真实交付栈（go-core + WinUI3 客户端），WinUI3 纪律有可加载的规约来源，退役栈不再进入会话规则面。

## 关键约束（动手前实测，决定了几个做法）

1. **不能改引擎 payload**：`engine-cli stack scaffold/adopt` 写的是引擎仓（本机为 `C:\Users\zhang\.agents\skills\ai-project-engine\references`），AGENTS.md 明令「不复制或修改引擎 payload」。因此新栈按**项目自有栈**手建于 `profiles/` 下——与现有 `go-core`、`go-webview-vue3-antd` 的 `origin: local` 形态一致。
2. **激活链 = business.depends ∪ --stacks**（`activateCombo`  Chains depends in front of direct picks）：只传 `--stacks` 不能摘掉退役栈，必须同时改 `profiles/dev-toolbox/profile.yaml` 的 `depends`。
3. **C-09 纯净性扫描**（`checkProfile`）：扫 `.claude/` 与 `engine/` 文本里的 **profile 专名**。第一版资产里写了业务 profile 名（`dev-toolbox serve`）→ 2 处命中 → `use` 被门禁拒绝（FAIL，未落任何变更）；改为不含专名表述（「服务端 `serve` 命令」）并 `sync` 重放副本后恢复 PASS。**教训：挂载进 `.claude/` 的资产文本不能出现任一激活 profile 专名（大小写敏感）。**
4. **`stack.layers` 枚举只有 backend|frontend**（profile-spec §2.3）：附录D 建议的 `layers: [client]` 不在枚举内，改用 `[frontend]`。

## 改了什么

| 文件 | 变更 |
|------|------|
| `profiles/windows-winui3/profile.yaml` | 新建技术栈：layers `[frontend]`、build=`dotnet build clients/windows/DevToolbox.sln -c Release -p:Platform=x64`、codegen/validation 指向三份资产 |
| `profiles/windows-winui3/rules/winui3-frontend-rules.md` | 新建 WU-01~11：宿主唯一性、单一服务事实源、Core/App 分层、x:Bind 绑定纪律、WinAppSDK 2.6.5 钉住、布局钳制与多尺寸实测、壳层纪律（NavigationView 退役）、主题、长时操作、凭据、验证纪律 |
| `profiles/windows-winui3/agents/winui3-frontend-orchestrator.md` | 新建 F1~F4 编排职责（绑定 slots.frontend_root、Core 先行、页面按 D4、编译+Core 单测、真实 RPC 联测须单独执行并如实报告） |
| `profiles/windows-winui3/skills/winui3-frontend-specs/SKILL.md` | 新建：目录/文件约定、PageSpec→实现映射规则、契约对齐清单（6 项）、验收清单（5 项） |
| `profiles/dev-toolbox/profile.yaml` | `depends: [go-core, windows-winui3]`；`frontend_root: clients/windows`；`target_platforms: [windows]` |
| `profiles/dev-toolbox/knowledge/architecture-choices/index.md` | 记录 2026-12-12 治理完成沿革；正文「前端栈角色待治理」改为已由新栈承接 |
| `workspace/00-architecture/client-framework/application-arch.md` | 附录D 第 2 项补落地记录与三处差异理由；更新记录加 v1.1 行 |
| `.claude/{rules,agents,skills}/*`（挂载产物，由 `use`/`sync` 生成） | 移除 webview 三件套副本，新增 WinUI3 三件套副本 |
| `.claude/settings.json`、`.claude/.profile-mounts.json`、`CLAUDE.md` 绑定节 | 由 engine-cli use 落盘（ACTIVE_STACKS=`go-core,windows-winui3`） |
| `workspace/INDEX.md` | repo-docs `requirement` note 追加本轮记录 |

规约内容全部 grounded 于 `clients/windows/README.md` 的实测备案（WinAppSDK 降级根因、x:Bind 纪律、壳层移植、偏差记录 1~7）与目录实况，未写无依据条款。

## 验证了什么

1. **engine-cli check windows-winui3**：C-01~C-11 `pass 11 / warn 0 / fail 0`。
2. **engine-cli use dev-toolbox**：`status: activated`，链 `go-core → windows-winui3 → dev-toolbox`；check 门禁 11/11 PASS 后才落盘。
3. **engine-cli doctor**：`verdict PASS`（pass 14 / warn 0 / fail 0），挂载 ↔ settings ↔ CLAUDE.md ↔ 磁盘四者对账一致。
4. **engine-cli sync**：`synced / updated 7 / changed 2`，`.claude/` 副本与源一致。
5. **范围内规则扫描**：C-09 纯净性 PASS（0 命中）；退役栈的 WebView/Vue 专名已不在 `.claude/`（仅存于 `profiles/go-webview-vue3-antd/` 源目录与历史归档中）。

## 没验证什么

- 未重新跑全量门控（`/validate`）：本轮是栈资产与激活链治理，不是交付物变更，Gate 1/2 既有结论对 `client-framework` 继续有效；附录D 的治理项本身不需要门控。
- 未执行 `dotnet build`/`dotnet test`：本轮未改客户端代码（只改了它的规约文档）。新栈的 build/test 命令是给后续 /feature、/fix 用的，尚未实跑。
- 未删除 `profiles/go-webview-vue3-antd/`（保留为历史与可回退源，13K）；未处理 go-core 的 IPC 服务端纪律增补（附录D 第 3 项，属另一治理项）。
- 未跑覆盖率。

## 待跟进项

1. `profiles/go-webview-vue3-antd/` 退役标注：目录仍是无标记的普通栈 profile，建议后续在文件头加「已退役（ADR-010 / 2026-12-12 退出激活链）」说明，或按 engine-cli `stack forget` 归档（后者会改引擎仓 ownership，需先评估 payload 纪律）。
2. go-core 增补 GC-10 起的 IPC 服务端纪律（附录D 第 3 项）：单实例互斥、ACL、帧协议、背压与慢消费者、空闲退出——当前这些纪律散落在 `internal/ipc` 注释与 D3 契约里，未升为栈规则。
3. WinUI3 栈的 FX/验收清单实跑：后续任何触及客户端的 /feature 或 /fix，都应按新 specs 的 6 项契约对齐 + 5 项验收执行，首次执行时如发现规约条款与事实不符，回改规约而不是绕过。