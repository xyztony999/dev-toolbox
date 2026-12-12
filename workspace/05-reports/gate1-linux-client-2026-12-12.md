# Gate 1 验证报告 — 设计→代码门控（linux-client）

| 属性 | 值 |
|------|-----|
| 模块 | linux-client（platform 域） |
| 检查时间 | 2026-12-12 |
| 执行者 | validation skill · Gate 1（门控检查员，只查不改） |
| 编号源 | `.claude/rules/engine-rules.md` G1-01~G1-11（唯一编号源）+ design skill S1~S8 阶段汇总预检 |
| 契约形态 | 本地 IPC：Unix domain socket 上的 JSON-RPC 2.0（ADR-011；与 Windows 命名管道契约平行，73 方法 + 2 通知零改名） |
| **判定** | **WARN** —— 无 CRITICAL 阻断项（G1-01~G1-11 全部通过）；3 组建议项待用户确认后进 B/F（确认记录见 §6） |

## 检查对象

| 阶段 | 产物 | 路径 |
|------|------|------|
| D0 | 需求澄清报告（6 项决策） | `workspace/00-architecture/linux-client/00-requirement-clarification.md` |
| D1 | BA/AA/FL 三文档 | `workspace/00-architecture/linux-client/{business-arch,application-arch,function-list}.md` |
| D2 | PRD + 领域模型 | `workspace/02-detailed/prd/linux-client/{prd,domain-model}.md` |
| D3 | API 设计文档（传输层契约） | `workspace/02-detailed/api/linux-client/api-linux-client.md` |
| D4 | 交互规格（PageSpec） | `workspace/02-detailed/interaction/local-developer/linux-client/linux-client.md` |
| 共享 | 状态索引 | `workspace/INDEX.md` |

## 一、S1~S8 阶段汇总预检（design skill Gate 1 节）

| # | 预检项 | 结果 | 依据（本次实查） |
|---|--------|------|------|
| S1 | 三文档全局检查 | ✅ | BA（2 L2/3 L3/8 L4）、AA（平台支撑域 3 模块 8 子模块）、FL（8 菜单）三层树逐项对应（脚本比对：BA L4 名称集 = AA 子模块名集，8/8）；第三部分树与第二部分一致；BA 无用户类型；每 L2/L3/L4 有业务说明 |
| S2 | PRD 完备性检查 | ✅ | G1~G5（PRD §1.1~§1.5）、T9=§3 输入输出规格、T6/T7/T8=§6 集成规格（Unix socket/权限/幂等）、T2=§4 状态机沿用声明、T1 透传声明；N1~N4（§2.2~§2.5）；FR-LNX-01~09 覆盖 D0 全部 6 项决策 |
| S3 | 领域模型分离 | ✅ | 聚合根=服务实例（沿用 client-framework 判定 A1~A4）；5 类对象分类完整（域内实体含 UnixSocketEndpoint/AvaloniaShell、值对象 3 个、关联对象 7 组、过程数据、子流程显式判定为无）；与 Windows 侧差异 4 项逐条登记 |
| S4 | API 文档全局检查 | ✅（带 W2） | M1 章节结构齐备（概述/功能类型判定/接口规范/传输层错误码/等价性核对表/更新记录）；M2 方法命名引用上游契约（零改名）；M3 枚举 0 新增、引用上游；M4 占位符残留 grep=0；M5 changelog 存在。**传输层新增 3 个错误码的 code/label 未登记到枚举池/契约公共错误码表（W2）** |
| S5 | API 变更摘要 | ✅ | §6 更新记录：`initial` 行 + 变更类型词汇表沿用；传输层新增码在 §4.3 表格化 |
| S6 | PageSpec 输出校验 | ✅（带 W3） | §17 机械自检 5 项：结构完整、Action↔API（脚本：73/73 distinct、110 次出现、零臆造、退役方法零误用）、14 视图等价、主题语义、ER-04 扫描；6 项差异备案（A-1~A-6）逐条列明。**FX 逐条核查未执行（清单源文件未随 payload 分发，与 WinUI3 侧 W5 同口径，W3）** |
| S7 | 跨阶段一致性 | ⚠️ | D3 领域对象 ↔ D2 一致（UnixSocketEndpoint 替换 PipeEndpoint 两侧同载）；PageSpec Action ↔ 契约：73/73 绑定、**通知 event.install/event.settings 各 2 处引用已核**；**F→B 边界：`clients/shared` 共享方式 D1 附录D 倾向 (b) 但未终裁，影响 B/F 阶段文件布局（W1）** |
| S8 | 枚举池无冲突 | ✅ | 本模块无新增枚举；`client.themeMode` 等沿用既有池；D3 未引入重复定义。**3 个传输层错误码属错误码而非枚举，未登记（见 W2）** |

