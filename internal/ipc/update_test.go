package ipc

import (
	"encoding/json"
	"io"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"sync/atomic"
	"testing"
	"time"
)

// app.checkUpdate / settings.setUpdateCheck 沙箱测试（契约 §4.4.2b）：
// 出站经 Options.UpdateBaseURL 注入本地服务器，不访问真实网络。

const updateReleaseBody = `{"tag_name":"v9.9.9","html_url":"https://github.com/xyztony999/dev-toolbox/releases/tag/v9.9.9","published_at":"2026-12-24T08:00:00Z","prerelease":false,"draft":false}`

// newReleaseServer 起一个固定响应的本地发布源；返回服务器与请求计数。
func newReleaseServer(t *testing.T, status int, body string) (*httptest.Server, *atomic.Int64) {
	t.Helper()
	var requests atomic.Int64
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		requests.Add(1)
		w.Header().Set("Content-Type", "application/json")
		w.WriteHeader(status)
		_, _ = io.WriteString(w, body)
	}))
	t.Cleanup(srv.Close)
	return srv, &requests
}

func TestAppCheckUpdateInvalidTrigger(t *testing.T) {
	srv, requests := newReleaseServer(t, http.StatusOK, updateReleaseBody)
	svc, _ := newTestService(t, func(o *Options) { o.UpdateBaseURL = srv.URL })
	conn := newTestConn(svc)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	for _, params := range []string{`{"trigger":"bogus"}`, `{}`, `{"trigger":""}`} {
		_, err := call(t, svc, conn, "app.checkUpdate", params)
		rpcErr := errData(t, err)
		if rpcErr.Code != codeInvalidParams || rpcErr.Data.Code != codeInvalidRequest {
			t.Fatalf("params %s: expected -32602/INVALID_REQUEST, got %+v", params, rpcErr)
		}
	}
	if requests.Load() != 0 {
		t.Fatal("invalid trigger must not trigger outbound request")
	}
}

func TestAppCheckUpdateManualSandbox(t *testing.T) {
	srv, requests := newReleaseServer(t, http.StatusOK, updateReleaseBody)
	svc, dirRef := newTestService(t, func(o *Options) { o.UpdateBaseURL = srv.URL })
	conn := newTestConn(svc)
	svc.hub.attach(conn)
	defer svc.hub.detach(conn)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	// 订阅 settings 事件：状态写入不得惊动设置订阅方（不发布 event.settings）。
	if _, err := call(t, svc, conn, "channel.subscribe", `{"eventType":"settings"}`); err != nil {
		t.Fatal(err)
	}
	raw, err := call(t, svc, conn, "app.checkUpdate", `{"trigger":"manual"}`)
	if err != nil {
		t.Fatalf("app.checkUpdate: %v", err)
	}
	view := raw.(map[string]any)
	if view["status"] != "updateAvailable" || view["latestVersion"] != "9.9.9" {
		t.Fatalf("unexpected result: %+v", view)
	}
	if view["currentVersion"] != ServiceVersion || view["fromCache"] != false {
		t.Fatalf("unexpected identity fields: %+v", view)
	}
	if msg, ok := view["message"]; !ok || msg != nil {
		t.Fatalf("message key must exist and be null on updateAvailable: %+v", view)
	}
	for _, key := range []string{"status", "currentVersion", "latestVersion", "releaseUrl", "publishedAt", "checkedAt", "fromCache", "message"} {
		if _, ok := view[key]; !ok {
			t.Fatalf("result missing key %s (null must not be omitted): %+v", key, view)
		}
	}
	if requests.Load() != 1 {
		t.Fatalf("outbound requests = %d, want 1", requests.Load())
	}
	// 状态落 settings.json 的 updateCheck 区块，revision 不动、无事件。
	settingsPath := filepath.Join(*dirRef, "settings.json")
	rawFile, err := os.ReadFile(settingsPath)
	if err != nil {
		t.Fatal(err)
	}
	var stored map[string]any
	if err := json.Unmarshal(rawFile, &stored); err != nil {
		t.Fatal(err)
	}
	if stored["revision"] != float64(1) {
		t.Fatalf("checkUpdate must not bump revision, got %v", stored["revision"])
	}
	block, _ := stored["updateCheck"].(map[string]any)
	if block == nil {
		t.Fatalf("updateCheck block missing: %s", rawFile)
	}
	rawGet, err := call(t, svc, conn, "settings.get", `{}`)
	if err != nil {
		t.Fatal(err)
	}
	settingsView := rawGet.(map[string]any)
	if viewRevision(settingsView) != 1 {
		t.Fatalf("settings revision drifted: %+v", settingsView)
	}
	if settingsView["autoCheckUpdates"] != true {
		t.Fatalf("settings view must expose autoCheckUpdates (default on): %+v", settingsView)
	}
	deadline := time.Now().Add(500 * time.Millisecond)
	for len(pendingEvents(conn)) != 0 && time.Now().Before(deadline) {
		time.Sleep(10 * time.Millisecond)
	}
	if events := pendingEvents(conn); len(events) != 0 {
		t.Fatalf("checkUpdate must not publish settings events, got %d", len(events))
	}
}

