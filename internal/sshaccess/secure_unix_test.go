//go:build !windows

package sshaccess

import (
	"fmt"
	"os"
)

// permissionsAreCurrentUser 断言 path 的权限位只留给属主（测试专用）。
func permissionsAreCurrentUser(path string) error {
	info, err := os.Stat(path)
	if err != nil {
		return err
	}
	if info.Mode().Perm()&0o077 != 0 {
		return fmt.Errorf("permissions %o are not limited to the current user", info.Mode().Perm())
	}
	return nil
}
