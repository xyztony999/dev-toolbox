package sshaccess

import (
	"strings"
	"testing"
)

func TestParsePrivateKeyAcceptsTextBoxNewlinesAndBOM(t *testing.T) {
	pemBytes, _, err := generatePrivateKey(AlgoED25519)
	if err != nil {
		t.Fatal(err)
	}
	// WinUI 文本框把换行收成单独的 \r，文件开头还可能有 BOM。
	boxed := "\uFEFF" + strings.ReplaceAll(string(pemBytes), "\n", "\r")
	if _, _, _, err := parsePrivateKey(boxed); err != nil {
		t.Fatal(err)
	}
}

func TestParsePrivateKeyRejectsPublicFile(t *testing.T) {
	_, _, _, err := parsePrivateKey("ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIExample comment\n")
	if codeOf(err) != CodeKeyPublicFile {
		t.Fatalf("code=%s err=%v", codeOf(err), err)
	}
}
