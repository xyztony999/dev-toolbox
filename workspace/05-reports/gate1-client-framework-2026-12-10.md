# Gate 1 验证报告 — 设计→代码门控（client-framework）

| 属性 | 值 |
|------|-----|
| 模块 | client-framework（platform 域） |
| 检查时间 | 2026-12-10 |
| 执行者 | validation skill · Gate 1（门控检查员，只查不改） |
| 编号源 | `.claude/rules/engine-rules.md` G1-01~G1-11（唯一编号源）+ design skill S1~S8 阶段汇总预检 |
| 契约形态 | 本地 IPC：Windows 命名管道 JSON-RPC 2.0（ADR-010；非 HTTP） |
| **判定** | **WARN** —— 无 CRITICAL 阻断项，G1-01~G1-11 全部通过；7 组建议项待用户确认后继续（确认记录见 §6） |

## 检查对象

| 阶段 | 产物 | 路径 |
|------|------|------|
| D0 | 需求澄清报告（决策基准） | `workspace/00-architecture/client-framework/00-requirement-clarification.md` |
| D1 | BA/AA/FL 三文档 | `workspace/00-architecture/client-framework/{business-arch,application-arch,function-list}.md` |
| D2 | PRD + 领域模型 | `workspace/02-detailed/prd/client-framework/{prd,domain-model}.md` |
| D3 | RPC 契约 | `workspace/02-detailed/api/client-framework/api-client-framework.md` |
| D4 | 交互规格（PageSpec） | `workspace/02-detailed/interaction/local-developer/client-framework/client-framework.md` |
| 共享 | 枚举池 / 状态索引 | `workspace/01-solution/common-spec/enum-pool.md`、`workspace/INDEX.md` |

全部 9 份产物逐行读取；D3/D4 引用的代码基线在本仓实文件逐点核实（命令与输出见 §5）。

## 一、S1~S8 阶段汇总预检（design skill Gate 1 节）

| # | 预检项 | 结果 | 依据（本次实查） |
|---|--------|------|------|
| S1 | 三文档全局检查 | ✅ | BA（2 L2/3 L3/8 L4）、AA（平台支撑域 P-01~P-04）、FL（15 项菜单）三层树一致；AA 附录A 裁定 D0 §7 全部 7 项输入（仓库布局/技术基线/生命周期/视图映射/桥接映射/栈治理/CI）；D0 六项决策全部落 AA 附录A ADR-010 与 PRD §3；知识库双登记已核实（design-decisions/index.md:4,12；architecture-choices/index.md:3,5） |
| S2 | PRD 完备性检查 | ✅ | G1~G5（PRD §1~§4）、T2=§7、T6=C-4、T7=C-7、T8=C-5、T9=C-6、T3 显式不适用（§2）、T4/T5 台账类不适用、N1~N4（§8~§11）全覆盖；15 项菜单 → FR 映射表（§12）无遗漏 |
| S3 | 领域模型分离 | ✅ | 聚合根=服务实例（A1~A4 4/4，domain-model.md §2）；5 类对象分类完整（聚合根 1/域内实体 2/值对象 2/关联领域对象 3 组/过程数据 8 项）；子流程=无（显式判定含理由） |
| S4 | API 文档全局检查 | ✅（带 W3） | M1 章节结构：🔒1.x/2.x/4.x/6.x 齐备（§2 不适用已按 D-IPC-12 工具类裁剪声明）；M2 方法命名按 D-IPC-2 映射规约合规（见 G1-08）；M3 枚举 7/7 有定义；M4 占位符残留 grep=0；M5 changelog 存在。**两处叙事计数笔误见 W3**，方法清单本体（73=69+4）自洽 |
| S5 | API 变更摘要 | ✅ | §6 更新记录：版本号规则+变更类型词汇表+8 行结构化变更（initial/interface_added/removed/changed/rule_added/state_added/event_added） |
| S6 | PageSpec 输出校验 | ✅（带 W5） | §17 机械自检 5 项经本 Gate 重验全过（结构完整/Action↔API/14 视图覆盖/主题语义/ER-04 文案）；**FX-001~141 逐条清单未随 payload 分发**（d4-interaction.md 仅 9 行编号索引表，已 find+grep 核实，D4 §17 如实申报"本阶段未逐条运行"）→ 以九维度（§1~§16）+技术等价映射替代，见 W5 |
| S7 | 跨阶段一致性 | ⚠️ | API 领域对象 ↔ D2 领域模型：聚合根/对象分类/关联对象一致；**1 处值名不一致（W1）**。PageSpec Action ↔ API 接口：69/73 方法被绑定、**0 个臆造方法**（唯一非 D3 名为 app.pickFolder，D4 中仅作退役说明出现 1 次）；**5 个 legacy 迁移方法无 UI 绑定（W2）** |
| S8 | 枚举池无冲突 | ✅（带 W1 关联） | D3 §3.4 引用 7 枚举与枚举池 7 行一一对应、值集一致（lifecycleState/connectionState/clientKind/compatResult/eventType/themeMode/packageState）；池内无重复；透传枚举（taskState/phase）按池"引用但不登记"节归位 |

