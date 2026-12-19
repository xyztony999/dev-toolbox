//go:build !windows

package sshaccess

import (
	"fmt"
	"os"
	"strings"
)

// permissionDiagnostics 在「权限仅当前用户」断言失败时给出各路径的权限位（诊断用）。
func permissionDiagnostics(root string, paths ...string) string {
	var b strings.Builder
	for _, p := range paths {
		info, err := os.Stat(p)
		if err != nil {
			fmt.Fprintf(&b, "\n  %s: %v", p, err)
			continue
		}
		fmt.Fprintf(&b, "\n  %s: mode %o", p, info.Mode().Perm())
	}
	return b.String()
}
