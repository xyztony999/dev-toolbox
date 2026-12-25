# 发版规定 / Release Policy

> 适用范围：DevToolbox（github.com/xyztony999/dev-toolbox）——Go 共用核心 + CLI、Windows WinUI 3 桌面客户端、Linux Avalonia 桌面客户端。
> 核心原则：**版本号与 GitHub Release 代表一次可下载安装的构建批次；打 `v*` tag 触发全量跨平台构建与发布。**

## 一、什么改动才发版（跳版本号 + 打 tag）

会进入发布产物的改动：

- Go 代码：`cmd/`、`internal/`（CLI 与共用核心）
- 桌面客户端：`clients/windows/`（WinUI 3）、`clients/linux/`（Avalonia）
- 打包与安装器：`tools/installer/`、`tools/packaging/`
- 品牌/图标等进入产物的资源

多个改动攒批，一次发一个 Release，不逢 commit 必发。

## 二、什么改动不发版（只 commit + push）

- 纯文档：`README.md` / `README.en.md` / `docs/` / `website/` 文案 / `profiles/`
- CI 配置（不改变产物形态时）
- 测试与注释等不改变行为与产物的改动可按需跟发版，但不必单独发版

## 三、版本号方案（语义化 `0.MINOR.PATCH`）

- **唯一版本源 = tag `vX.Y.Z`**（`release.yml` 用 `${GITHUB_REF_NAME#v}` 生成文件名、安装包 `AppVersion` 与 Release 标题）
- 仓库内没有独立的 CHANGELOG；发版说明由 workflow 写入固定模板 + GitHub 自动 commits 列表。
  版本号本身内嵌在源码里、**不会**从 tag 自动注入，打 tag 前必须手工对齐（见 §五第 0 步）
- 语义：MINOR = 新能力/大改动，PATCH = 修复与小改进；`0.x` 阶段接口可能变，破坏性变化写进 Release 说明
- 当前基线：`v0.2.2`

## 四、发版时机（默认手动）

- 代码改动先 commit + push 攒着；**维护者明确说发版才打 tag**
- Windows / Linux 客户端与 CLI 同版本号一起发；不单独发某个平台

## 五、发版 checklist（打 tag 前必做）

0. **对齐内嵌版本号**（五处，全部等于 tag 去掉 `v`，如 `0.2.2`）：`internal/ipc/protocol.go` 的 `ServiceVersion`、
   `clients/windows/Directory.Build.props` 与 `clients/linux/Directory.Build.props` 的 `<Version>`、
   两端 `src/DevToolbox.Client.Core/Rpc/RpcClientOptions.cs` 的 `ClientDefaults.Version`。
   漏改的后果：客户端握手版本配对失败，连不上服务；或者检查更新拿错的当前版本去比
   （例如内嵌仍是 0.2.1 的 v0.2.2 安装包，会一直提示「发现新版本 0.2.2」）。
   tag 必须是 `vX.Y.Z`：非语义化 tag 会让旧版本的检查更新得到「无法判断」。
1. **查并行 WIP**：`git status`，只提交本次要发布的改动（工作区常有其他会话的未提交文件，不要卷入）。
2. **查最新版本**：`git tag --list 'v*'`、`gh release list`，避免撞号（当前最新 v0.2.2）。
3. **门禁**：`main` 上 `ci.yml` 绿——
   - `gofmt -l internal cmd tools` 为空、`go vet ./...`、`go test ./internal/... -count=1`
   - Windows 客户端 Release 构建与 `DevToolbox.Client.Core.Tests` 通过
   （本地可复跑同款命令：`gofmt -l internal cmd tools`、`go vet ./...`、`go test ./internal/... -count=1`、`dotnet build clients/windows/src/DevToolbox.App/DevToolbox.App.csproj -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:SelfContained=true -p:WindowsAppSDKSelfContained=true -p:WindowsPackageType=None`、`dotnet test clients/windows/tests/DevToolbox.Client.Core.Tests/DevToolbox.Client.Core.Tests.csproj -c Release -p:Platform=x64 --nologo -v q`）
4. **同步文档（DR-03）**：功能/用法/安装方式有变化时更新 `README.md` 与 `README.en.md`；手册相关改动同步 `docs/handbook.md` / `handbook.en.md`（成对更新）；新增文档更新 `docs/README.md` 索引。
5. **提交并推送 `main`**，等 `ci.yml` 绿。
6. **打 tag 推送**：`git tag vX.Y.Z && git push origin vX.Y.Z`。
7. **观察 `Release` 工作流四个作业全绿**（cli-portable / gui-windows / gui-linux / release）：
   - CLI 便携包 4 个：`dev-toolbox-<版本>-{linux,windows}-{amd64,arm64}.{tar.gz,zip}`
   - Windows 桌面：`dev-toolbox-gui-<版本>-windows-amd64-setup.exe` + `dev-toolbox-gui-<版本>-windows-amd64.zip`
   - `gui-windows` 编完安装包会静默安装并启动装出来的主程序（`tools/installer/smoke-install.ps1`），
     启动即崩会阻断发布；手动触发（workflow_dispatch）只走这条构建与冒烟，不建 Release
   - Linux 桌面：`dev-toolbox-gui_<版本>_<arch>.deb` + `dev-toolbox-<版本>-linux-<arch>.tar.gz`（amd64/arm64；rpm 按脚本设计跳过）
   - `SHA256SUMS.txt`
8. **核对 Release**：标题 `DevToolbox vX.Y.Z`、资产齐全、说明里的下载指引与真实产物名一致。
9. **通知升级**：提示从 Releases 下载新版本；Windows 安装包为当前用户安装、不修改 PATH。

### 漏步恢复

- tag 推错或 CI 挂：删本地+远端 tag（`git tag -d vX.Y.Z && git push origin :refs/tags/vX.Y.Z`）→ 修复提交 → 在新 commit 重打同名 tag。
- Windows 打包失败：常见为 Inno Setup 未装（workflow 会自动 `choco install innosetup`）或 XBF/pri 拷贝遗漏（构建步骤按既有写法保留整目录拷贝）；
  安装包冒烟失败（装出来的主程序启动即崩）多半是主程序被改名，破坏了 WinUI3 的 `<exe>.pri` 配对——主程序保持构建产物原名 `DevToolbox.App.exe`。
- Linux 打包失败：检查 `tools/packaging/build-linux-packages.sh` 与 `.NET 10` 发布参数；`SHA256SUMS` 不含 rpm。
- Release 已生成但资产缺失：修复后重打同一 tag（先删旧 Release 与 tag）。

## 六、安装与升级口径

- **Windows 桌面客户端**：`dev-toolbox-gui-*-windows-amd64-setup.exe`（用户级安装，无需管理员；不改 PATH、不自动执行配置）或便携 zip（内含同名静态 CLI）
- **Linux 桌面客户端（Avalonia）**：Debian/Ubuntu 用 `dev-toolbox-gui_*_<架构>.deb`（含桌面客户端与静态 CLI，自包含）或 `dev-toolbox-<版本>-linux-<架构>.tar.gz` 便携包
- **CLI**：`dev-toolbox-<版本>-<os>-<arch>` 便携包（解压即用）
- 校验：对照 `SHA256SUMS.txt`；用户手册见 [docs/handbook.md](handbook.md)