判定规则（design skill）：S1~S6 全过、S7 一项 ⚠️ → **总体 WARN**（S7~S8 未全过=建议修复不阻塞）。

## 二、G1-01~G1-11 逐项判定（engine-rules 编号源）

| 编号 | 检查项 | 结果 | 依据 |
|------|--------|------|------|
| G1-01 | 架构文档与模块设计一致 | ✅ | AA 附录B 14 视图映射 ↔ D4 壳+9 页+3 内嵌区（14 个旧 .vue 文件名逐一在 D4 出现，循环核验 14/14 OK；与 `frontend/src` 磁盘清单一致）；AA 附录C 组级映射（7/7/3/14/3/35/2=71）↔ D3 方法清单；AA 调用关系/树/正文三处同步；FL 附录A 两处 D1 裁定显式记录备审 |
| G1-02 | PRD 覆盖所有业务场景和角色 | ✅ | 角色 3 个（§2）+ BA 8 项业务活动全部映射 FR-P01-01~FR-P04-05；15 项菜单全覆盖（§12）；异常场景 E-1~E-10（§9）承接 D0/PRD 事件流改道语义 |
| G1-03 | API 设计完整（路径/请求/响应/错误码） | ✅（带 W3） | 73 方法（69 继承+4 新增，§4.4.1 逐行清点）均有 params/result/专属错误/幂等/副作用列（§4.4.2/4.4.3 逐域表）；错误形态三套齐备（保留数值码 -327xx、业务码 -32000+data.code、部分失败 data.partial）；CLI 退出码 0/2/3/4/5/6 grounded。**W3：两处计数笔误** |
| G1-04 | 交互设计覆盖所有页面类型 | ✅（带 W2） | 列表（DataGrid/ListView）、表单（ContentDialog/独立页，§2 确认项 5）、详情（项目四 Tab/任务卡/环境卡）均有；审批类显式不适用（PRD §2/§11 无审批流，声明合规）。**W2：旧视图内嵌的迁移区块未入新页** |
| G1-05 | API 字段与交互规格字段对齐 | ✅ | 逐域比对通过：Project（model.go:79-94）↔ ProjectsPage 字段；Profile（store.go:44-55）/ConfigChange（apply.go:38-45）↔ GitIdentityPage+ChangeTable 列；InstallProgress/PackageResult/Event（plan.go:114-147）↔ RuntimeInstallPage 任务卡；KeygenResult（keygen.go:153-163）/Partial（:187-188）↔ KeygenPanel；Preview/OpenResult（session.go:31-48）↔ SessionManagerPage；settings 视图 schema/revision/theme/customAccent/sourceProjects/snapshots（desktop.go:988-995）↔ SettingsPage；userstate 字段 id/version/label/localHome/source（userstate.go:39-47）↔ RuntimeSettingsPage DataGrid；app.info（desktop.go:943-957）↔ About/Settings；SnifferDrift↔解绑卡字段一致 |
| G1-06 | 状态机完整（状态/流转/触发条件） | ✅（带 W4） | 服务生命周期表（§4.2：从/触发/动作/至）+连接状态（含 4 类断开触发）+任务状态沿用声明（plan.go:130-139）；PRD §7 三态机齐备。**W4：idle-exiting 孤儿状态** |
| G1-07 | 枚举统一无冲突 | ✅（带 W1） | 池 7 枚举无重复、值集与 D3/D4 使用一致；install.packageState=done/reused/failed 与 plan.go:126 注释一致。**W1：D2 domain-model 的 clientKind 值名 `tray-reserved` 与池/D3 的 `tray` 不一致** |
| G1-08 | 接口路径符合规范（/domain/resource/action） | ✅（按 RPC 映射口径） | 契约形态为本地 IPC（模块背景与 ADR-010），HTTP 三段式路径模板不适用；按 D-IPC-2 声明的映射口径判定：点分命名空间 `<域>[.<子资源>].<动作>`（域→资源→动作对应、动作词居末）——73 方法全部合规（两段 settings.get / 三段 runtime.install.start）；形态偏差按指令记入建议项 W6，不判 FAIL |
| G1-09 | 设计文档 changelog 已填写 | ✅ | 7 份产物更新记录全部存在且含 v1.0 行；文档头日期=更新记录日期=2026-12-10（GL-001a）；D3 另有版本号规则与变更类型词汇表 |
| G1-10 | 状态索引模块状态已更新 | ✅ | INDEX.md stages：requirement/api/interaction=complete（含 note）、backend/frontend/validation=todo、gate1=pending——与产物实况一致（本次 Gate 1 后更新 gate1，见 §7） |
| G1-11 | 跨阶段模型一致性 | ✅（带 W1/W2） | API 领域对象 ↔ D2：一致（W1 值名除外）；PageSpec Action ↔ API：0 臆造、69/73 绑定（W2 5 个 legacy 未绑定）；INDEX note「52 个引用精确命中」与本次实测口径不同（实测 69 distinct/120 occurrences，见 W7），方向性结论一致（无臆造） |

