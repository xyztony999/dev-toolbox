# DevToolbox 远程访问 交互设计规格（PageSpec）

| 属性 | 值 |
|------|-----|
| 版本 | v1.0 |
| 状态 | 草稿 |
| 最后更新 | 2026-12-15 |
| 模块 / 域 | ssh-access / core |
| 用户类型 | 本机开发者（目录 slug `local-developer`）。本机代理没有页面 |
| UI 技术 | Windows：WinUI3，沿用现有 chrome-bar + rail + stage。Linux：Avalonia，沿用现有壳。两侧同一信息架构 |
| Action 事实源 | `workspace/02-detailed/api/ssh-access/api-ssh-access.md` |

## 0. 组件映射

| 抽象 | Windows | Linux |
|------|---------|-------|
| 导航项 | rail 按钮，插在 Git 与设置之间，文字「远程」 | 同一位置的 rail 按钮 |
| 页面 | `SshAccessPage` + ViewModel | 同名页面 |
| 列表 | `ListView` 行模板 | `ListBox` 行模板 |
| 短表单 | `ContentDialog` | 独立 `Window` 对话框 |
| 口令输入 | `PasswordBox` | `TextBox` Password |
| 确认 | `ContentDialog`，主按钮写动作，不写「确定」 | 独立确认窗 |
| 通知 | `InfoBar` | `NoticeBar` |
| 页签 | `TabView` | `TabControl` |

不使用 NavigationView。不新开独立路由页。

## 1. 模块元信息

| 项 | 值 |
|----|-----|
| 模块编码 | ssh-access |
| App | DevToolbox 桌面（Windows 与 Linux 各一套壳） |
| 业务类型 | 主数据 + 一次确认的代执行。无多级审批 |
| 页面 | 壳上新增 1 个导航项 + 1 个 hybrid 页 + 对话框 |
| 页面类型 | SshAccessPage = hybrid。密钥/主机/仓库/授权表单 = Dialog。代执行确认 = Dialog。无 code 型页面 |

## 2. 七项交互确认

用户要求流水线自动继续。以下七项按已确认的功能清单和 API 裁定，不再另问。

| # | 确认项 | 裁定 |
|---|--------|------|
| 1 | 模块元信息 | 见 §1。代理不进入本页 |
| 2 | 查询条件 | 无服务端分页。密钥可按用途在本地筛选。主机、仓库、授权一次拉全量 |
| 3 | 表格列 | 列等于契约响应字段，顺序见各页签。地址只在主机页签。公钥可复制。无私钥、无口令正文 |
| 4 | operList | 无后端 operList。按钮由本规格固定。会改数据或会连出本机的按钮先弹确认，再带 `confirm:true`。确认代执行本身不再二次弹窗 |
| 5 | 表单分组 | 全部用对话框。主机字段虽有 5 个，仍用对话框，不新开路由页。口令单独对话框 |
| 6 | 详情 | 不设独立详情页。选中行就地看到公钥或地址。待确认页签是待处理列表 |
| 7 | hybrid/code | 仅本页 hybrid（五个页签）。无画布、无拖拽 |

## 3. 壳

在现有 rail 上部增加「远程」，顺序变为：项目、运行时、Git、远程，然后 spacer，设置、关于。

进入本页时：`ssh.settings.get`、四个 list、`ssh.execution.listPending`，并 `channel.subscribe`，`eventType=sshConfirm`。

收到 `event.sshConfirm`：若该 id 的确认窗还没开，就打开。断线重连后重新订阅，并用 `listPending` 把仍在等待的记录补开。

## 4. SshAccessPage

五个页签：密钥、主机、仓库、授权、待确认。

空状态文案：

| 页签 | 空状态 |
|------|--------|
| 密钥 | 还没有密钥。可以生成一把，或导入已有私钥。 |
| 主机 | 还没有主机。登记后才能授权。 |
| 仓库 | 还没有仓库目标。 |
| 授权 | 还没有授权。代理在这之前不能操作主机。 |
| 待确认 | 没有等待确认的操作。 |

加载失败：InfoBar / NoticeBar，正文用稳定码映射后的人话，并给「重试」。

### 4.1 密钥

列：用途、算法、状态、公钥（截断，可复制）、创建时间。操作：生成、导入、停用或重新启用。

生成对话框：用途（主机登录 / 仓库）、算法（Ed25519 默认 / RSA）。主按钮「生成」。调用 `ssh.key.generate`，`confirm:true`。

导入对话框：用途、多行私钥。主按钮「导入」。私钥框不回显到列表。调用 `ssh.key.import`。

停用 / 重新启用：对话框写明「停用后，新的主机和仓库目标不能再选这把密钥。」调用 `ssh.key.setStatus`。

本地筛选：用途下拉，空为全部。不另发请求。

### 4.2 主机

列：别名、地址、端口、登录用户、密钥（显示公钥前 16 位或「未命名」）、口令（已设置 / 未设置）、状态、连通（未知 / 成功 / 失败）。

