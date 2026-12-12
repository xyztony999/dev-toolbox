#!/usr/bin/env bash
# 构建 dev-toolbox 的 deb 与 rpm 包。
# 用法：build-linux-packages.sh <版本(不带v)> <amd64|arm64> <二进制路径> [gui]
#   缺省打包 CLI；第 4 个参数为 "gui" 时打包桌面客户端（依赖 GTK/WebKitGTK 4.1）。
# 产物输出到当前目录：
#   CLI: dev-toolbox_<版本>_<架构>.deb / dev-toolbox-<版本>-1.<rpm架构>.rpm
#   GUI: dev-toolbox-gui_<版本>_<架构>.deb（rpm 暂不打包 GUI）
#
# ⚠ 当前状态（2026-12-12）：本脚本保留用于未来 Linux 客户端立项时恢复打包能力，
#   **release.yml 已不再调用它**——仓库现在只发布 Windows 产物（Windows/WinUI3，
#   见 profiles/dev-toolbox/workspace 的 repo-docs 模块与 workspace/INDEX.md）。
#   重新启用前必须先核对并大概率调整：
#     1. GUI 分支描述的 dev-toolbox-gui / libwebkit2gtk-4.1-0 / libgtk-3-0 依赖来自已退役的
#        Go WebView+Vue 客户端（client-framework D0 决策 2：webview_go 宿主与 Vue 前端已移除）；
#        若未来 Linux 桌面客户端是 Qt/GTK/Avalonia 等另一技术栈，依赖行与产物名都要重写。
#     2. 安装的 LICENSE/NOTICE/README.md 复制自仓库根；若目录布局变化需同步改 "$repo" 解析。
#     3. CLI 分支只需 Go 静态二进制，通常开箱可用；但仍建议在真机（或容器）跑一次冒烟。
#   恢复路径：在 .github/workflows/release.yml 里新增 linux 目标/作业并重新接入本脚本。
set -euo pipefail

version="${1:?用法: build-linux-packages.sh <版本> <amd64|arm64> <二进制路径> [gui]}"
deb_arch="${2:?用法: build-linux-packages.sh <版本> <amd64|arm64> <二进制路径> [gui]}"
bin="${3:?用法: build-linux-packages.sh <版本> <amd64|arm64> <二进制路径> [gui]}"
variant="${4:-cli}"

case "$deb_arch" in
  amd64) rpm_arch=x86_64 ;;
  arm64) rpm_arch=aarch64 ;;
  *) echo "不支持的架构：$deb_arch" >&2; exit 2 ;;
esac

repo="$(cd "$(dirname "$0")/../.." && pwd)"
repo="$(realpath "$repo")"
bin="$(realpath "$bin")"

pkg_name="dev-toolbox"
bin_name="dev-toolbox"
deps_line="git"
if [ "$variant" = gui ]; then
  # GUI 分支（2026-12-12 按 Avalonia 客户端重写）：bin 参数=publish 输出目录
  # （dotnet publish -r linux-x64 --self-contained 的产物）。自包含打包，
  # 系统依赖仅 X11/字体层；CLI 同时安装（同目录 dev-toolbox）。
  pkg_name="dev-toolbox-gui"
  bin_name="dev-toolbox-gui"
  deps_line="git, libx11-6, libfontconfig1, libegl1, libgles2"
fi

stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT

if [ "$variant" = gui ]; then
  # 整目录安装到 /opt/dev-toolbox（自包含），CLI 二进制同时就位
  install -d -m 0755 "$stage/opt/dev-toolbox"
  cp -r "$(realpath "$bin")/." "$stage/opt/dev-toolbox/"
  chmod +x "$stage/opt/dev-toolbox/DevToolbox.App" "$stage/opt/dev-toolbox/dev-toolbox" 2>/dev/null || true
  install -d -m 0755 "$stage/usr/bin"
  printf '#!/bin/sh\nexec /opt/dev-toolbox/DevToolbox.App "$@"\n' > "$stage/usr/bin/dev-toolbox-gui"
  chmod 0755 "$stage/usr/bin/dev-toolbox-gui"
  ln -sf /opt/dev-toolbox/dev-toolbox "$stage/usr/bin/dev-toolbox"
else
  install -D -m 0755 "$bin" "$stage/usr/bin/$bin_name"
fi
install -D -m 0644 "$repo/LICENSE" "$stage/usr/share/licenses/$pkg_name/LICENSE"
install -D -m 0644 "$repo/NOTICE" "$stage/usr/share/licenses/$pkg_name/NOTICE"
install -D -m 0644 "$repo/README.md" "$stage/usr/share/doc/$pkg_name/README.md"

# ── deb（Debian/Ubuntu）──
mkdir -p "$stage/DEBIAN"
cat > "$stage/DEBIAN/control" <<CTRL
Package: $pkg_name
Version: $version
Section: utils
Priority: optional
Architecture: $deb_arch
Depends: $deps_line
Maintainer: Xinyi Zhang <42613048+xyztony999@users.noreply.github.com>
Description: 多技术栈项目的开发环境与 Git 身份管理工具箱
 项目发现、运行时登记与下载安装、Git 身份/目录绑定/仓库审计。
CTRL
dpkg-deb --build --root-owner-group "$stage" "${pkg_name}_${version}_${deb_arch}.deb"
echo "built ${pkg_name}_${version}_${deb_arch}.deb"

# ── rpm（Fedora/RHEL/openSUSE）——仅 CLI ──
if [ "$variant" != gui ]; then
  rpm_stage="$stage-rpm"
  rm -rf "$rpm_stage"
  mkdir -p "$rpm_stage/SPECS" "$rpm_stage/BUILD" "$rpm_stage/RPMS" "$rpm_stage/SOURCES"
  cat > "$rpm_stage/SPECS/dev-toolbox.spec" <<SPEC
Name:           dev-toolbox
Version:        $version
Release:        1
Summary:        多技术栈项目的开发环境与 Git 身份管理工具箱（CLI）
License:        MIT
URL:            https://github.com/xyztony999/dev-toolbox
Requires:       git
AutoReqProv:    no

%description
项目发现、运行时登记与下载安装、Git 身份/目录绑定/仓库审计。

%install
rm -rf "%{buildroot}"
install -D -m 0755 "%{_pkgbin}" "%{buildroot}/usr/bin/dev-toolbox"
install -D -m 0644 "%{_pkgrepo}/LICENSE" "%{buildroot}/usr/share/licenses/dev-toolbox/LICENSE"
install -D -m 0644 "%{_pkgrepo}/NOTICE" "%{buildroot}/usr/share/licenses/dev-toolbox/NOTICE"
install -D -m 0644 "%{_pkgrepo}/README.md" "%{buildroot}/usr/share/doc/dev-toolbox/README.md"

%files
/usr/bin/dev-toolbox
/usr/share/licenses/dev-toolbox/LICENSE
/usr/share/licenses/dev-toolbox/NOTICE
/usr/share/doc/dev-toolbox/README.md
SPEC
  rpmbuild -bb --define "_topdir $rpm_stage" --define "_rpmdir $(pwd)" \
    --define "_builddir $rpm_stage/BUILD" --define "_pkgbin $bin" --define "_pkgrepo $repo" \
    --target "$rpm_arch" \
    "$rpm_stage/SPECS/dev-toolbox.spec"
  find "$(pwd)" -name "dev-toolbox-*.${rpm_arch}.rpm" -exec mv {} . \;
  echo "built dev-toolbox-$version-1.${rpm_arch}.rpm"
fi
