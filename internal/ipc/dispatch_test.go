package ipc

import (
	"encoding/json"
	"reflect"
	"runtime"
	"strings"
	"testing"
)

// hello 是握手辅助：返回 (结果, 是否已注册)。
func doHello(t *testing.T, svc *Service, conn *Conn, kind, version string) (*HelloResult, error) {
	t.Helper()
	raw, err := call(t, svc, conn, "service.hello", `{"clientKind":"`+kind+`","clientVersion":"`+version+`"}`)
	if err != nil {
		return nil, err
	}
	data, _ := json.Marshal(raw)
	var result HelloResult
	if err := json.Unmarshal(data, &result); err != nil {
		t.Fatalf("hello result decode: %v", err)
	}
	return &result, nil
}

func TestHelloRequiredBeforeBusinessMethods(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	_, err := call(t, svc, conn, "settings.get", `{}`)
	rpcErr := errData(t, err)
	if rpcErr.Code != codeBusinessError || rpcErr.Data.Code != codeHelloRequired {
		t.Fatalf("expected HELLO_REQUIRED, got %+v", rpcErr)
	}
}

func TestHelloHappyPathRepeatAndRefs(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	first, err := doHello(t, svc, conn, "client", ServiceVersion)
	if err != nil {
		t.Fatalf("hello: %v", err)
	}
	if first.Compat != "compatible" || first.FrameProtocol != FrameProtocol || first.Instance.PID <= 0 {
		t.Fatalf("unexpected hello result: %+v", first)
	}
	// INV-2：握手建立 ChannelConnection，引用计数 +1。
	if svc.lifecycle.refsCount() != 1 {
		t.Fatalf("refs after hello = %d, want 1", svc.lifecycle.refsCount())
	}
	// 连接内仅一次：重复调用返回同结果，不重建状态（§4.4.2）。
	second, err := doHello(t, svc, conn, "client", ServiceVersion)
	if err != nil {
		t.Fatalf("repeat hello: %v", err)
	}
	if !reflect.DeepEqual(first, second) {
		t.Fatalf("repeat hello must return same result: %+v vs %+v", first, second)
	}
	if svc.lifecycle.refsCount() != 1 {
		t.Fatalf("repeat hello must not rebuild state, refs = %d", svc.lifecycle.refsCount())
	}
}

func TestHelloVersionMismatch(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	_, err := doHello(t, svc, conn, "client", "9.9.9")
	rpcErr := errData(t, err)
	if rpcErr.Code != codeBusinessError || rpcErr.Data.Code != codeVersionMismatch {
		t.Fatalf("expected VERSION_MISMATCH, got %+v", rpcErr)
	}
	if svc.lifecycle.refsCount() != 0 {
		t.Fatalf("failed hello must not count refs, got %d", svc.lifecycle.refsCount())
	}
}

func TestHelloInvalidParams(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	if _, err := doHello(t, svc, conn, "robot", ServiceVersion); err == nil {
		t.Fatal("invalid clientKind must be rejected")
	} else if e := errData(t, err); e.Code != codeInvalidParams {
		t.Fatalf("expected -32602, got %+v", e)
	}
	if _, err := doHello(t, svc, conn, "client", ""); err == nil {
		t.Fatal("empty clientVersion must be rejected")
	}
}

func TestUnknownAndRetiredMethods(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	for _, method := range []string{
		"bogus.method",
		// 退役项（§4.4.4）：未知方法按 -32601 语义回 OPERATION_NOT_ALLOWED。
		"app.pickFolder",
		"runtime.install.events",
		"__devToolboxInvoke",
		"__devToolboxWindow",
	} {
		_, err := call(t, svc, conn, method, `{}`)
		rpcErr := errData(t, err)
		if rpcErr.Code != codeMethodNotFound || rpcErr.Data.Code != codeOperationNotAllowed {
			t.Fatalf("method %s: expected -32601/OPERATION_NOT_ALLOWED, got %+v", method, rpcErr)
		}
	}
}

