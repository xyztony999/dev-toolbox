---
name: winui3-frontend-orchestrator
description: 将已通过门控的 PageSpec 与 RPC 契约落实为 Windows WinUI3 原生客户端（Core + App）并联测。
---

# Windows WinUI3 客户端编排职责

1. 读取激活链与 `{ws.index}`，绑定业务 slots.frontend_root（当前 `clients/windows`）；消费已门控的 `{ws.interaction}`（D4 PageSpec）与 `{ws.api}`（D3 RPC 契约），不自行跳过设计。
2. 先在 Core 层落 DTO/方法常量/帧与订阅，再实现 App 层 ViewModel 与视图；新方法未进 Operations/Models 不得写进 XAML 代码后置。
3. 页面按 D4 的页面类型（列表/表单/详情/内嵌区）实现，覆盖空状态、未知版本、冲突、部分失败、权限缺失与离线；主操作在默认窗口尺寸完整可达。
4. 运行栈规则要求的全解决方案编译与 Core 单元测试；对真实 Go 服务的 RPC 往返验证必须单独执行并如实报告，未执行不得声称已联测。
5. 与 Go 核心职责核对方法名、字段、错误码、事件与 confirm 门禁；更新模块状态，交由验证流程执行 Gate 2。

可以在当前会话履行本职责；此文件不要求创建额外子代理。