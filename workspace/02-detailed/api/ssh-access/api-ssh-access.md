# DevToolbox 远程访问 API 设计（JSON-RPC + 本机 MCP）

| 属性 | 值 |
|------|-----|
| 版本 | v1.0 |
| 状态 | 草稿 |
| 最后更新 | 2026-12-15 |
| 模块 / 域 | ssh-access / core |
| 契约形态 | 本地 JSON-RPC 2.0（沿用 client-framework 帧）+ 本机 stdio MCP 桥。非 HTTP，不伪装 CRUD（go-core 规约） |
| 上游输入 | prd.md v1.0、domain-model.md v1.0 |
| 技术规约 | profiles/go-core/skills/core-specs/SKILL.md |

## 1. 模块设计概述

### 1.1 业务背景及目标

本机开发者管理主机登录密钥、仓库密钥、主机口令和主机档案，并授权 Cursor、ZCode 按主机别名操作远程主机。本契约让桌面、命令行和 MCP 桥可以各自编码：方法名、字段、谁能调用、副作用、幂等、取消和错误都在这里写死。确认超时 60 秒，用户已认可。

### 1.2 边界说明

**做什么**：开发者维护材料与授权的 RPC；代理经 MCP 发起四类操作；桌面经事件确认；服务进程内调用本机 OpenSSH。

**不做什么**：

- 不改 Git 签名密钥和 git credential，不调用 GitHub API。
- 不把地址、口令、私钥放进 MCP 结果、事件、日志和广播。
- 代理不能登记材料、不能列出主机档案。
- 不新建网络端口。MCP 是本机被 Cursor/ZCode 拉起的子进程，再连已有 Go 服务。
- 不提供删除主机或仓库目标的方法。改错了用修改；停用只针对密钥、主机和授权。

### 1.3 设计决策

| # | 决策 | 内容与理由 |
|---|------|-----------|
| D-SSH-1 | 功能类型 | 主数据（密钥、主机、仓库目标、授权）加业务流程（代执行）。有五个聚合根，第 2 章必填。确认是 Execution 上的一次决定，不是多级审批，无子流程。数据全部由本机用户自管，没有外部系统托管同步，不设 manage_mode |
| D-SSH-2 | 方法名 | `ssh.<资源>.<动作>`，对应 G1-08 的 `/ssh/<资源>/<动作>`。资源：key、password、host、repo、grant、execution、settings |
| D-SSH-3 | 帧 | 沿用 client-framework：NDJSON、JSON-RPC 2.0、8MB 帧、业务错误 `-32000` + `error.data.code`。不另定义传输 |
| D-SSH-4 | 调用方 | `service.hello` 的 clientKind 增加 `mcp`（枚举池已新增值，原值不改义）。管理方法只允许 client 与 cli。`ssh.execution.start` / `wait` 只允许 mcp |
| D-SSH-5 | 机密帧 | `ssh.key.import` 的 `privateKey`、`ssh.password.set` 的 `password` 只出现在这一帧的 params。日志只记 method 与 id，不记 params。响应、事件、MCP 结果都没有这两个字段 |
| D-SSH-6 | 封存位置 | 与现有用户配置目录一致：`os.UserConfigDir()/DevToolbox/ssh/`。`state.json` 只存档案和公钥。私钥文件在 `keys/<id>`，权限仅当前用户。测试用独立 HOME/APPDATA，不写用户真实 SSH 目录 |
| D-SSH-7 | 确认 | 默认 60 秒，可改，范围 10–600。无已订阅 `sshConfirm` 的桌面连接则直接拒绝，不排队。两侧桌面都在时，先到达的确认生效 |
| D-SSH-8 | 命令超时 | 远程命令默认再给 120 秒，可改，范围 10–3600。这是确认之后的执行上限，不是确认超时。到点取消远程进程，终态为执行失败 |
| D-SSH-9 | 下载体积 | 单次下载结果不超过 4MB，以免顶满 8MB 帧。超出返回 `SSH_PAYLOAD_TOO_LARGE`，不回传半截文件 |
| D-SSH-10 | 别名 | 1–64 位，`[A-Za-z0-9][A-Za-z0-9_-]*`。不含点、冒号和空格，避免把地址当成别名 |
| D-SSH-11 | MCP 工具 | 只有 `ssh_probe`、`ssh_exec`、`ssh_upload`、`ssh_download`。桥进程把工具调用变成 `start` + `wait`，自己不保存机密、不解析地址 |

### 1.4 领域对象总览

