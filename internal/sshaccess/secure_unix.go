//go:build !windows

package sshaccess

import (
	"fmt"
	"os"
)

func restrictPath(path string, mode os.FileMode) error {
	return os.Chmod(path, mode)
}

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