操作：登记、修改、设置口令、清除口令、检查连通、停用或重新启用。

登记 / 修改对话框：别名、地址、端口（默认 22）、登录用户、主机登录密钥下拉（只列 purpose=host_login 且 active 的密钥）。主按钮「保存」。调用 `ssh.host.save`。

口令对话框：PasswordBox。主按钮「保存口令」或「清除口令」。分别调用 `ssh.password.set`、`ssh.password.clear`。

检查连通：对话框「现在检查「{别名}」能不能连上？」主按钮「检查」。调用 `ssh.host.probe`，`confirm:true`。结果写回该行的连通列。失败时通知条说明没有连上，不展示地址以外的新机密。地址本来就在这一行，这是开发者自己的档案。

### 4.3 仓库

列：平台、账号或仓库、密钥。操作：登记、修改。对话框三个字段加仓库密钥下拉（只列 purpose=repo 且 active）。调用 `ssh.repo.save`。

说明文字：「这里只记录本机对应关系，不会登录 GitHub。」

### 4.4 授权

列：主机别名、允许的操作、状态。操作：新增、修改范围、撤销或重新启用。

对话框：主机别名下拉（只列 enabled）、四个复选框（测试连通、执行命令、上传文件、下载文件），至少勾一项。新增调用 `ssh.grant.create`。修改调用 `ssh.grant.update`。撤销 / 重新启用调用 `ssh.grant.setStatus`。

### 4.5 待确认

列：别名、操作、命令或路径、截止时间。操作：允许、拒绝。

允许调用 `ssh.execution.confirm`，`accept:true`。拒绝 `accept:false`。不再套一层 confirm:true。

对话框正文只含别名、操作名称、命令或路径。不出现地址、口令、私钥。主按钮「允许」，关闭按钮「拒绝」。

超时后刷新列表，该条消失。通知条：「确认超时，这次操作没有执行。」

### 4.6 超时设置

页底一行：确认等待（秒）、命令上限（秒）。默认 60 和 120。按钮「保存超时」。调用 `ssh.settings.set`，`confirm:true`。越界时把服务返回的说明显示出来。

## 5. Action 与 API

| 界面动作 | 方法 | confirm |
|----------|------|---------|
| 进入页面拉设置 | ssh.settings.get | 否 |
| 保存超时 | ssh.settings.set | 是 |
| 密钥列表 / 筛选前的全量 | ssh.key.list | 否 |
| 复制公钥 | ssh.key.public | 否 |
| 生成密钥 | ssh.key.generate | 是 |
| 导入密钥 | ssh.key.import | 是 |
| 停用或启用密钥 | ssh.key.setStatus | 是 |
| 主机列表 | ssh.host.list | 否 |
| 保存主机 | ssh.host.save | 是 |
| 停用或启用主机 | ssh.host.setStatus | 是 |
| 检查连通 | ssh.host.probe | 是 |
| 保存口令 | ssh.password.set | 是 |
| 清除口令 | ssh.password.clear | 是 |
| 仓库列表 | ssh.repo.list | 否 |
| 保存仓库目标 | ssh.repo.save | 是 |
| 授权列表 | ssh.grant.list | 否 |
| 新增授权 | ssh.grant.create | 是 |
| 修改授权范围 | ssh.grant.update | 是 |
| 撤销或启用授权 | ssh.grant.setStatus | 是 |
| 待确认列表 | ssh.execution.listPending | 否 |
| 允许或拒绝 | ssh.execution.confirm | 否 |
| 订阅确认 | channel.subscribe eventType=sshConfirm | 否 |
| 推送 | event.sshConfirm | — |

本页不调用 `ssh.execution.start`、`ssh.execution.wait`。那两个只给 MCP。

## 6. 文案

按钮和空状态用上面的句子。错误按稳定码说结果，不说「操作失败」这种空话。例如：

| 码 | 文案 |
|----|------|
| SSH_NO_DESKTOP | 没有打开的桌面，这次操作已拒绝。 |
| SSH_EXECUTION_TIMEOUT | 确认超时，这次操作没有执行。 |
| SSH_HOST_ALIAS_TAKEN | 这个别名已经用过了，换一个。 |
| SSH_KEY_RETIRED | 这把密钥已停用。先启用，或改选另一把。 |
| SSH_SSH_CLIENT_MISSING | 本机没有可用的 SSH 客户端。 |
| SSH_PAYLOAD_TOO_LARGE | 这次下载超过 4MB，没有传回。 |
| CONFIRMATION_REQUIRED | 这次还没有确认，什么都没改。 |

## 7. 输出校验

- 开发者功能清单里的每个菜单在 §4 或 §5 有落点。
- 代理没有页面。
- 没有臆造方法名。
- 确认窗不展示地址、口令、私钥。

## 更新记录

| 版本 | 日期 | 更新说明 |
|------|------|---------|
| v1.0 | 2026-12-15 | 初始版本。用户要求流水线自动继续，七项按 D0–D3 裁定 |
