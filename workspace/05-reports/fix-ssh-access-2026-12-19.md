# 修复报告 — ssh-access：CI 权限断言假阴性（按 SDDL 文本比对 trustee）

| 属性 | 值 |
|------|-----|
| 模块 | ssh-access（测试断言辅助函数；产品逻辑未改） |
| 执行方式 | fix skill · 会话轨（pipeline-definition §7.2 默认，未派多代理） |
| 变更类型 | 纯代码缺陷（§7.3 第 1 行：文档描述的是期望行为，代码不符；不符处在测试断言） |
| 日期 | 2026-12-19 |

## 问题陈述

1. **现象**：`main` 的 CI（Go 核心 · `go test` 步）自 `3be147b` 起连续失败，`internal/sshaccess` 的 `TestResponsesOmitPrivateKeyAndPassword` 报 `service_test.go:285: dacl does not grant the current user`；同一测试在本机 Windows 通过。
2. **期望**：该测试在任何 Windows 账户下都通过。D-SSH-6 / §3.2 / §5.3 的「私钥和口令文件权限仅当前用户」由 `restrictPath` 落实，断言应如实确认。
3. **根因**：runner 以内置 Administrator（SID 末尾 `-500`）运行，SDDL 把这个知名 SID 缩写成 `LA`；断言 `permissionsAreCurrentUser` 拿 SID 字符串在 SDDL 文本里做子串匹配，找不到即判「未授权」——假阴性。权限本身写入正确。

## 定位过程

- CI run `49716655002`、`50489215684`、`50490262199` 均为同一测试同一报错；该测试随 `3be147b` 新增，在 runner 上从未通过。
- 曾怀疑 runner `D:` 盘改用 ReFS（actions/runner-images #15315）。提交 `3ddebf0` 把诊断信息并入断言后，run `50490262199` 实测：临时目录在 `C:\`（NTFS）、当前用户 SID 末尾 `-500`、读回 DACL 为 `D:PAI(A;;FA;;;LA)`、独立探针 `restrictPath` 成功。**ReFS 假设排除，产品逻辑正确。**
- 本机复现：以本机内置 Administrator 的 SID 作为「当前用户」，旧逻辑对 `D:P(A;;FA;;;LA)` 返回「未授权」（一次性测试实证后删除）。

## 改了什么

| # | 提交 | 文件 | 变更 |
|---|------|------|------|
| a | `3ddebf0` | `internal/sshaccess/permission_diag_{windows,other}_test.go`（新增）、`service_test.go` | 三处权限断言改走 `requireUserOnly`：失败时附带卷文件系统、当前用户 SID、相关路径 DACL 与独立探针结果。定位所依赖，保留 |
| b | `fd6db27` | `internal/sshaccess/secure_windows.go` | `permissionsAreCurrentUser` 改为取 DACL 交 `daclAllowsOnlyUser`；新增 `daclAllowsOnlyUser`：`GetAce` 逐条取 trustee SID 判定——必须有给当前用户的允许项，且不含宽泛主体（Everyone / Authenticated Users / Builtin Users / Builtin Administrators，按 SID 判定，别名与数字写法同样覆盖）；nil DACL 判未授权；对象/回调 ACE 不是本产品写入形态，不参与判定 |
| c | `fd6db27` | `internal/sshaccess/secure_windows_test.go`（新增） | 回归测试：知名 SID 缩写（含前置条件断言，保证用例不是空转）、他人、被拒绝、空 DACL、8 种宽泛主体写法、nil DACL、`restrictPath → 校验` 端到端 |
| — | — | 设计文档 | 不改（纯代码缺陷）；D-SSH-6 / §3.2 / §5.3 约定未变 |

## 验证（§7.4 四项）

1. **编译**：`go build ./...` 通过。
2. **受影响的测试**：`go test ./internal/sshaccess -count=1` 通过（新增 3 个测试 + 原测试）。CI run `50491248028`（`fd6db27`）两个作业全部 success（Go 核心 gofmt / vet / test；Windows 客户端 build / test）——`main` 的 CI 自 `3be147b` 以来首次转绿。
3. **范围内规则扫描**（只扫改动文件）：go-core GC-01（无 GUI 依赖）、GC-02（OS 适配器 + build tag；改动仅在 `//go:build windows` 文件，无 CGO）、GC-05 与产品纪律 9（测试只用 `t.TempDir`，不写真实配置）、GC-06（错误信息只含 SID，无凭据）、GC-08（gofmt / vet / test / build）、GC-09（无新依赖）；引擎 ER-04（断言错误文本仅测试使用，非用户可见文案）。CRITICAL 命中 0。
4. **契约核对**：无接口变更，不适用。

另：`go vet ./...`（Windows）与 `GOOS=linux go vet ./internal/sshaccess/`（含测试编译）通过；改动文件全部 LF、gofmt 零输出。

## 没验证什么

- 未跑全量规则扫描、全量门控（`/validate`）、覆盖率；要升级时用 `/validate`。
- 本机全量 `go test ./internal/...` 并行运行时，`internal/session` 的 `TestTerminalSessionStaysAlive` 两次失败、单独运行两次通过；该包不依赖本次改动，CI 上稳定通过。与本机 `tasklist` 报「配额违规」（桌面堆吃紧）相符，属观察项，未处理。
- 其他卷类型（ReFS / exFAT 等）上 `restrictPath` 的行为未验证，本次不涉及。

## 待跟进项

1. `permissionsAreCurrentUser` 只被测试使用却放在产品文件 `secure_windows.go`，可迁入 `_test.go`（本轮按最小改动面未动）。**已办**（2026-12-19，用户确认后）：`permissionsAreCurrentUser` / `daclAllowsOnlyUser` / `broadTrustees` 迁入 `secure_windows_test.go`，非 Windows 版本从 `secure_unix.go` 迁入 `secure_unix_test.go`；产品文件只剩 `restrictPath` 与它用到的 `currentUserSID`，改动为纯删除（70 行），无行为变化。验证：gofmt、`go build ./...`、`go vet ./...`、`GOOS=linux go vet`（含测试编译）、`internal/sshaccess` 15 项测试通过。
2. `internal/session` 的 `TestTerminalSessionStaysAlive` 在本机多包并行下不稳定（见上），是否需要负载容差由用户裁定。
3. 修复期间工作区有并行会话操作（2026-12-19 20:57 栈纳管：`profiles/go-core`、`profiles/windows-winui3` 被移入 `.archived/`；其后出现未跟踪的 `CONTRIBUTING.md`、`docs/RELEASING.md`）。非本轮改动，未纳入任何提交。
