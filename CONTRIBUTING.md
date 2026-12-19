# 参与贡献 / Contributing

DevToolbox 以项目为入口，管理「这个项目用哪套运行时、哪个 Git 身份」：Go 共用核心 + CLI，Windows 原生 WinUI 3 客户端，Linux Avalonia 客户端。动手改之前先读 [README](README.md)、[docs/handbook.md](docs/handbook.md) 与 [docs/RELEASING.md](docs/RELEASING.md)。

## 开发环境

| 依赖 | 版本 | 说明 |
|---|---|---|
| Go | 以 `go.mod` 的 `go` 指令为准 | 共用核心与 CLI |
| .NET SDK | 10.0.x | Windows（WinUI 3）与 Linux（Avalonia）桌面客户端 |
| Windows | — | WinUI 3 构建与 Core 单元测试（CI 跑在 windows-latest） |

```bash
# Go 门禁（CI 同款）
gofmt -l internal cmd tools          # 必须为空
go vet ./...
go test ./internal/... -count=1

# Windows 客户端构建（Release x64 自包含）
dotnet build clients/windows/src/DevToolbox.App/DevToolbox.App.csproj \
  -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 \
  -p:SelfContained=true -p:WindowsAppSDKSelfContained=true -p:WindowsPackageType=None

# Windows 客户端 Core 单元测试
dotnet test clients/windows/tests/DevToolbox.Client.Core.Tests/DevToolbox.Client.Core.Tests.csproj \
  -c Release -p:Platform=x64 --nologo -v q
```

本地打包见 `tools/packaging/build-linux-packages.sh` 与 `tools/installer/dev-toolbox.iss`（发版说明见 RELEASING.md）。

## 目录结构

```
cmd/dev-toolbox/          Go CLI 入口与子命令（含 MCP）
internal/                 Go 共用核心（项目扫码、运行时发现/安装、Git 身份、IPC/服务）
clients/windows/          Windows WinUI 3 客户端（DevToolbox.App / Client.Core / 测试）
clients/linux/            Linux Avalonia 桌面客户端
tools/                    安装器（installer/）与 Linux 打包脚本（packaging/）
docs/                     用户手册与安全说明（中英文成对）、项目清单、合并方向
website/                  官网静态站
profiles/dev-toolbox/     设计档案 / 工作区 / 门控报告（ai-project-engine）
```

## 分支与提交

- `main` 为主分支；可切短分支合并。提交信息采用 Conventional Commits（`feat:` / `fix:` / `ci:` / `docs:`），中英文均可
- 只提交自己的改动；不要卷入其他会话的未提交文件
- 功能/用法/安装方式变化同步更新 `README.md` 与 `README.en.md`；手册改动同步 `docs/handbook.md` + `docs/handbook.en.md`、`docs/security.md` + `docs/security.en.md`（成对更新，引擎规则 DR-03）
- 设计/领域变更按引擎规则刷新 `doc-center.json`（DR-04）

## 约定与门禁

- **CI（`.github/workflows/ci.yml`）**：Go（gofmt / vet / test）在 `windows-latest` 跑；Windows 客户端 Release 构建 + `DevToolbox.Client.Core.Tests`；`.gitattributes` 固定 `*.go eol=lf`
- **会改环境或 Git 配置的操作必须先预览再确认**；扫描与检查只读，不运行项目脚本（README/手册的用户承诺不可破坏）
- **状态与凭据**：凭据不进日志、不进 IPC、不落渲染层状态；密钥导入与快照功能遵守既有边界（见 `docs/security.md`）
- **旧客户端已退役**：`clients/windows`（WinUI 3）与 `clients/linux`（Avalonia）是当前客户端；旧的 WebView/Vue 前端及相关代码已移除，不要再引入
- **Windows 客户端 XBF/pri**：`dotnet publish` 不复制 XBF/pri，打包沿用「`dotnet build` 后整体拷贝输出」的既有做法（见 `.github/workflows/release.yml`）

## 报告问题

提 issue 时带上：DevToolbox 版本（Releases 版本号或 `dev-toolbox --version`）、操作系统与架构、复现步骤、相关日志或截图；不要贴 Git 凭据、token 或私钥。