func TestSettingsSetUpdateCheckSandbox(t *testing.T) {
	srv, requests := newReleaseServer(t, http.StatusOK, updateReleaseBody)
	svc, _ := newTestService(t, func(o *Options) { o.UpdateBaseURL = srv.URL })
	conn := newTestConn(svc)
	svc.hub.attach(conn)
	defer svc.hub.detach(conn)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	if _, err := call(t, svc, conn, "channel.subscribe", `{"eventType":"settings"}`); err != nil {
		t.Fatal(err)
	}
	// enabled 缺参 → -32602（契约 params 标必填）。
	_, err := call(t, svc, conn, "settings.setUpdateCheck", `{"expectedRevision":1}`)
	rpcErr := errData(t, err)
	if rpcErr.Code != codeInvalidParams || rpcErr.Data.Code != codeInvalidRequest {
		t.Fatalf("missing enabled: expected -32602/INVALID_REQUEST, got %+v", rpcErr)
	}
	// 成功关闭：revision+1、视图含 autoCheckUpdates=false、发布 event.settings。
	raw, err := call(t, svc, conn, "settings.setUpdateCheck", `{"enabled":false,"expectedRevision":1}`)
	if err != nil {
		t.Fatalf("setUpdateCheck: %v", err)
	}
	view := raw.(map[string]any)
	if viewRevision(view) != 2 || view["autoCheckUpdates"] != false {
		t.Fatalf("unexpected view: %+v", view)
	}
	deadline := time.Now().Add(2 * time.Second)
	for len(pendingEvents(conn)) == 0 && time.Now().Before(deadline) {
		time.Sleep(10 * time.Millisecond)
	}
	events := pendingEvents(conn)
	if len(events) != 1 || events[0].notify.Method != NotifySettings {
		t.Fatalf("expected exactly one event.settings, got %+v", events)
	}
	var payload map[string]any
	if err := json.Unmarshal(events[0].notify.Params, &payload); err != nil {
		t.Fatal(err)
	}
	if payload["revision"] != float64(2) {
		t.Fatalf("event payload revision = %v, want 2", payload["revision"])
	}
	// 乐观锁：旧 revision 被拒（CLIENT_SETTINGS_REVISION_CONFLICT）。
	_, err = call(t, svc, conn, "settings.setUpdateCheck", `{"enabled":true,"expectedRevision":1}`)
	rpcErr = errData(t, err)
	if rpcErr.Code != codeBusinessError || rpcErr.Data.Code != "CLIENT_SETTINGS_REVISION_CONFLICT" {
		t.Fatalf("expected revision conflict, got %+v", rpcErr)
	}
	// expectedRevision=0 跳过乐观锁（沿 settings 写方法家族语义）。
	if _, err := call(t, svc, conn, "settings.setUpdateCheck", `{"enabled":true}`); err != nil {
		t.Fatalf("0-skip optimistic lock: %v", err)
	}
	if requests.Load() != 0 {
		t.Fatal("setUpdateCheck must not trigger outbound requests")
	}
}