聚合根：SshKey、HostRecord、RepoTarget、Grant、Execution。值对象：KeyPurpose、PublicKey、PasswordPresence、Connectivity、AllowedOp、ExecutionStatus。无域内实体、无子流程、无跨域 id。分类见 domain-model.md，这里不重复字段语义。

### 1.5 上下文映射

| 关系 | 模式 | 说明 |
|------|------|------|
| 桌面 / CLI → 本模块 | 遵奉者 | 只走本契约的 RPC |
| MCP 桥 → 本模块 | 防腐层 | 工具入参只有别名和操作内容；桥不解释主机档案 |
| 本模块 → OpenSSH | 基础设施 | 服务进程内调用，参数数组，不用 shell 拼接口令 |
| 本模块 ↔ Git 身份 | 无调用 | 两边的「密钥」不互指 |

## 2. 跨聚合根设计

### 2.1 聚合根关系图

```
SshKey ──id──► HostRecord ──alias──► Grant ──► Execution
   └──id──► RepoTarget
HostRecord.connectivity 由 Execution(op=probe) 或开发者当场检查写回
```

### 2.2 跨聚合根不变量

1. HostRecord.keyId 必须指向 purpose=host_login 且存在的 SshKey。RepoTarget.keyId 必须指向 purpose=repo。
2. 新建引用时密钥必须是 active。已引用的密钥稍后停用：该档案不能再用于新的 Execution，直到改绑或密钥重新启用。
3. Grant 只能指向已存在的别名。主机 disabled 时不能新建 Grant，已有 Grant 的 Execution 一律拒绝。
4. Execution 开始时重新读取 Grant 与 HostRecord。等待确认期间授权被撤销或主机被停用，确认时再次检查，不通过则不执行。
5. 只有 op=probe 的成功或失败会改 Connectivity。其他操作不改。开发者当场检查不创建 Execution。

### 2.3 跨聚合根编排

代执行：`start` 建 Execution(pending_confirm) → 通知已订阅桌面 → `confirm` 再校验不变量 → running → OpenSSH → completed 或 failed。probe 成功或失败后写 HostRecord.connectivity。`wait` 只观察这一条 Execution，直到终态。

## 3. 应用/基础设施层设计

### 3.1 接口规范

帧与错误数值码沿用 client-framework §3.1。本模块业务码放在 `error.data.code`。

权限守卫不是角色矩阵。守卫是：

1. 管道或 Unix socket 只限当前用户（既有通道）。
2. clientKind 限制方法，见各方法。
3. 会改状态或会连出本机的开发者方法，params 必须 `confirm:true`，否则 `CONFIRMATION_REQUIRED`，且无副作用。
4. 代理发起不使用 confirm 字段。确认发生在桌面的另一次调用。

用户类型：本机开发者走 client / cli；本机代理只经 mcp。

### 3.2 依赖与约束

- 规则只在 Go 服务。MCP 桥和两侧桌面不复制「能否执行」的判断。
- OpenSSH 以参数数组启动，超时用 D-SSH-8，可取消。
- 私钥和口令文件权限仅当前用户。state.json 不含私钥和口令正文。
- 产品纪律 9：测试隔离用户配置目录。

### 3.3 权限模型

无多角色。数据都在当前用户的 DevToolbox 目录。mcp 调用管理方法返回 `SSH_ACTOR_FORBIDDEN`。client/cli 调用 `start`/`wait` 同样返回该码。

### 3.4 公共规范

**枚举**（均已写入 `workspace/01-solution/common-spec/enum-pool.md` 的 ssh-access 节）：ssh.keyPurpose、ssh.keyStatus、ssh.hostStatus、ssh.passwordPresence、ssh.connectivity、ssh.allowedOp、ssh.grantStatus、ssh.executionStatus。另用到 ipc.clientKind 的新增值 `mcp`、ipc.eventType 的新增值 `sshConfirm`。

**稳定错误码**（数值码均为 -32000，除非另注）：

