package main

import (
	"context"
	"encoding/json"
	"io"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"dev-toolbox/internal/updatecheck"
)

// `dev-toolbox update` CLI 测试（契约 §5.1：stdout 纯 JSON + 退出码
// 0/2/5）。出站经 checker 注入指向本地服务器，设置文件重定向到临时
// 目录——不访问真实网络、不写真实用户配置（GC-05 / 产品纪律 9）。

func isolateUpdateSettings(t *testing.T) {
	t.Helper()
	t.Setenv("DEVTOOLBOX_SETTINGS", filepath.Join(t.TempDir(), "settings.json"))
}

func updateTestChecker(t *testing.T, status int, body string) *updatecheck.Checker {
	t.Helper()
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Content-Type", "application/json")
		w.WriteHeader(status)
		_, _ = io.WriteString(w, body)
	}))
	t.Cleanup(srv.Close)
	return updatecheck.NewChecker(updatecheck.WithBaseURL(srv.URL))
}

const cliReleaseBody = `{"tag_name":"v9.9.9","html_url":"https://github.com/xyztony999/dev-toolbox/releases/tag/v9.9.9","published_at":"2026-12-24T08:00:00Z","prerelease":false,"draft":false}`

// 用法错误：有多余参数 → 退出码 2，且不产生任何出站请求。
func TestUpdateUsageExit2(t *testing.T) {
	isolateUpdateSettings(t)
	checker := updateTestChecker(t, http.StatusOK, cliReleaseBody)
	for _, args := range [][]string{{"extra"}, {"--json"}, {"now"}} {
		if code := runUpdateWith(context.Background(), args, checker); code != 2 {
			t.Fatalf("args %v: exit = %d, want 2", args, code)
		}
	}
	// 顶层命令表已接线：`dev-toolbox update <多余参数>` 同样是用法错误。
	if code := run(context.Background(), []string{"update", "bogus"}); code != 2 {
		t.Fatalf("run(update bogus) = %d, want 2", code)
	}
}

// 退出码 0：检查完成（updateAvailable）；stdout 是纯 JSON、字段齐全
// （null 键不省略），无诊断文本混入。
func TestUpdateExitZeroAndStdoutShape(t *testing.T) {
	isolateUpdateSettings(t)
	checker := updateTestChecker(t, http.StatusOK, cliReleaseBody)
	var code int
	stdout := captureStdout(t, func() {
		code = runUpdateWith(context.Background(), nil, checker)
	})
	if code != 0 {
		t.Fatalf("exit = %d, want 0", code)
	}
	trimmed := strings.TrimSpace(stdout)
	if !json.Valid([]byte(trimmed)) {
		t.Fatalf("stdout is not pure JSON: %q", stdout)
	}
	var view map[string]any
	if err := json.Unmarshal([]byte(trimmed), &view); err != nil {
		t.Fatal(err)
	}
	if view["status"] != "updateAvailable" || view["latestVersion"] != "9.9.9" {
		t.Fatalf("unexpected result: %+v", view)
	}
	for _, key := range []string{"status", "currentVersion", "latestVersion", "releaseUrl", "publishedAt", "checkedAt", "fromCache", "message"} {
		if _, ok := view[key]; !ok {
			t.Fatalf("stdout JSON missing key %s: %s", key, trimmed)
		}
	}
	if !strings.Contains(trimmed, `"message": null`) {
		t.Fatalf("nullable fields must print as null, not be omitted: %s", trimmed)
	}
}

// 退出码 5：检查失败（failed）——stdout JSON 仍是唯一结果载体（含
// result.message），stderr 重复诊断；unknown/upToDate 归 0 不归 5。
func TestUpdateExitCodesFailedAndConclusions(t *testing.T) {
	isolateUpdateSettings(t)
	failed := updateTestChecker(t, http.StatusForbidden, `{"message":"API rate limit exceeded"}`)
	var code int
	var stdout, stderr string
	stderr = captureStderr(t, func() {
		stdout = captureStdout(t, func() {
			code = runUpdateWith(context.Background(), nil, failed)
		})
	})
	if code != 5 {
		t.Fatalf("exit = %d, want 5", code)
	}
	var view map[string]any
	if err := json.Unmarshal([]byte(strings.TrimSpace(stdout)), &view); err != nil {
		t.Fatalf("stdout not pure JSON: %q", stdout)
	}
	if view["status"] != "failed" || view["message"] != updatecheck.MsgRateLimited {
		t.Fatalf("unexpected result: %+v", view)
	}
	if !strings.Contains(stderr, updatecheck.MsgRateLimited) {
		t.Fatalf("stderr diagnostics missing: %q", stderr)
	}
	// unknown（404）与 upToDate 属「检查完成」→ 退出码 0。
	notFound := updateTestChecker(t, http.StatusNotFound, `{"message":"Not Found"}`)
	stdout = captureStdout(t, func() {
		code = runUpdateWith(context.Background(), nil, notFound)
	})
	if code != 0 {
		t.Fatalf("unknown exit = %d, want 0", code)
	}
	if err := json.Unmarshal([]byte(strings.TrimSpace(stdout)), &view); err != nil {
		t.Fatalf("stdout not pure JSON: %q", stdout)
	}
	if view["status"] != "unknown" {
		t.Fatalf("unexpected result: %+v", view)
	}
	upToDate := updateTestChecker(t, http.StatusOK, `{"tag_name":"v0.2.1","html_url":"https://github.com/xyztony999/dev-toolbox/releases/tag/v0.2.1","published_at":"2026-01-01T00:00:00Z","prerelease":false,"draft":false}`)
	stdout = captureStdout(t, func() {
		code = runUpdateWith(context.Background(), nil, upToDate)
	})
	if code != 0 {
		t.Fatalf("upToDate exit = %d, want 0", code)
	}
	if err := json.Unmarshal([]byte(strings.TrimSpace(stdout)), &view); err != nil {
		t.Fatalf("stdout not pure JSON: %q", stdout)
	}
	if view["status"] != "upToDate" {
		t.Fatalf("unexpected result: %+v", view)
	}
}

// captureStderr 与 captureStdout 同法（ssh_cli_test.go 提供 stdout 版）。
func captureStderr(t *testing.T, fn func()) string {
	t.Helper()
	read, write, err := os.Pipe()
	if err != nil {
		t.Fatal(err)
	}
	old := os.Stderr
	os.Stderr = write
	defer func() { os.Stderr = old }()
	fn()
	_ = write.Close()
	body, err := io.ReadAll(read)
	if err != nil {
		t.Fatal(err)
	}
	return string(body)
}