**结果判定（engine-rules §四）**：无 CRITICAL 失败 → 不构成 FAIL；7 组建议项 → **WARN（用户确认后继续）**。

## 三、建议项清单（WARN，待确认）

| # | 位置 | 问题 | 建议 |
|---|------|------|------|
| W1 | D2 domain-model.md §3（ChannelConnection 行）vs 枚举池/D3 §4.4.2 | clientKind 值名不一致：D2 写 `client / cli / tray-reserved（预留）`，池与 D3 service.hello 参数为 `client\|cli\|tray`（tray=预留） | 将 D2 值名统一为 `tray`（"预留"作备注而非值的一部分）；值一经发布不改义，当前尚未实现，改动零成本 |
| W2 | D4 §5/§7 vs D3 §4.4.1（5 方法）vs 旧视图事实 | `legacy.inspectDevSwitch/previewDevSwitchImport/importDevSwitch`、`git.legacyPreview/legacyImport` 在 D3 契约中保留（继承 69 之列）但 D4 无任何 UI 绑定；而旧 RuntimeSettings.vue（首屏 reload 调 legacy.inspectDevSwitch，:44-80 备份导入流）与旧 GitIdentity.vue「迁移与凭据」页签（:615-651）有真实用户面迁移功能——与 FR-P02-02「功能不弱于旧客户端（功能无空窗）」的等价声明存在缺口 | 二选一并留痕：① RuntimeSettingsPage 增「DevSwitch 迁移」区块、GitIdentityPage 增迁移页签，绑定 5 方法；② 在 D4 §2 裁定记录「迁移功能收编为 CLI-only/由业务模块流水线承接」并同步 D3 §4.4.3 备注。两法均消解契约保留与 UI 缺位的矛盾 |
| W3 | D3 行 261、行 414 | 叙事计数笔误：§4.4.3 标题「继承方法详情（70 个）」实为 69（§4.4.1 实测 69 继承+4 新增）；更新记录 initial 行「74 方法」实为 73（§1.2/§4.4.1/§5.1 均为 73）。方法清单本体自洽，不构成契约歧义 | 两处文字改为 69 / 73，随下次 minor 修订落 changelog（文档修正不动接口，类型可用 rule_added 附注） |
| W4 | D3 §4.2 vs 枚举池 ipc.lifecycleState | 状态转换表无 `idle-exiting` 的进出边：表内 ready→（宽限计满）→stopped 直接跳转；而枚举值集与 D2 §3 均含 idle-exiting——孤儿状态值 | 补边（ready→idle-exiting 于 refs=0 且无活跃会话时；idle-exiting→ready 于新连接建立时；idle-exiting→stopped 于宽限计满）或从枚举/领域模型删除该值 |
| W5 | D4 §17 / d4-interaction.md 分册 | FX-001~141 逐条核查未执行（清单源文件未随 payload 分发，仅 9 行索引表，本 Gate find+grep 复核属实）；D4 以九维度自查+WinUI3 事实等价映射替代（栈资产未建档） | 如实维持 D4 §17 申报；待 winui3 栈资产建档（AA 附录D 治理项）后将本表转正为栈规约并补逐条核查；Gate 2 前端扫描若沿用 vue 专项 FE 清单需按同口径替换为等价映射 |
| W6 | D3 D-IPC-2（形态偏差备案） | RPC 点分命名 vs 引擎 `/domain/resource/action` HTTP 三段式模板的形态偏差（模块背景已预授权按映射口径判定）；另 service.hello 的 `hello` 非严格动词（动作词居末规则的词性小偏差） | 维持 D-IPC-2 映射声明作为 G1-08 合规依据（已备案于 D3）；hello 词性偏差随 D-IPC-2 备注即可，无需改名（迁移基线零改名原则优先） |
| W7 | INDEX.md interaction note | note 称「Action 与 D3 方法名 52 个引用精确命中」，与本次实测（69 distinct 方法被引用/120 次出现，脚本比对）口径不一；方向性结论（无臆造方法）一致 | 以本报告实测数为准更新 note 措辞（或在 note 标注口径为 Action→API 行精确匹配数） |