| 码 | 语义 |
|----|------|
| CONFIRMATION_REQUIRED | 开发者方法缺少 confirm:true，无副作用。沿用通道既有码 |
| SSH_INVALID_REQUEST | 字段缺失、别名不合法、超时越界、算法不支持 |
| SSH_ACTOR_FORBIDDEN | 这个 clientKind 不能调这个方法 |
| SSH_KEY_NOT_FOUND | 密钥 id 不存在 |
| SSH_KEY_PURPOSE_MISMATCH | 用途和引用处不一致 |
| SSH_KEY_RETIRED | 停用密钥被新引用，或被用来发起新的执行 |
| SSH_HOST_NOT_FOUND | id 或别名不存在。响应不附带其他主机 |
| SSH_HOST_ALIAS_TAKEN | 别名已被另一条档案使用 |
| SSH_HOST_DISABLED | 主机已停用 |
| SSH_GRANT_NOT_FOUND | 没有覆盖该别名和操作的生效授权 |
| SSH_GRANT_REVOKED | 确认时授权已撤销 |
| SSH_OP_NOT_ALLOWED | 操作不在该授权的列表里 |
| SSH_EXECUTION_NOT_FOUND | 执行 id 不存在 |
| SSH_EXECUTION_DECIDED | 终态上再次确认或取消 |
| SSH_EXECUTION_TIMEOUT | 60 秒内没有确认 |
| SSH_NO_DESKTOP | 没有订阅 sshConfirm 的桌面连接 |
| SSH_SSH_CLIENT_MISSING | 本机找不到 ssh 客户端 |
| SSH_SSH_FAILED | 连接或远程命令失败。不含地址 |
| SSH_PAYLOAD_TOO_LARGE | 下载结果超过 4MB |
| SSH_CANCELLED | 执行被取消 |

**配置事实源**：`DevToolbox/ssh/settings.json`。`confirmTimeoutSec` 默认 60，`commandTimeoutSec` 默认 120。档案在同目录 `state.json`。私钥在同目录 `keys/`。

**订阅扩展**：桌面沿用 `channel.subscribe`，`eventType` 传 `sshConfirm`。通知方法名 `event.sshConfirm`。未订阅不推送。断线不补发；桌面重连后用 `ssh.execution.listPending` 对齐仍在等待确认的记录。

## 4. 聚合根详细设计

无 SQL。下面的「表」是 state.json 里的对象。标准审计字段只保留 `createdAt`、`updatedAt`（RFC3339）。不设 HTTP 式 code/number 双编号；对外 id 为服务生成的 22 位随机串。

### 4.1 SshKey

**字段**：id、purpose（ssh.keyPurpose）、publicKey、algorithm（`ed25519` 或 `rsa`）、status（ssh.keyStatus）、createdAt、updatedAt。无私钥字段。

**状态**：active ↔ retired。停用后不能被新档案引用。重新启用只恢复可引用，不补做期间被拒绝的执行。

**不变量**：purpose 创建后不可改。algorithm 与公钥一致。

**接口**：

| 方法 | 调用方 | confirm | 说明 |
|------|--------|---------|------|
| ssh.key.list | client, cli | 否 | 列出密钥。params：`{purpose?}`。result：`{items:[SshKey]}`。无副作用 |
| ssh.key.public | client, cli | 否 | params：`{id}`。result：`{id, publicKey}`。错误：SSH_KEY_NOT_FOUND |
| ssh.key.generate | client, cli | 是 | params：`{purpose, algorithm?}`，algorithm 默认 ed25519。写私钥文件并追加档案。result：完整 SshKey（仍无私钥）。非幂等，每次新 id |
| ssh.key.import | client, cli | 是 | params：`{purpose, privateKey}`。privateKey 为 PEM 或 OpenSSH 私钥文本。校验失败则不落盘。result 同 generate。敏感帧见 D-SSH-5 |
| ssh.key.setStatus | client, cli | 是 | params：`{id, status}`。已是目标状态则 result 返回当前对象，无额外写入。错误：SSH_KEY_NOT_FOUND、SSH_INVALID_REQUEST |

### 4.2 HostRecord

**字段**：id、alias、address、port（默认 22，1–65535）、loginUser、keyId、passwordPresence、status（ssh.hostStatus）、connectivity、connectivityCheckedAt（可空）、createdAt、updatedAt。

**状态**：enabled ↔ disabled。connectivity 独立变化。

**接口**：

