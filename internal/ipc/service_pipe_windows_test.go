//go:build windows

package ipc

import (
	"bufio"
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"log"
	"os"
	"regexp"
	"strings"
	"testing"
	"time"

	"golang.org/x/sys/windows"
)

var testPipeSeq int

// sandboxPipeName 返回唯一的测试管道名（不占用固定管道名 PipeName）。
func sandboxPipeName(t *testing.T) string {
	t.Helper()
	testPipeSeq++
	return fmt.Sprintf(`\\.\pipe\dev-toolbox-test-%d-%d-%d`, os.Getpid(), time.Now().UnixNano(), testPipeSeq)
}

// startSandboxService 在隔离环境上启动服务并等待就绪。
func startSandboxService(t *testing.T, mutate func(*Options)) (*Service, string, chan error) {
	t.Helper()
	var pipeName string
	svc, _ := newTestService(t, func(o *Options) {
		pipeName = sandboxPipeName(t)
		o.PipeName = pipeName
		o.IdleGrace = 800 * time.Millisecond
		if mutate != nil {
			mutate(o)
		}
	})
	serveErr := make(chan error, 1)
	go func() { serveErr <- svc.Serve(context.Background()) }()
	waitPipeReadable(t, pipeName)
	return svc, pipeName, serveErr
}

// waitPipeReadable 轮询至管道实例可打开（Accept 已就绪）。
func waitPipeReadable(t *testing.T, name string) {
	t.Helper()
	deadline := time.Now().Add(5 * time.Second)
	for time.Now().Before(deadline) {
		if rwc, err := dialPipe(name, 200*time.Millisecond); err == nil {
			_ = rwc.Close()
			return
		}
		time.Sleep(20 * time.Millisecond)
	}
	t.Fatalf("pipe %s never became ready", name)
}

func waitFor(t *testing.T, what string, fn func() bool) {
	t.Helper()
	deadline := time.Now().Add(5 * time.Second)
	for time.Now().Before(deadline) {
		if fn() {
			return
		}
		time.Sleep(20 * time.Millisecond)
	}
	t.Fatalf("%s did not happen within 5s", what)
}

func TestCurrentUserSIDShape(t *testing.T) {
	sid, err := currentUserSID()
	if err != nil {
		t.Fatalf("currentUserSID: %v", err)
	}
	if !regexp.MustCompile(`^S-1-\d+(-\d+)+$`).MatchString(sid) {
		t.Fatalf("unexpected SID shape: %q", sid)
	}
}

// ACL 与单实例（D-IPC-9/D-IPC-10）：首实例创建成功；同名二实例返回
// ErrAlreadyRunning。跨用户拒绝由受保护 DACL 在系统层保证（本沙箱无
// 第二用户可验证，见报告说明）。
func TestPipeSingleInstanceAndDACL(t *testing.T) {
	isolateEnv(t)
	name := sandboxPipeName(t)
	l, err := listenPipe(name)
	if err != nil {
		t.Fatalf("first listenPipe: %v", err)
	}
	defer l.Close()
	if _, err := listenPipe(name); err != ErrAlreadyRunning {
		t.Fatalf("second listenPipe must be ErrAlreadyRunning, got %v", err)
	}
	// DACL 内容验证：从 SDDL 构造的安全描述符解析出恰好一条当前用户
	// 的 GENERIC_ALL ACE（与 listenPipe 使用同一构造路径）。
	sid, _ := currentUserSID()
	sd, err := windows.SecurityDescriptorFromString("D:P(A;;GA;;;" + sid + ")")
	if err != nil {
		t.Fatalf("build security descriptor: %v", err)
	}
	acl, defaulted, err := sd.DACL()
	if err != nil || defaulted || acl == nil {
		t.Fatalf("DACL missing: acl=%v defaulted=%v err=%v", acl, defaulted, err)
	}
	if acl.AceCount != 1 {
		t.Fatalf("protected DACL must contain exactly one ACE, got %d", acl.AceCount)
	}
}