## 四、判定与门控语义

- **判定：WARN**（design skill 规则：S7 一项 ⚠️ → WARN；engine-rules §四：WARN=列出建议项，用户确认后继续，不阻断、不回退已完成阶段）。
- W1/W3/W4 为文档修正（不涉及契约/行为变更）；W2 为范围确认（需用户裁定走向）；W5/W6/W7 为备案/口径类。
- **建议处理顺序**：W2（用户裁定）→ W1/W3/W4（文档小修，可并入同一次修订）→ W7（INDEX 措辞）→ W5/W6（备案维持）。全部可在 B1 启动前完成，无需重跑 D 阶段。

## 五、检查执行记录（命令与输出摘要）

1. **规则源读取**：validation SKILL.md（Gate 1 节全文）、engine-rules.md（G1-01~G1-11 全文）、design SKILL.md S1~S8 节、d3-api.md M1~M5 表、d4-interaction.md FX 索引表（9 行）、engine/06-engine-docset-design.md §2.5（gates 状态枚举 todo|pending|pass|fail）。
2. **产物读取**：§检查对象所列 9 文件全文逐行。
3. **代码基线核实**（D3/D4 引用的映射基线，逐点通过）：
   - `grep -c`/`case "` 清点 `internal/desktop/desktop.go` 主分派：**71 操作**（settings 7/project 7/app 3/runtime 14/legacy 3/git 35/session 2）；5 个 `__devToolbox*` 绑定存在；`__devToolboxCancel` 空实现 desktop.go:87-89 ✓；requestId 1..128 校验 :160-162 ✓；`failed()` 首 token 稳定码 :1108-1114 ✓；部分失败 OK:false+Data 并存 :858-864 ✓；clientInfo :943-957 ✓；settings 视图 schema :988-995 ✓；AllowPathLookup :170 ✓；app.open 白名单 :1059-1084 ✓；credentialSet 一次性 token :810-814 ✓；applyProfile dryRun 同入口 :519-531 ✓
   - `frontend/src/*.vue` = **14 文件**，与 AA 附录B/D4 等价关系逐一对应 ✓
   - `internal/runtimeinstall/plan.go:114-147`（Progress/PackageResult/InstallTask/Event+sequence 可丢弃语义注释）、`internal/gitidentity/{store.go:44-55,legacy.go:226-230,apply.go:38-45,keygen.go:153-163,185-190}`、`internal/session/session.go:31-48`、`internal/project/model.go:79-94`、`internal/userstate/userstate.go:39-47`、`cmd/dev-toolbox/project.go:29,66,185-198`（退出码 2/3/4/5）、`git.go:485-488` ✓ 全部与契约引用一致