| 方法 | 调用方 | confirm | 说明 |
|------|--------|---------|------|
| ssh.host.list | client, cli | 否 | result：`{items:[HostRecord]}`，含地址。mcp 禁止 |
| ssh.host.get | client, cli | 否 | params：`{id}`。错误：SSH_HOST_NOT_FOUND |
| ssh.host.save | client, cli | 是 | 无 id 则创建，有 id 则修改。params：`{id?, alias, address, port?, loginUser, keyId}`。校验别名、用途、密钥未停用。别名冲突：SSH_HOST_ALIAS_TAKEN。创建时 connectivity=unknown，passwordPresence=unset。修改不清除已有口令，除非同时走 password.clear |
| ssh.host.setStatus | client, cli | 是 | params：`{id, status}`。重复设置幂等成功 |
| ssh.host.probe | client, cli | 是 | 开发者当场检查。不创建 Execution。点击带来的 confirm:true 就是确认。结果写 connectivity 与 connectivityCheckedAt。result：`{id, connectivity}`。错误：SSH_HOST_DISABLED、SSH_KEY_RETIRED、SSH_SSH_CLIENT_MISSING、SSH_SSH_FAILED。失败也把 connectivity 写成 failed |
| ssh.password.set | client, cli | 是 | params：`{hostId, password}`。password 非空。封存后只把 passwordPresence 设为 set。敏感帧 |
| ssh.password.clear | client, cli | 是 | params：`{hostId}`。清除封存，presence=unset。已是 unset 则幂等成功 |

地址只出现在 client/cli 的 host.list 与 host.get。事件和 MCP 不使用这两个方法。

### 4.3 RepoTarget

**字段**：id、platform、accountOrRepo、keyId、createdAt、updatedAt。无独立启停。

**接口**：

| 方法 | 调用方 | confirm | 说明 |
|------|--------|---------|------|
| ssh.repo.list | client, cli | 否 | result：`{items:[RepoTarget]}` |
| ssh.repo.save | client, cli | 是 | params：`{id?, platform, accountOrRepo, keyId}`。密钥必须是 repo 且 active。不访问平台网络 |

### 4.4 Grant

**字段**：id、hostAlias、ops（ssh.allowedOp 数组，至少一项，不可重复）、status（ssh.grantStatus）、createdAt、updatedAt。

**状态**：active ↔ revoked。重新启用不改 alias 和 ops。

**接口**：

| 方法 | 调用方 | confirm | 说明 |
|------|--------|---------|------|
| ssh.grant.list | client, cli | 否 | result：`{items:[Grant]}`。只有别名和操作，无地址 |
| ssh.grant.create | client, cli | 是 | params：`{hostAlias, ops}`。主机须存在且 enabled。错误：SSH_HOST_NOT_FOUND、SSH_HOST_DISABLED、SSH_INVALID_REQUEST |
| ssh.grant.update | client, cli | 是 | params：`{id, ops}`。不改别名。已撤销的授权不能改范围，须先重新启用。错误：SSH_GRANT_NOT_FOUND、SSH_GRANT_REVOKED |
| ssh.grant.setStatus | client, cli | 是 | params：`{id, status}`。重复设置幂等成功 |

### 4.5 Execution

**字段（持久化的摘要）**：id、hostAlias、op、command（仅 exec）、localPath（仅 upload）、remotePath（upload 与 download）、status、resultSummary、exitCode（可空）、createdAt、updatedAt。无地址、无口令、无私钥。download 的文件字节只在 `wait` 的当次 result 里，不写入 state.json。

**状态**：pending_confirm → rejected | timed_out | running。running → completed | failed。另有 SSH_CANCELLED 时终态记为 failed，resultSummary 说明已取消。四个终态：rejected、timed_out、completed、failed。终态不可再确认。

**接口**：

| 方法 | 调用方 | confirm | 说明 |
|------|--------|---------|------|
| ssh.execution.start | mcp | 否 | params：`{hostAlias, op, command?, localPath?, remotePath?}`。exec 必须有 command；upload 必须有 localPath 与 remotePath；download 必须有 remotePath。先建 pending_confirm。无桌面订阅则不落有效等待，返回 SSH_NO_DESKTOP，状态直接 rejected。有桌面则发 event.sshConfirm 并 result：`{id, status:"pending_confirm"}`。非幂等 |
| ssh.execution.wait | mcp | 否 | params：`{id}`。阻塞到终态或调用方取消。result：`{id, status, resultSummary, exitCode?, contentBase64?}`。contentBase64 仅 download 且 completed。超过 4MB：SSH_PAYLOAD_TOO_LARGE，状态 failed。错误响应同样不含地址和口令 |
| ssh.execution.confirm | client, cli | 否 | params：`{id, accept}`。accept=false 则 rejected。accept=true 时重查主机、密钥、授权，通过才 running。桌面这次调用本身就是确认，不再要 confirm:true，避免第二次弹窗。错误：SSH_EXECUTION_DECIDED、SSH_HOST_DISABLED、SSH_GRANT_REVOKED、SSH_OP_NOT_ALLOWED、SSH_KEY_RETIRED |
| ssh.execution.cancel | client, cli, mcp | client/cli 要 confirm | mcp 只能取消自己 start 的、尚未终态的记录。终态返回 SSH_EXECUTION_DECIDED。running 时终止 ssh 进程 |
| ssh.execution.get | client, cli, mcp | 否 | 返回摘要。mcp 也看不到地址 |
| ssh.execution.listPending | client, cli | 否 | result：`{items:[摘要]}`，仅 pending_confirm。给断线重连对齐 |

