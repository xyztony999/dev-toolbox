//go:build windows

package sshaccess

import (
	"fmt"
	"os"
	"strings"

	"golang.org/x/sys/windows"
)

// permissionDiagnostics 在「权限仅当前用户」断言失败时给出判定依据：临时目录所在卷、
// 当前用户 SID、相关路径的 DACL，以及一次独立探针（新建文件 → restrictPath → 读回）。
// 只供测试输出，不参与产品逻辑。
func permissionDiagnostics(root string, paths ...string) string {
	var b strings.Builder
	fmt.Fprintf(&b, "\n  temp dir: %s [%s]", os.TempDir(), volumeFileSystem(os.TempDir()))
	sid, err := currentUserSID()
	fmt.Fprintf(&b, "\n  current user: %s (err=%v)", sid, err)
	for _, p := range paths {
		fmt.Fprintf(&b, "\n  dacl %s: %s", p, daclOf(p))
	}
	probe, err := os.CreateTemp(root, "permission-probe-*")
	if err != nil {
		fmt.Fprintf(&b, "\n  probe: create failed: %v", err)
		return b.String()
	}
	name := probe.Name()
	_, _ = probe.WriteString("x")
	_ = probe.Close()
	defer os.Remove(name)
	fmt.Fprintf(&b, "\n  probe %s\n    before: %s", name, daclOf(name))
	fmt.Fprintf(&b, "\n    restrictPath err: %v", restrictPath(name, 0o600))
	fmt.Fprintf(&b, "\n    after:  %s", daclOf(name))
	return b.String()
}

// volumeFileSystem 返回 path 所在卷的盘符根与文件系统名（诊断用）。
func volumeFileSystem(path string) string {
	fileName, err := windows.UTF16PtrFromString(path)
	if err != nil {
		return "?"
	}
	volume := make([]uint16, windows.MAX_PATH)
	if err := windows.GetVolumePathName(fileName, &volume[0], uint32(len(volume))); err != nil {
		return "?"
	}
	fsName := make([]uint16, windows.MAX_PATH)
	err = windows.GetVolumeInformation(&volume[0], nil, 0, nil, nil, nil, &fsName[0], uint32(len(fsName)))
	if err != nil {
		return windows.UTF16ToString(volume) + " fs=?"
	}
	return windows.UTF16ToString(volume) + " fs=" + windows.UTF16ToString(fsName)
}

// daclOf 返回 path 的 DACL（SDDL），读不到时给出错误文本（诊断用）。
func daclOf(path string) string {
	sd, err := windows.GetNamedSecurityInfo(path, windows.SE_FILE_OBJECT, windows.DACL_SECURITY_INFORMATION)
	if err != nil {
		return "ERR " + err.Error()
	}
	return sd.String()
}
