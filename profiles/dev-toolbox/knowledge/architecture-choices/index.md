# 技术选型与依据

> 2026-12-10 沿革：客户端框架宿主路线已被 ADR-010 修订——Windows 桌面客户端转为 WinUI3 原生（.NET XAML）+ Go 常驻服务（命名管道 JSON-RPC），WebView/Vue 选型保留为历史记录。
> 2026-12-12 沿革：前端栈资产治理已完成——退役栈 `go-webview-vue3-antd` 退出激活链，新增栈 `windows-winui3`（WinUI3 规约/编排 agent/前端规格）经 engine-cli use 激活并与 dev-toolbox 业务 profile 的 depends 对齐；business slots.frontend_root 改为 `clients/windows`、target_platforms 改为 `[windows]`（见 workspace/00-architecture/client-framework/application-arch.md 附录A/附录D，与 profiles/windows-winui3/）。

用户已确定 Go 共用核心不变；桌面宿主经 ADR-010 修订为 WinUI3 原生（.NET XAML）+ Go 常驻服务，Vue/AntD 与 Go embed 前端配套作为历史记录保留，前端栈角色已由 `windows-winui3` 栈承接（2026-12-12 建档激活）。

- Go 核心与无 GUI CLI：参考 DevSwitch go.mod 的 Go 1.24 基线；本轮不创建 go.mod，最终工具链版本于实现时锁定。
- WebView 宿主：优先评估复用 DevSwitch 的 webview_go/systray 集成；Windows WebView2、Linux GTK/WebKitGTK 的 CGO 和本机依赖需真实验证，未切换到 Wails/Tauri/Electron。
- Vue/AntD：gitid 与 deck-loop 已有 Vue 3.5、ant-design-vue 4.2.6 工程经验；这些是来源声明，非最新版本或兼容性保证。实际 package.json/lockfile 实施时确定。
- Go 项目核心不依赖正在被管理的 Node/Python/Java。Node 只用于前端开发/构建和本轮静态盘点脚本。
- 当前交付与发布矩阵为 Windows（x64/arm64 CLI 目标保留于发布脚本）；Linux 分发暂时不提供，待有新项目再评估；macOS 不在已验证矩阵。
- 用户数据需要独立命名空间与 schema；不复用旧项目的写入路径。具体路径和迁移协议留待设计。
- DevSwitch 的用户级 `state.json` 是运行时迁移来源：`current` 保存七种工具的全局选择，`runtimes` 保存已发现/导入/下载实例元数据。新产品须显式预览、备份后导入到自己的本机状态；旧文件与运行时目录保持原位，迁移不自动重写旧状态、shell profile 或 PATH。
- 项目/会话选择是对全局默认的有作用域覆盖；只有显式“设为全局默认”才更新 GlobalRuntimeSelection。DevSwitch 项目自动切换的会话级语义不得被折叠成全局选择。

实现边界：核心 UI 无关、桌面桥接白名单、可取消耗时操作、凭据不广播、解析与文件系统副作用分离。项目扫描默认不运行任何项目命令。