判定规则：S1~S6 全过、S7 一项 ⚠️ → **总体 WARN**（S7~S8 有未全过项=建议修复不阻塞）。

## 二、G1-01~G1-11 逐项判定（engine-rules 编号源）

| 编号 | 检查项 | 结果 | 依据 |
|------|--------|------|------|
| G1-01 | 架构文档是否与模块设计一致 | ✅ | AA 附录A（ADR-011 + ADR-010 继承）、附录B（14 视图 → Avalonia 映射表逐项对应 Windows 侧清单）、附录C（传输层映射）、附录D（共享边界方向）与 D3 决策 D-LNX-1~10、D4 §0 组件映射三处同源；FL 附录A 记录与 Windows 侧等价关系 |
| G1-02 | PRD 是否覆盖所有业务场景和角色 | ✅ | 角色唯一（本机开发者，§1.3）；BA 8 项业务活动 → FR-LNX-01~09 + E-1~E-5 全覆盖（§2.1/§2.5）；14 视图等价由 FR-LNX-05 承载 |
| G1-03 | API 设计是否完整（路径/请求/响应/错误码） | ✅（带 W2） | 帧协议引用上游逐字节一致（零改名声明显式）；错误形态三套 + 传输层 3 新码齐备；CLI 退出码引用上游；端点路径/权限/单实例/生命周期逐条定义。**W2：3 个传输层错误码未登记上游契约 §3.4 的稳定错误码表与枚举池** |
| G1-04 | 交互设计是否覆盖所有页面类型 | ✅ | 列表（ListBox/DataGrid）、表单（对话框 Window）、详情（四 Tab/环境卡）、审批类显式不适用（无审批流，沿 Windows 侧声明）；9 页 + 3 内嵌区/对话框全部定义 |
| G1-05 | API 字段与交互规格字段是否对齐 | ✅ | PageSpec 各页字段=契约响应字段直出声明；`settings.get.theme`/`params.task`/`partial.data` 等复合写法已核实为文档内字段路径表述而非方法名；`client.themeMode`/`app.info.version` 为枚举/字段引用而非臆造方法（脚本比对 0 臆造） |
| G1-06 | 状态机定义是否完整 | ✅ | 服务生命周期 ready→idle-exiting→stopped 引用上游 §4.2 并显式差异备案（断开路径：socket EOF 等价 Disconnect）；无新增业务状态；连接状态 connected/disconnected 沿用 |
| G1-07 | 枚举定义是否统一且无冲突 | ✅ | 无新增枚举；既有 7 枚举（client.themeMode 等）沿用池定义；透传枚举（taskState/phase）按池「引用但不登记」归位 |
| G1-08 | 接口路径是否符合规范 | ✅（按 RPC 映射口径） | 契约形态为本地 IPC（Unix socket），HTTP 三段式模板不适用；按 D-IPC-2/D-LNX-1 映射口径：点分命名空间 + 动作词居末，73 方法名全部沿用上游已判定合规的名称 |
| G1-09 | 设计文档 changelog 是否已填写 | ✅ | 6 份产物更新记录齐备（BA/AA/FL/D4 有 v1.0 行；D0/PRD/领域模型/D3 按各自模板归档并含版本表/更新记录）；文档头日期=2026-12-12 |
| G1-10 | 状态索引（{ws.index}）模块状态是否已更新 | ✅（带 W4） | 本次流水线的 `{ws.index}`（根 `workspace/INDEX.md`）已登记 `linux-client` 条目（D0~D4 complete、gate1 pending），Gate 后更新 gate1=pass。**但与引擎规范存在位置分歧（W4）**：profile-spec §2.2 规定 `workspace.root` 相对 profile 根 → 引擎 check/doccenter 解析到 `profiles/dev-toolbox/workspace/INDEX.md`（14 模块旧副本，可解析）；历轮流水线产物（client-framework / repo-docs / linux-client）写在根 `workspace/`，其 INDEX 为 Markdown 形态、不带 YAML 围栏，引擎解析器无法解析 |
| G1-11 | 跨阶段模型一致性 | ✅（带 W1/W2/W3） | D3 领域对象 ↔ D2 一致（差异 4 项已登记）；PageSpec Action ↔ 契约：73/73 distinct 绑定、110 次出现、零臆造、退役 `app.pickFolder` 零误用；通知 2+2 处引用已核 |

**结果判定（engine-rules §四）**：无 CRITICAL 失败 → 不构成 FAIL；3 组建议项 → **WARN（用户确认后继续）**。

## 三、建议项清单（WARN，待确认）