func TestDecodeParamsInvalid(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	_, err := call(t, svc, conn, "settings.setTheme", `"not-an-object"`)
	rpcErr := errData(t, err)
	if rpcErr.Code != codeInvalidParams || rpcErr.Data.Code != codeInvalidRequest {
		t.Fatalf("expected -32602/INVALID_REQUEST, got %+v", rpcErr)
	}
}

// 沙箱回归：设置域读写闭环（真实写落在隔离 settings.json）。
func TestSettingsSandboxRoundTrip(t *testing.T) {
	svc, dir := newTestService(t, nil)
	conn := newTestConn(svc)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	raw, err := call(t, svc, conn, "settings.get", `{}`)
	if err != nil {
		t.Fatalf("settings.get: %v", err)
	}
	view := raw.(map[string]any)
	if viewRevision(view) != 1 || view["theme"].(string) != "system" {
		t.Fatalf("unexpected default view: %+v", view)
	}
	if _, ok := view["sourceProjects"].([]any); !ok {
		t.Fatalf("sourceProjects must be an array: %+v", view)
	}
	raw, err = call(t, svc, conn, "settings.setTheme", `{"mode":"dark","accent":"","expectedRevision":1}`)
	if err != nil {
		t.Fatalf("settings.setTheme: %v", err)
	}
	if viewRevision(raw.(map[string]any)) != 2 {
		t.Fatalf("revision must advance to 2: %+v", raw)
	}
	// 乐观锁冲突：旧 revision 被拒。
	_, err = call(t, svc, conn, "settings.setTheme", `{"mode":"light","accent":"","expectedRevision":1}`)
	rpcErr := errData(t, err)
	if rpcErr.Code != codeBusinessError || rpcErr.Data.Code != "CLIENT_SETTINGS_REVISION_CONFLICT" {
		t.Fatalf("expected revision conflict, got %+v", rpcErr)
	}
	_ = dir
}

func TestImportSnapshotRequiresConfirm(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	_, err := call(t, svc, conn, "settings.importSnapshot", `{"payload":"{}","expectedRevision":1}`)
	rpcErr := errData(t, err)
	if rpcErr.Code != codeBusinessError || rpcErr.Data.Code != codeConfirmationRequired {
		t.Fatalf("expected CONFIRMATION_REQUIRED, got %+v", rpcErr)
	}
}

func TestInstallTaskNotFoundStableCode(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	for _, method := range []string{"runtime.install.cancel", "runtime.install.status"} {
		_, err := call(t, svc, conn, method, `{"taskId":"install-task-404"}`)
		rpcErr := errData(t, err)
		if rpcErr.Code != codeBusinessError || rpcErr.Data.Code != "RUNTIME_TASK_NOT_FOUND" {
			t.Fatalf("%s: expected RUNTIME_TASK_NOT_FOUND, got %+v", method, rpcErr)
		}
	}
}

func TestAppInfoSandbox(t *testing.T) {
	svc, dirRef := newTestService(t, nil)
	dir := *dirRef
	conn := newTestConn(svc)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	raw, err := call(t, svc, conn, "app.info", `{}`)
	if err != nil {
		t.Fatalf("app.info: %v", err)
	}
	info := raw.(map[string]any)
	configDir, _ := info["configDir"].(string)
	if info["version"] != ServiceVersion || info["os"] != runtime.GOOS || configDir == "" {
		t.Fatalf("unexpected app.info: %+v", info)
	}
	if !strings.HasPrefix(strings.ToLower(configDir), strings.ToLower(dir)) {
		t.Fatalf("configDir must live in the sandbox dir: %+v (sandbox %s)", configDir, dir)
	}
}

// git 域沙箱读路径：隔离 APPDATA 下空仓聚合。
func TestGitBootstrapSandbox(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	raw, err := call(t, svc, conn, "git.bootstrap", `{}`)
	if err != nil {
		t.Fatalf("git.bootstrap: %v", err)
	}
	view := raw.(map[string]any)
	if len(view["profiles"].([]any)) != 0 || len(view["credentials"].([]any)) != 0 {
		t.Fatalf("sandbox store must be empty: %+v", view)
	}
	if view["settings"] == nil {
		t.Fatalf("settings missing: %+v", view)
	}
}
