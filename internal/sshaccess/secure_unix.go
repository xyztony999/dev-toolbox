//go:build !windows

package sshaccess

import (
	"os"
)

func restrictPath(path string, mode os.FileMode) error {
	return os.Chmod(path, mode)
}