| # | 位置 | 问题 | 建议 |
|---|------|------|------|
| W1 | D1 附录D「共享边界」 | Core 层复用方式未终裁 | **已裁定（2026-12-12，B/F 之间）**：两侧各保留等价实现，不抽共享工程。理由=① Windows Core 含命名管道专有传输，共享须把传输抽象塞进共享工程，违背 GC-02；② 两侧 TFM（net10.0-windows vs net8.0）取最低公约数会限制 Windows 演进；③ 契约零改名 + D4 差异备案 + specs 契约对齐清单已提供等价性判据。代价=两份实现，缓解=每次触及客户端必须跑对齐清单 6 项。已落痕 AA 附录D |
| W2 | D3 §4.3 传输层错误码 | `IPC_ENDPOINT_BUSY` / `IPC_ENDPOINT_PATH_TOO_LONG` / `IPC_TRANSPORT_UNSUPPORTED` 为本契约新增，但未登记到上游契约 §3.4 稳定错误码表，也未在枚举池/公共规范留痕；零改名纪律下易被后续会话当成越界新增 | 在上游契约 §3.4 增补「平台传输层扩展码」小节（3 行表格）并在本模块 §3.4 交叉引用；本 Gate 不判 FAIL 因其属增量登记而非冲突 |
| W3 | D4 §17 / FX 逐条 | FX-001~141 逐条核查未执行（清单源文件未随 payload 分发，已 find+grep 复核）；以九维度自查 + 6 项差异备案替代 | 维持申报；待 Avalonia 栈资产建档（D0 §7.7）后将差异备案转正为栈规约并补逐条核查 |
| W4 | **{ws} 位置分歧（本次实测发现）** | 引擎规范（profile-spec §2.2：`workspace.root` 相对 profile 根）解析 `{ws.index}` = `profiles/dev-toolbox/workspace/INDEX.md`（YAML 围栏、14 模块、check C-10 判 PASS）；而历轮流水线（含本模块 D0~D4 与 client-framework / repo-docs 全部产物）写在**根 `workspace/`**，其 INDEX 是 Markdown 形态（无围栏、`>` 引用行），引擎 YAML 解析器直接报错。后果：`engine-cli check`/`doccenter` 与 GUI 领域视图看不到 client-framework / repo-docs / linux-client 三个模块的状态 | 需仓库所有者裁定（二择一，均不改本模块产物内容）：① 保持根 `workspace/` 为事实源，把 `profiles/dev-toolbox/workspace/INDEX.md` 降级为历史归档并在 README/CLAUDE.md 口径统一——注意引擎 check C-10 将继续校验旧副本（vacuously pass），需接受该偏差或在引擎侧修；② 把根 `workspace/` 全部产物迁到 `profiles/dev-toolbox/workspace/`（含三个模块的 8+3+8 份文档与报告、INDEX 合并为 17 模块），并将 INDEX 改为 YAML 围栏形态。**本次不擅自迁移**：涉及跨模块搬移与发布说明口径，超出 /pipeline 单模块范围 |

## 四、判定与门控语义

- **判定：WARN**（S7 一项 ⚠️ → WARN；engine-rules §四：WARN=列出建议项，用户确认后继续，不阻断、不回退已完成阶段）。
- W1 是范围/布局确认（需用户裁定走向）；W2 是文档登记补齐（不涉及契约行为变更）；W3 是备案维持；W4 是仓库级事实源分歧（需所有者裁定，不影响本模块产物内容）。
- **建议处理顺序**：W1（用户裁定）→ W2（上游契约补 3 行登记）→ W4（所有者裁定，可与 B 阶段并行）→ W3（备案维持）。W2 可在 B1 启动前顺手完成；W4 不阻塞 B/F（本模块产物已在根 workspace/ 自洽）。

## 五、检查执行记录

1. **产物读取**：8 份设计文档全文逐行。
2. **Action↔API 核对**（G1-11/S7）：沿用 Gate 1 既有脚本口径（简写归一化：`runtime.install.options / preview` → `runtime.install.preview`，prefix 跨行延续），D3 取 `api-client-framework.md` §4.4.1 清单（73 方法 + 退役 `app.pickFolder`）。结果：D4 **73/73 distinct、110 次出现、0 臆造、0 退役误用**；通知 `event.install`/`event.settings` 各 2 处引用另行 grep 核实。
3. **字段名噪音排除**（G1-05）：脚本标记的 `settings.get.theme`、`params.task`、`partial.data`、`app.info.version`、`client.themeMode` 逐个人工判定为字段路径/枚举引用而非方法名（对照上游 §4.4.2 字段与池定义）。
4. **三文档覆盖一致性**（G1-01/S1）：脚本提取 BA L4 名称集与 AA 子模块名集比对，8/8 相等；FL 菜单 23 项（表格行）全部可追溯到 AA 子模块。
5. **结构/占位符/文案扫描**：8 份产物模板结构 grep 通过；`{version}`/`{date}`/`{按需填写}` 残留 0；ER-04 词表 scan 0 命中。
6. **INDEX**：modules 含 `linux-client` 条目（D0~D4 complete、gate1 pending、backend/frontend todo），符合 schema。

## 六、用户确认记录