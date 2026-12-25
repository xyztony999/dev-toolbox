<p align="center"><img src="assets/logo.svg" width="128" alt="DevToolbox logo"></p>

# DevToolbox

[![CI](https://github.com/xyztony999/dev-toolbox/actions/workflows/ci.yml/badge.svg)](https://github.com/xyztony999/dev-toolbox/actions/workflows/ci.yml)
[![Website](https://img.shields.io/badge/website-dev--toolbox.tonyxyz.com-a34b2a)](https://dev-toolbox.tonyxyz.com)
[![Release](https://img.shields.io/github/v/release/xyztony999/dev-toolbox?display_name=tag)](https://github.com/xyztony999/dev-toolbox/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](./LICENSE)
[![Go](https://img.shields.io/badge/Go-1.24+-00ADD8?logo=go&logoColor=white)](https://go.dev/)
[![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20Linux-lightgrey)](https://github.com/xyztony999/dev-toolbox/releases)

**Languages:** [中文](./README.md) · English

Website: https://dev-toolbox.tonyxyz.com

A toolbox for multi-stack project runtimes and Git identity. Start from a project, see which runtime and which Git identity it should use, then confirm the change explicitly.

- Shared Go application service used by CLI and desktop.
- Windows desktop client (WinUI3, `clients/windows`) and Linux desktop client (Avalonia, `clients/linux`); the old Go WebView host and Vue frontend are removed.

Driven by the ai-project-engine pipeline: design → Gate 1 → implement → Gate 2 (`workspace/`).

## Capabilities

### Project context

- Register / scan / rescan local projects: detect Git worktrees (including nested repos and worktrees) and build modules; extract version requirements from `package.json` engines, `.nvmrc`, `pyproject`, `pom`, Gradle toolchain/Wrapper, with source and confidence. Read-only—does not run project scripts.

### User-level runtimes

- Static discovery, inspection, and registration for Node / Java / Maven / Gradle / Android SDK / Go / Python.
- Download and install from fixed providers: preview plan (version / mirror / checksum / target / size) → explicit confirm → checksum verify → staging unpack → atomic place. Cancel and partial Android package retry supported.
- DevSwitch user-state migration (preview / backup / idempotent import). Global defaults change only when set explicitly; project and session choices do not silently rewrite them.

### Git identity

- Multi-profile archives (name / email / signingkey / gpg.format / custom keys / URL rewrite / account picker). Apply is full overwrite: managed keys missing from the profile are cleared so the previous identity does not linger.
- Dry-run and apply share one algorithm; batch multi-repo results; `includeIf` directory binding (Windows `gitdir/i` real-path match; drift warning before unbind).
- Repo scan (✓/✗/⚠/⊕), commit audit with strict gate (mailmap suggestions only—never writes `.mailmap`), read-only Git doctor, per-repo mirror push, credentials via git credential protocol into the system helper (token never stored, logged, or echoed).
- Legacy gitid (`config.json`) preview / backup / idempotent import.

### Desktop client

- The Windows desktop client is a .NET WinUI3 XAML native app (`clients/windows`): navigation shell + feature pages (Projects, Runtime, Git Identity, Settings, About, etc.) + embedded regions (RemoteManager, KeygenPanel, ProfileEditorDialog) + light/dark theme.
- The desktop client and CLI access the same Go service over the named-pipe JSON-RPC channel; the bridge exposes a whitelist only; async work does not freeze the window.
- The About page can check for updates: once a day automatically after launch (can be turned off in Settings), reading GitHub Releases metadata only—no data is uploaded. When a newer version exists it shows the release page link; downloading and installing stay your call.
- Distribution: Inno Setup installer (per-user, no admin, no PATH edits, no auto config) or portable zip.

## Downloads

Prebuilt artifacts: [Releases](https://github.com/xyztony999/dev-toolbox/releases)

- **Windows desktop client**: Inno Setup installer (per-user, no admin, no PATH edits, no auto config) or portable zip.
- **Linux desktop client (Avalonia)**: deb (Debian/Ubuntu) or portable tar.gz (self-contained; ships the desktop client and the static CLI). Commands install as `dev-toolbox` (CLI) and `dev-toolbox-gui` (desktop); rpm not provided for now (Fedora/RHEL can use the tar.gz).
- All artifacts ship with SHA256SUMS.

## Build

Requires Go ≥ 1.24; on Windows, the .NET SDK is also required for the WinUI3 client.

```powershell
# Static CLI (no CGO)
go build -o dist/dev-toolbox.exe ./cmd/dev-toolbox

# Windows desktop client (WinUI3)
dotnet build clients/windows/src/DevToolbox.App/DevToolbox.App.csproj `
  -c Release -p:Platform=x64 -p:RuntimeIdentifier=win-x64 `
  -p:SelfContained=true -p:WindowsAppSDKSelfContained=true -p:WindowsPackageType=None
```

CLI examples:

```text
dev-toolbox project scan <path>
dev-toolbox runtime discover [dir] / install <tool> <selector> --confirm
dev-toolbox runtime legacy devswitch inspect|preview|import
dev-toolbox git profiles / use <id> --confirm / current / bind <id> <dir> --confirm
dev-toolbox git scan / audit --expect <id> --strict / doctor
dev-toolbox git legacy preview|import
dev-toolbox update    # check for updates; prints JSON to stdout
```

## Security boundaries

- Scan and doctor are read-only; never run project scripts, wrappers, hooks, or candidate binaries.
- The update check sends an anonymous read-only request to a fixed release source; it uploads nothing and never downloads or installs on its own.
- Installs write only under DevToolbox user directories; no PATH / registry / shell profile edits; no automatic default switch.
- Git config truth is Git itself; writes go through `git config` only after explicit confirm.
- Credential tokens enter the system helper via the git credential protocol only—never profiles, logs, or echoes.
- Legacy migration: preview → backup → idempotent import by source summary; does not hijack old commands or co-write old files.

More detail: [Security notes](./docs/security.en.md) · [User handbook](./docs/handbook.en.md)

## Repository layout

- `cmd/` `internal/`: CLI and core (project / runtimecatalog / runtimeinstall / userstate / gitidentity / ipc / session).
- `clients/`: Windows WinUI3 desktop client (`clients/windows`).
- `profiles/`: ai-project-engine assets—business knowledge (business / design / service / architecture), profile contracts and doc-center data, plus the historical design archive of the Oct–Nov 2026 modules.
- `docs/`: handbook, security, merge direction, inventory.
- `website/`: marketing site (Cloudflare Workers Static Assets).
- `tools/`: inventory scripts and icon generator.
- `workspace/`: the active design workspace—D0–D4 design, enum pool and module index ({ws.index}).

## Origins & acknowledgements

Git identity semantics come from [gitid](https://github.com/xyztony999/gitid); runtime management and download providers from [DevSwitch](https://github.com/xyztony999/devswitch) (same author, MIT). Migration is validated against original sandbox behavior specs; upstream projects stay independent. See [NOTICE](./NOTICE).

Third-party: [ulikunitz/xz](https://github.com/ulikunitz/xz) (BSD-3-Clause).

## License

[MIT](./LICENSE) © 2026 Xinyi Zhang
