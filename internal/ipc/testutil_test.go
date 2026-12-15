package ipc

import (
	"context"
	"encoding/json"
	"errors"
	"io"
	"log"
	"path/filepath"
	"testing"

	"dev-toolbox/internal/sshaccess"
)

// isolateEnv 遵守测试隔离纪律（产品纪律 9）：HOME/USERPROFILE/APPDATA/
// XDG_CONFIG_HOME 全部指向临时目录；Git 全局/系统配置与凭据 helper 隔离；
// 产品数据路径经既有 DEVTOOLBOX_* 测试覆盖点重定向。不改真实 PATH/
// 注册表/shell profile。
func isolateEnv(t *testing.T) string {
	t.Helper()
	dir := t.TempDir()
	t.Setenv("HOME", dir)
	t.Setenv("USERPROFILE", dir)
	t.Setenv("APPDATA", dir)
	t.Setenv("XDG_CONFIG_HOME", filepath.Join(dir, ".config"))
	t.Setenv("LOCALAPPDATA", filepath.Join(dir, "AppData", "Local"))
	t.Setenv("DEVTOOLBOX_SETTINGS", filepath.Join(dir, "settings.json"))
	t.Setenv("DEVTOOLBOX_PROJECT_STORE", filepath.Join(dir, "projects.json"))
	t.Setenv("DEVTOOLBOX_SHARED_REQUIREMENTS", filepath.Join(dir, "shared-requirements.json"))
	t.Setenv("GIT_CONFIG_GLOBAL", filepath.Join(dir, ".gitconfig"))
	t.Setenv("GIT_CONFIG_SYSTEM", "nul")
	t.Setenv("GIT_TERMINAL_PROMPT", "0")
	return dir
}

// newTestService 构建带隔离环境与短常量的服务实例（GC-04 注入点）。
func newTestService(t *testing.T, mutate func(*Options)) (*Service, *string) {
	t.Helper()
	dir := isolateEnv(t)
	opts := Options{DebugLog: log.New(io.Discard, "", 0)}
	if mutate != nil {
		mutate(&opts)
	}
	svc, err := NewService(context.Background(), opts)
	if err != nil {
		t.Fatalf("NewService: %v", err)
	}
	// 通道测试不连接真实主机，也不使用本机 ssh。
	svc.ssh.SetRunner(sshaccess.RunnerFunc(func(context.Context, sshaccess.RunRequest) (sshaccess.RunResult, error) {
		return sshaccess.RunResult{}, errors.New("SSH_SSH_FAILED runner disabled in test")
	}))
	return svc, &dir
}

var testConnSeq int

// newTestConn 构造不经管道的裸连接（dispatch/事件/生命周期单测用）；
// 连接 ID 全局唯一，避免 hub 键冲突。
func newTestConn(svc *Service) *Conn {
	ctx, cancel := context.WithCancel(svc.baseCtx)
	testConnSeq++
	return &Conn{
		svc:          svc,
		id:           "test-conn-" + itoa(testConnSeq),
		writeCh:      make(chan []byte, 64+EventQueueLimit),
		ctx:          ctx,
		cancel:       cancel,
		subs:         map[string]subscription{},
		eventsNotify: make(chan struct{}, 1),
		closed:       make(chan struct{}),
	}
}

// nopRWC 最小读写端（closeBy 需要；不承载真实 IO）。
type nopRWC struct{ closed chan struct{} }

func (w *nopRWC) Read(p []byte) (int, error)  { <-w.closed; return 0, io.EOF }
func (w *nopRWC) Write(p []byte) (int, error) { return len(p), nil }
func (w *nopRWC) Close() error                { closeOnce(w); return nil }

func closeOnce(w *nopRWC) {
	if w.closed != nil {
		select {
		case <-w.closed:
		default:
			close(w.closed)
		}
	}
}

// call invokes a method on the service as if over a conn (in-process)。
// 结果经 JSON 往返，保证与管道帧上的形态一致（uint64→float64、
// ThemeMode 等命名类型→string），同时验证 result 可序列化。
func call(t *testing.T, svc *Service, conn *Conn, method string, params string) (any, error) {
	t.Helper()
	rawResult, err := svc.dispatch(&Call{Service: svc, Conn: conn, Ctx: context.Background(), Params: []byte(params)}, method)
	if err != nil {
		// 错误经 toRPCError 映射（与 conn.handleFrame 出口一致）。
		return nil, toRPCError(err)
	}
	data, err := json.Marshal(rawResult)
	if err != nil {
		t.Fatalf("result %s not serializable: %v", method, err)
	}
	var wire any
	if err := json.Unmarshal(data, &wire); err != nil {
		t.Fatalf("result %s not round-trippable: %v", method, err)
	}
	return wire, nil
}

// errData 取 *RPCError 的 data（稳定码）。
func errData(t *testing.T, err error) *RPCError {
	t.Helper()
	if err == nil {
		t.Fatalf("expected error, got nil")
	}
	rpcErr, ok := err.(*RPCError)
	if !ok {
		t.Fatalf("expected *RPCError, got %T: %v", err, err)
	}
	return rpcErr
}