**领域事件**：

`event.sshConfirm` params：`{id, hostAlias, op, command?, localPath?, remotePath?, deadline}`。deadline 为确认截止时间。无地址、无口令、无私钥。这是必须送达的终态前通知；背压下不可丢。桌面未订阅则服务按 SSH_NO_DESKTOP 处理，不靠事后补推。

**取消**：开发者取消或 MCP 工具调用被客户端取消时走 `ssh.execution.cancel`。重复取消已终态的记录返回 SSH_EXECUTION_DECIDED，不另开一次执行。

### 4.6 设置

| 方法 | 调用方 | confirm | 说明 |
|------|--------|---------|------|
| ssh.settings.get | client, cli | 否 | result：`{confirmTimeoutSec, commandTimeoutSec}` |
| ssh.settings.set | client, cli | 是 | params 为上两个整数。越界 SSH_INVALID_REQUEST。幂等：值相同则仍成功 |

## 5. 模块清单汇总

### 5.1 对外服务清单

RPC 方法即上一章各表。MCP 只暴露四个工具，由 `dev-toolbox mcp` 提供：

| MCP 工具 | 对应 RPC | 入参 | 出参 |
|----------|----------|------|------|
| ssh_probe | start op=probe，再 wait | hostAlias | status、resultSummary |
| ssh_exec | start op=exec，再 wait | hostAlias、command | status、resultSummary、exitCode |
| ssh_upload | start op=upload，再 wait | hostAlias、localPath、remotePath | status、resultSummary |
| ssh_download | start op=download，再 wait | hostAlias、remotePath | status、resultSummary、contentBase64 |

工具描述里写明：只传别名，不要传地址、口令或私钥；调用会阻塞到本机用户确认或超时。

**CLI**（与 RPC 同一服务，stdout 为 JSON，诊断在 stderr）：

| 命令 | RPC | 退出码 |
|------|-----|--------|
| dev-toolbox ssh key list [--purpose] | ssh.key.list | 0 / 2 / 6 |
| dev-toolbox ssh key generate --purpose --confirm [--algorithm] | ssh.key.generate | 缺 --confirm 为 3 |
| dev-toolbox ssh key import --purpose --confirm | ssh.key.import | 私钥从 stdin 读，不进 argv |
| dev-toolbox ssh host save --confirm ... | ssh.host.save | 别名冲突 4 |
| dev-toolbox ssh host probe --id --confirm | ssh.host.probe | SSH 失败 5 |
| dev-toolbox ssh grant create --alias --op --confirm | ssh.grant.create | 可重复 --op |
| dev-toolbox ssh execution confirm --id --accept true\|false | ssh.execution.confirm | 已终态 4 |
| dev-toolbox mcp | 桥，不是一次 RPC | 服务不可达 6 |

退出码沿用既有：0 成功，2 请求无效，3 取消或未确认，4 冲突或状态不允许，5 其他失败，6 服务不可达。

### 5.2 SQL 清单

无。

### 5.3 DDL

无库表。文件布局：

| 路径 | 内容 | 权限 |
|------|------|------|
| DevToolbox/ssh/state.json | 五个聚合根的非机密字段 | 仅当前用户 |
| DevToolbox/ssh/settings.json | 两个超时 | 仅当前用户 |
| DevToolbox/ssh/keys/<id> | 私钥 | 仅当前用户 |
| DevToolbox/ssh/secrets/<hostId> | 口令封存 | 仅当前用户 |

目录根由 `os.UserConfigDir()` 加 `DevToolbox` 决定，与 settings.json 相同。

## 6. 更新记录

| 版本 | 日期 | 变更类型 | 目标 | 更新说明 |
|------|------|----------|------|----------|
| v1.0 | 2026-12-15 | initial | — | 首次生成。确认超时 60 秒；命令超时 120 秒；下载上限 4MB |

变更类型词汇：initial 首次生成。此后字段、枚举、接口、状态、规则、事件的增改分别使用 field_*、enum_*、interface_*、state_*、flow_*、rule_*、event_*，并填写目标节号。
