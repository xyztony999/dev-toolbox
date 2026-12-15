# Gate 1：ssh-access（2026-12-15）

**总体判定**：PASS

设计范围：D0–D4。代码尚未开始。用户要求流水线自动继续，交互七项按已确认的 D0–D3 写入 PageSpec，未再打断。

## 逐项检查

| # | 检查项 | 结果 | 说明 |
|---|--------|------|------|
| G1-01 | 架构与模块设计一致 | 通过 | BA 六项关键业务、AA 的 C-01–C-05 与 S-01、FL 两侧菜单，和 PRD 范围一致 |
| G1-02 | PRD 覆盖场景与角色 | 通过 | 开发者与代理、做与不做、异常表都在 prd.md |
| G1-03 | API 完整 | 通过 | 方法、字段、错误码、幂等、取消、敏感帧、MCP 四个工具都在 api-ssh-access.md |
| G1-04 | 交互覆盖页面类型 | 通过 | 一个 hybrid 页、对话框表单、确认对话框、空状态。无独立详情页，已在七项裁定里写明 |
| G1-05 | API 字段与交互字段对齐 | 通过 | PageSpec §5 的动作都能在 API 里找到；确认窗字段等于 event.sshConfirm |
| G1-06 | 状态机完整 | 通过 | 密钥、主机、授权、代执行、连通性。终态不可再确认 |
| G1-07 | 枚举无冲突 | 通过 | ssh.* 八个枚举已写入 enum-pool.md。ipc.clientKind 只新增 mcp，ipc.eventType 只新增 sshConfirm，原值未改义 |
| G1-08 | 路径规范 | 通过 | 非 HTTP。`ssh.<资源>.<动作>` 对应 `/ssh/<资源>/<动作>`，与 client-framework 的裁定同一口径 |
| G1-09 | changelog | 通过 | API §6 为 initial。BA/AA/FL/PRD/PageSpec 都有更新记录 |
| G1-10 | 状态索引 | 通过 | 本报告写回 workspace/INDEX.md |
| G1-11 | 跨阶段一致 | 通过 | 五个聚合根与领域模型相同。PageSpec 不调用 start/wait，与「这两个只给 MCP」一致 |

设计侧 S1–S8：三文档、PRD 完备性、领域模型、API 自检、changelog、PageSpec、跨阶段、枚举，均为通过。无 WARN。

## 编码时必须守住的决定

- 确认超时默认 60 秒。命令超时默认 120 秒。单次下载结果不超过 4MB。
- 日志不记录 import 的私钥和 set 的口令。
- 不修改 Git 签名密钥和 git credential。
- Windows 与 Linux 都做「远程」页。代理没有页面。

## 已知但不阻断

领域视图 `doccenter` 因引擎包缺少 `gui/lib/domains.js` 未能重算。不影响本门控。