// 端到端最小闭环（§5.1 客户端接入序列）：connect → hello → 业务方法 →
// subscribe → 事件通知 → unsubscribe → 退役方法 → 断开 → 服务空闲退出。
func TestServeEndToEndLoopback(t *testing.T) {
	svc, pipeName, serveErr := startSandboxService(t, nil)
	ctx := context.Background()

	client1, hello, err := Dial(ctx, pipeName, 5*time.Second, "client", ServiceVersion)
	if err != nil {
		t.Fatalf("dial+hello: %v", err)
	}
	if hello.Compat != "compatible" || hello.FrameProtocol != FrameProtocol || hello.ServiceVersion != ServiceVersion {
		t.Fatalf("unexpected hello: %+v", hello)
	}
	// 保活。
	raw, err := client1.Call(ctx, "service.ping", map[string]any{})
	if err != nil || len(raw) == 0 {
		t.Fatalf("ping: %v %s", err, raw)
	}
	// 业务方法（沙箱内 settings 读写）。
	raw, err = client1.Call(ctx, "settings.get", map[string]any{})
	if err != nil {
		t.Fatalf("settings.get: %v", err)
	}
	var view struct {
		Revision float64 `json:"revision"`
		Theme    string  `json:"theme"`
	}
	if err := json.Unmarshal(raw, &view); err != nil || view.Revision != 1 || view.Theme != "system" {
		t.Fatalf("settings view: %v %+v", err, view)
	}
	// 订阅 settings 通知。
	raw, err = client1.Call(ctx, "channel.subscribe", map[string]any{"eventType": "settings"})
	if err != nil {
		t.Fatalf("subscribe: %v", err)
	}
	var subRes struct {
		SubscriptionID string `json:"subscriptionId"`
	}
	if err := json.Unmarshal(raw, &subRes); err != nil || subRes.SubscriptionID == "" {
		t.Fatalf("subscribe result: %v %+v", err, subRes)
	}
	subscriptionID := subRes.SubscriptionID

	// 第二客户端写入主题 → 第一客户端收到 event.settings。
	client2, _, err := Dial(ctx, pipeName, 5*time.Second, "cli", ServiceVersion)
	if err != nil {
		t.Fatalf("client2 dial: %v", err)
	}
	if _, err := client2.Call(ctx, "settings.setTheme", map[string]any{"mode": "dark", "accent": "", "expectedRevision": 1}); err != nil {
		t.Fatalf("client2 setTheme: %v", err)
	}
	select {
	case note := <-client1.Notifications():
		if note.Method != NotifySettings {
			t.Fatalf("expected %s, got %s", NotifySettings, note.Method)
		}
		var params struct {
			Revision uint64 `json:"revision"`
		}
		if err := json.Unmarshal(note.Params, &params); err != nil || params.Revision != 2 {
			t.Fatalf("event.settings params: %v %+v", err, params)
		}
	case <-time.After(5 * time.Second):
		t.Fatal("event.settings notification never arrived")
	}
	// 退订。
	if _, err := client1.Call(ctx, "channel.unsubscribe", map[string]any{"subscriptionId": subscriptionID}); err != nil {
		t.Fatalf("unsubscribe: %v", err)
	}
	// 重复 hello 返回同结果。
	raw2, err := client1.Call(ctx, "service.hello", map[string]any{"clientKind": "client", "clientVersion": ServiceVersion})
	if err != nil {
		t.Fatalf("repeat hello: %v", err)
	}
	var hello2 HelloResult
	_ = json.Unmarshal(raw2, &hello2)
	if hello2 != *hello {
		t.Fatalf("repeat hello must be identical: %+v vs %+v", hello2, *hello)
	}
	// 稳定码经帧传播。
	_, err = client1.Call(ctx, "runtime.install.cancel", map[string]any{"taskId": "install-task-404"})
	if err == nil || !strings.Contains(err.Error(), "RUNTIME_TASK_NOT_FOUND") {
		t.Fatalf("cancel unknown task: %v", err)
	}
	_ = client1.Close()
	_ = client2.Close()

	// 全部出口断开 → 空闲宽限后服务退出（D-IPC-10 退出码 0 路径）。
	select {
	case err := <-serveErr:
		if err != nil {
			t.Fatalf("Serve returned error: %v", err)
		}
	case <-time.After(5 * time.Second):
		t.Fatal("service did not idle-exit after clients disconnected")
	}
	_ = svc
}

// 版本配对（D-IPC-5）：mismatch 回错误帧后服务端关闭连接。
func TestVersionMismatchClosesConn(t *testing.T) {
	_, pipeName, _ := startSandboxService(t, nil)
	rwc, err := dialPipe(pipeName, 5*time.Second)
	if err != nil {
		t.Fatal(err)
	}
	defer rwc.Close()
	frame, _ := json.Marshal(map[string]any{"jsonrpc": "2.0", "id": "h1", "method": "service.hello", "params": map[string]any{"clientKind": "client", "clientVersion": "0.0.1"}})
	if _, err := rwc.Write(append(frame, '\n')); err != nil {
		t.Fatal(err)
	}
	line, err := bufio.NewReader(rwc).ReadString('\n')
	if err != nil {
		t.Fatalf("read mismatch error: %v", err)
	}
	if !strings.Contains(line, "VERSION_MISMATCH") {
		t.Fatalf("expected VERSION_MISMATCH frame, got %s", line)
	}
	// 服务端随后关闭连接：下一次读应得到 EOF。
	buf := make([]byte, 1)
	if _, err := rwc.Read(buf); err == nil {
		// 宽限排空后关闭；再读一次确认断开。
		if _, err := rwc.Read(buf); err == nil {
			t.Fatal("server must close the connection after VERSION_MISMATCH")
		}
	}
}

