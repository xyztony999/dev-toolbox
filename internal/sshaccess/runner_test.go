package sshaccess

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestSSHCommandOmitsPassword(t *testing.T) {
	const password = "super-secret-password"
	dir := t.TempDir()
	secret := filepath.Join(dir, "secret")
	if err := os.WriteFile(secret, []byte(password), 0o600); err != nil {
		t.Fatal(err)
	}
	req := RunRequest{
		Op:             OpExec,
		Address:        "203.0.113.10",
		Port:           22,
		LoginUser:      "dev",
		KeyPath:        filepath.Join(dir, "keys", "abc"),
		SecretPath:     secret,
		Command:        "uname",
		WorkDir:        dir,
		KnownHostsPath: filepath.Join(dir, "known_hosts"),
	}
	args, extra, err := sshCommand(req, "dev-toolbox")
	if err != nil {
		t.Fatal(err)
	}
	blob := strings.Join(append(args, extra...), "\n")
	if strings.Contains(blob, password) {
		t.Fatal("password entered the ssh invocation")
	}
	if strings.Contains(blob, ".ssh") {
		t.Fatal("invocation touches a user ssh directory")
	}
	joined := strings.Join(args, " ")
	if strings.Contains(joined, "sh -c") || strings.Contains(joined, "cmd.exe") {
		t.Fatal("ssh command is wrapped in a shell")
	}
	foundAskpass := false
	for _, env := range extra {
		if strings.HasPrefix(env, "SSH_ASKPASS=") {
			foundAskpass = true
		}
		if strings.Contains(env, password) {
			t.Fatal("password entered the environment")
		}
	}
	if !foundAskpass {
		t.Fatal("password auth did not configure SSH_ASKPASS")
	}
}
