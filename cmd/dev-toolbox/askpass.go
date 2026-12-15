package main

import (
	"os"
)

// maybeAskpass 供系统 ssh 的 SSH_ASKPASS 调用。口令从封存文件读出，
// 不出现在 argv，也不写日志。
func maybeAskpass() {
	if os.Getenv("DEVTOOLBOX_SSH_ASKPASS") != "1" {
		return
	}
	path := os.Getenv("DEVTOOLBOX_SSH_ASKPASS_FILE")
	if path == "" {
		os.Exit(1)
	}
	body, err := os.ReadFile(path)
	if err != nil {
		os.Exit(1)
	}
	if len(body) == 0 || body[len(body)-1] != '\n' {
		body = append(body, '\n')
	}
	if _, err := os.Stdout.Write(body); err != nil {
		os.Exit(1)
	}
	os.Exit(0)
}