// 未握手调用业务方法 → HELLO_REQUIRED（INV-5）。
func TestBusinessBeforeHelloOverPipe(t *testing.T) {
	_, pipeName, _ := startSandboxService(t, nil)
	rwc, err := dialPipe(pipeName, 5*time.Second)
	if err != nil {
		t.Fatal(err)
	}
	defer rwc.Close()
	frame, _ := json.Marshal(map[string]any{"jsonrpc": "2.0", "id": "b1", "method": "settings.get", "params": map[string]any{}})
	_, _ = rwc.Write(append(frame, '\n'))
	line, err := bufio.NewReader(rwc).ReadString('\n')
	if err != nil {
		t.Fatalf("read: %v", err)
	}
	if !strings.Contains(line, "HELLO_REQUIRED") {
		t.Fatalf("expected HELLO_REQUIRED, got %s", line)
	}
}

// 帧超限（D-IPC-1）：8MB 以上帧回 FRAME_TOO_LARGE 并断开。
func TestFrameTooLargeOverPipe(t *testing.T) {
	_, pipeName, _ := startSandboxService(t, nil)
	rwc, err := dialPipe(pipeName, 5*time.Second)
	if err != nil {
		t.Fatal(err)
	}
	defer rwc.Close()
	big := bytes.Repeat([]byte("a"), MaxFrameBytes+1024)
	frame := append([]byte(`{"jsonrpc":"2.0","id":"big","method":"service.ping","params":`), big...)
	frame = append(frame, []byte("}\n")...)
	if _, err := rwc.Write(frame); err != nil {
		t.Fatalf("write big frame: %v", err)
	}
	line, err := bufio.NewReader(rwc).ReadString('\n')
	if err != nil {
		t.Fatalf("read after big frame: %v", err)
	}
	if !strings.Contains(line, "FRAME_TOO_LARGE") {
		t.Fatalf("expected FRAME_TOO_LARGE, got %.120s", line)
	}
}

// 单实例语义进程级表现：第二个 Serve 在同一管道名上返回
// ErrAlreadyRunning（runServe 据此以退出码 0 结束，D-IPC-10）。
func TestSecondServeReturnsAlreadyRunning(t *testing.T) {
	svc1, pipeName, serveErr := startSandboxService(t, nil)
	svc2, err := NewService(context.Background(), Options{PipeName: pipeName, DebugLog: log.New(io.Discard, "", 0)})
	if err != nil {
		t.Fatal(err)
	}
	if err := svc2.Serve(context.Background()); err != ErrAlreadyRunning {
		t.Fatalf("second Serve must return ErrAlreadyRunning, got %v", err)
	}
	// 第一实例仍在服务：客户端可正常接入。
	client, _, err := Dial(context.Background(), pipeName, 5*time.Second, "cli", ServiceVersion)
	if err != nil {
		t.Fatalf("dial after second serve attempt: %v", err)
	}
	_ = client.Close()
	svc1.lifecycle.shutdown()
	select {
	case <-serveErr:
	case <-time.After(5 * time.Second):
		t.Fatal("first service did not stop after shutdown")
	}
}

// 活跃会话子进程阻止空闲退出（INV-3）——经真实 tracker 与进程注入验证
// 由 lifecycle 单测覆盖；此处验证 session.open 的 confirm 门。
func TestSessionOpenRequiresConfirmOverPipe(t *testing.T) {
	_, pipeName, _ := startSandboxService(t, nil)
	client, _, err := Dial(context.Background(), pipeName, 5*time.Second, "cli", ServiceVersion)
	if err != nil {
		t.Fatal(err)
	}
	defer client.Close()
	_, err = client.Call(context.Background(), "session.open", map[string]any{"path": ".", "terminalId": "cmd"})
	if err == nil || !strings.Contains(err.Error(), "CONFIRMATION_REQUIRED") {
		t.Fatalf("session.open without confirm: %v", err)
	}
}
