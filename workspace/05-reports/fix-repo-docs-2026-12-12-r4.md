# 修复报告（第 4 轮）— repo-docs：待跟进收尾（退役标注 / go-core IPC 纪律 / 新栈规约回改 / icongen 重定向）

| 属性 | 值 |
|------|-----|
| 模块 | repo-docs + go-core 栈规则 + windows-winui3 栈规约 |
| 执行方式 | fix skill · 会话轨（§7.2 默认会话轨，未派多代理） |
| 变更类型 | 纯文案 + 栈规则增补 + 1 处 Go 工具输出路径变更（无业务行为变更） |
| 日期 | 2026-12-12 |

## 问题陈述

上一轮（`fix-repo-docs-2026-12-12-r3.md`）留下 3 条待跟进 + 1 条 F3-B 遗留：
1. 退役栈 `go-webview-vue3-antd` 无退役标注，`engine-cli list` 里与可用栈无法区分；
2. go-core 未附录D 第 3 项要求的 IPC 服务端纪律（GC-10 起）；
3. WinUI3 新栈规约尚未实跑验证；
4. `tools/icongen` 仍写已退役路径 `internal/desktop/icon.ico`。

## 改了什么

| # | 文件 | 变更 |
|---|------|------|
| a | `profiles/go-webview-vue3-antd/profile.yaml` | 文件头加退役标注（2026-12-12 退出激活链、由 新栈承接、保留作可回退源、新需求勿在此增补）；title 附「已退役」 |
| b | `profiles/go-core/rules/go-core-rules.md` | 增补 GC-10~GC-16：单实例互斥与管道 ACL、帧协议与事件背压（8MB/256/3 次溢出断开/断线不补发）、握手与可注入保活判死阈值、生命周期与空闲退出（ready→idle-exiting→stopped、宽限内打断）、取消幂等、稳定码 + partial、CLI 出口纪律（stdout 纯 JSON、退出码 6 契约已定义但不得提前声称）；GC-01 去掉指涉退役栈的「WebView、Vue」字样。全部 grounded 于 `internal/ipc/{pipe_windows,protocol,events,service,lifecycle}.go` 实测常量与 D3 契约 D-IPC-1~12 |
| c | `profiles/windows-winui3/profile.yaml` | `stack.build.command` 回改为 `dotnet build clients/windows/DevToolbox.slnx -c Release` |
| c | `profiles/windows-winui3/skills/winui3-frontend-specs/SKILL.md` | 验收清单写入实跑结论与「不得带 `-p:Platform=x64`」的原因、39/39 测试基线 |
| c | `clients/windows/README.md` | 修正 `DevToolbox.sln`→`DevToolbox.slnx` 两处（含同源错误构建命令） |
| d | `tools/icongen/main.go` | 输出改指 `clients/windows/src/DevToolbox.App/Assets/app.ico`；注释说明旧路径随宿主退役 |
| d | `internal/desktop/` | `icon.ico` 经 `git rm` 退出仓库；本地遗留 `ui/index.html` 与空目录清理（未纳入 git） |
| d | `docs/security.md` / `docs/security.en.md` | 「桌面桥接只开放白名单（`internal/desktop/desktop.go`）」→「客户端与服务之间只开放固定方法清单（`internal/ipc` 73 方法 + 2 通知）」 |
| d | `tools/guiopen/main.go` | 过时说明修正：Go 侧已无 GUI 子系统构建面，本工具仅为 session 启动链人工探针 |
| — | `workspace/INDEX.md` | repo-docs note 追加本轮记录 |

## 关键发现：新栈规约与事实不符（按纪律回改规约，没有绕过）

首次实跑新栈声明的构建命令即失败：`dotnet build clients/windows/DevToolbox.sln -c Release -p:Platform=x64`
→ **文件名错误**（实际为 `DevToolbox.slnx`）+ **`.slnx` 未声明解决方案级配置**，带 `-p:Platform=x64` 报 MSB4126。

处理：改 profile 的 `stack.build.command` 为 `dotnet build clients/windows/DevToolbox.slnx -c Release`（实测 0 错误，2026-12-12 / .NET SDK 10.0.405），把失败原因写进 specs 验收清单防止复发，并修正 `clients/windows/README.md` 里同源的 `DevToolbox.sln` 笔误（这份 README 正是我建档时的 grounded 来源，笔误会继续误导后续会话）。

## 验证了什么

1. **新栈构建命令实跑**（profile 原样命令，从 profile.yaml 取出执行）：`0 个错误`（122 警告，均为 MVVMTK0045 类源生成告警，既有状态）。
2. **Core 单元测试实跑**：`dotnet test .../DevToolbox.Client.Core.Tests.csproj -c Release` → **通过 39 / 失败 0 / 跳过 0**（.NET SDK 10.0.405）。
3. **icongen 行为等价**：重跑后产物 md5 `9b7358d0…` 与改动前完全一致（渲染确定性，零行为变化）；`go test ./tools/...` 通过。
4. **Go 侧**：`gofmt -l internal cmd tools` 零输出、`go vet ./...` 干净、`go build ./...` 通过、`go test ./tools/...` 通过（唯一改动的 Go 包是 icongen/guiopen，均只注释与输出路径）。
5. **engine-cli**：`use dev-toolbox` activated（链 go-core → windows-winui3 → dev-toolbox）、`check` 11/11 PASS、`doctor` 14/14 PASS、`sync` 已把规则副本重放进 `.claude/`（挂载副本含 GC-10~16 共 7 处命中）。
6. **引用清零核查**：`internal/desktop` 仅剩 3 处**有意保留**的历史出处注释（`internal/ipc/handlers.go` / `helpers.go` 的迁移基线说明、`tools/icongen` 的旧路径说明、ADR-010 知识条目），无编译/构建引用。

## 没验证什么

- 未跑 `/validate` 全量门控（本轮是规则/工具/文档治理，未改交付物行为）。
- 未跑 `dotnet test` 之外的客户端验证：specs 验收清单第 3 项（对真实 Go 服务的 RPC 往返冒烟）、第 4 项（三档窗口尺寸实测）、第 5 项（敏感操作审计）均**未执行**——需要 GUI 会话与人工观察，不在本轮范围。第 1、2 项已实跑并留基线。
- 未跑全量 Go 测试（`go test ./internal/...`）：本轮未改 `internal/` 任何代码；工具链改动只涉及 `tools/`。

## 待跟进项

1. specs 验收清单第 3~5 项（真实 RPC 往返、三档尺寸、敏感操作审计）需在下次触及客户端的 /feature 或 /fix 中由人执行。
2. `tools/guiopen/main.go` 保留但已非等价探针，且硬编码 `D:\Project`：后续可删除或改为参数化（本轮只改注释，未动行为）。
3. WinAppSDK 升版评估（2.6.5 → 2.7.x 修复版）：WU-05 要求真机验证并在 `clients/windows/README.md` 备案，属工具链维护任务，非本轮。