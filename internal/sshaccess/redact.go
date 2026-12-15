package sshaccess

import (
	"sort"
	"strings"
)

// redact 从将要返回或落盘的文本里去掉已知的地址、口令和私钥。
// 调用方传入的命令原文不经过这里：事件契约要求保留命令。
func redact(text string, secrets []string) string {
	ordered := append([]string{}, secrets...)
	sort.Slice(ordered, func(i, j int) bool { return len(ordered[i]) > len(ordered[j]) })
	for _, secret := range ordered {
		if secret == "" {
			continue
		}
		text = strings.ReplaceAll(text, secret, "•")
	}
	return strings.ReplaceAll(text, "\x00", "")
}