4. **方法集合比对**（G1-11/S7）：脚本 `workspace/05-reports/.gate1_work/g1_11_action_check.py`（`python -I` 运行，含简写归一化）——D3 73 方法；D4 引用 69 distinct/120 occurrences；未绑定 5 个（全部 legacy 迁移族）；臆造 0；app.pickFolder 仅以退役说明出现 1 次。
5. **计数核对**（G1-03/S4）：`grep -c '| 继承 |'`=69、`| 新增 |`=4；「70 个」行 261、「74 方法」行 414 为笔误（W3）。
6. **枚举一致性**（G1-07/S8）：池 7 枚举 ↔ D3 §3.4 ↔ D2 §3 ↔ D4 使用逐值比对；`tray-reserved` 仅见于 D2（W1）。
7. **知识库登记**（G1-01）：`profiles/dev-toolbox/knowledge/design-decisions/index.md:4,12`（ADR-002 修订+ADR-010）、`architecture-choices/index.md:3,5` ✓。
8. **其他存在性**：`profiles/go-core/skills/core-specs/SKILL.md` 存在（D3 引用的技术规约）✓；d4-interaction.md 全文仅 9 行 FX 索引（W5 复核）✓。

## 六、用户确认记录

> 待用户确认后填写：确认人 / 日期 / 对 W1~W7 的逐项裁定（接受现状或按建议修复）。确认记录按 engine-rules §四要求写入本节；确认前 B1 不得启动。
>
> **已填写（2026-12-10）**：用户逐项裁定经主会话转达——先修文档再放行代码阶段；W2 裁定为补迁移 UI；W5/W6 维持备案。下表为确认记录，对应文档修订已执行（改动文件见各行处置说明）。

| 建议项 | 裁定（接受/修复/其他） | 确认人 | 日期 |
|--------|----------------------|--------|------|
| W1 | 修复——domain-model.md §3 ChannelConnection 值名 tray-reserved 统一为 tray，「预留」改为备注说明（值的一部分不再含预留字样） | 用户（经主会话转达） | 2026-12-10 |
| W2 | 修复（裁定=补迁移 UI）——D4 RuntimeSettingsPage 增「DevSwitch 迁移」区块（绑定 legacy.inspectDevSwitch / legacy.previewDevSwitchImport / legacy.importDevSwitch，对应旧 RuntimeSettings.vue 首屏检查与备份导入流，预览/备份确认齐备，旧数据只读发现）；GitIdentityPage 增「迁移」页签（绑定 git.legacyPreview / git.legacyImport，对应旧「迁移与凭据」页签）；D3 §4.4.3 legacy 域增备注：5 个迁移方法已有 UI 绑定，非 CLI-only | 用户（经主会话转达） | 2026-12-10 |
| W3 | 修复——§4.4.3 标题「70 个」改 69、更新记录 initial 行「74 方法」改 73；changelog 增一行 rule_added 附注（不动接口） | 用户（经主会话转达） | 2026-12-10 |
| W4 | 修复——§4.2 生命周期转换表补 idle-exiting 进出边：ready→idle-exiting（refs=0 且无活跃会话，进入宽限）、idle-exiting→ready（新连接建立）、idle-exiting→stopped（宽限计满） | 用户（经主会话转达） | 2026-12-10 |
| W5 | 接受现状备案——维持 D4 §17 申报与九维度自查；FX-001~141 逐条核查待 winui3 栈资产建档（AA 附录D 治理项）后转正补查；Gate 2 前端扫描按等价映射口径替换 | 用户（经主会话转达） | 2026-12-10 |
| W6 | 接受现状备案——维持 D-IPC-2 映射声明作为 G1-08 合规依据；hello 非严格动词随 D-IPC-2 备注，不改名（迁移基线零改名优先） | 用户（经主会话转达） | 2026-12-10 |
| W7 | 修复——INDEX.md interaction note 按 Gate 1 实测口径改写（69 distinct/120 次出现），并补记 W2 修订后复测口径（74/74 distinct、131 次出现、无未绑定，python -I 简写归一复测） | 用户（经主会话转达） | 2026-12-10 |

## 七、状态索引写回

INDEX.md `modules.client-framework.gates.gate1` 已按 engine/06 §2.5 schema 更新（status 枚举 todo|pending|pass|fail；WARN 判定以 status=pass + note 携带判定明细与报告指针，见 INDEX 注释）。

## 更新记录

| 版本 | 日期 | 更新说明 |
|------|------|---------|
| v1.0 | 2026-12-10 | Gate 1 首次执行：G1-01~G1-11 全过（无 CRITICAL）；S1~S8 中 S7 ⚠️；判定 WARN，7 组建议项（W1~W7）待用户确认 |
| v1.1 | 2026-12-10 | 用户逐项裁定（经主会话转达）填写 §6 确认记录；W1/W2/W3/W4/W7 文档修订已执行，W5/W6 维持备案 |
