//go:build linux

package ipc

// Unix domain socket 适配器测试（D-LNX-1~9）。这些测试只验证**本平台
// 具现**：路径解析与权限、单实例互斥、僵尸清理边界、忙端点拒绝、帧无关
// 的拨号往返。生命周期/背压/契约语义的测试在 service 层（跨平台）执行。

import (
	"errors"
	"net"
	"os"
	"path/filepath"
	"syscall"
	"testing"
	"time"
)

func TestSocketPathPrefersXDGRuntimeDir(t *testing.T) {
	t.Setenv("XDG_RUNTIME_DIR", "/run/user/1000")
	t.Setenv("XDG_STATE_HOME", "/home/u/.local/state")
	t.Setenv("HOME", "/home/u")
	got, err := socketPath("")
	if err != nil {
		t.Fatalf("socketPath: %v", err)
	}
	want := "/run/user/1000/dev-toolbox/service.sock"
	if got != want {
		t.Fatalf("got %q, want %q", got, want)
	}
}

func TestSocketPathFallbackChain(t *testing.T) {
	t.Setenv("XDG_RUNTIME_DIR", "")
	t.Setenv("XDG_STATE_HOME", "/home/u/.local/state")
	t.Setenv("HOME", "/home/u")
	got, err := socketPath("")
	if err != nil {
		t.Fatalf("socketPath: %v", err)
	}
	want := "/home/u/.local/state/dev-toolbox/service.sock"
	if got != want {
		t.Fatalf("got %q, want %q", got, want)
	}

	t.Setenv("XDG_STATE_HOME", "")
	got, err = socketPath("")
	if err != nil {
		t.Fatalf("socketPath: %v", err)
	}
	want = "/home/u/.local/state/dev-toolbox/service.sock"
	if got != want {
		t.Fatalf("HOME fallback: got %q, want %q", got, want)
	}
}

func TestSocketPathAllUnsetIsError(t *testing.T) {
	t.Setenv("XDG_RUNTIME_DIR", "")
	t.Setenv("XDG_STATE_HOME", "")
	t.Setenv("HOME", "")
	if _, err := socketPath(""); err == nil {
		t.Fatal("expected error when all base dirs are unset")
	}
}

func TestSocketPathExplicitPathUsedAsIs(t *testing.T) {
	p := filepath.Join(t.TempDir(), "svc.sock")
	got, err := socketPath(p)
	if err != nil {
		t.Fatalf("socketPath: %v", err)
	}
	if got != p {
		t.Fatalf("got %q, want %q", got, p)
	}
}

func TestSocketPathTooLongRejected(t *testing.T) {
	long := "/" + string(make([]byte, 0))
	for len(long) < 108 {
		long += "abcdefghij"
	}
	if _, err := socketPath(long); !errors.Is(err, ErrEndpointPathTooLong) {
		t.Fatalf("got %v, want ErrEndpointPathTooLong", err)
	}
}

func TestListenPipeRoundTripAndPermissions(t *testing.T) {
	path := filepath.Join(t.TempDir(), "svc.sock")
	ln, err := listenPipe(path)
	if err != nil {
		t.Fatalf("listenPipe: %v", err)
	}
	defer func() { _ = ln.Close() }()

	// socket 文件 0600（D-LNX-3）。
	fi, err := os.Stat(path)
	if err != nil {
		t.Fatalf("stat socket: %v", err)
	}
	if fi.Mode().Perm() != 0o600 {
		t.Fatalf("socket perm = %v, want 0600", fi.Mode().Perm())
	}
	// 目录 0700。
	di, err := os.Stat(filepath.Dir(path))
	if err != nil {
		t.Fatalf("stat dir: %v", err)
	}
	if di.Mode().Perm() != 0o700 {
		t.Fatalf("dir perm = %v, want 0700", di.Mode().Perm())
	}

	// 拨号往返（frames 不在本测试范围，只验证传输具现）。
	cli, err := dialPipe(path, time.Second)
	if err != nil {
		t.Fatalf("dialPipe: %v", err)
	}
	defer func() { _ = cli.Close() }()
	srv, err := ln.Accept()
	if err != nil {
		t.Fatalf("accept: %v", err)
	}
	defer func() { _ = srv.Close() }()
	if _, err := cli.Write([]byte("ping\n")); err != nil {
		t.Fatalf("write: %v", err)
	}
	buf := make([]byte, 5)
	if _, err := srv.Read(buf); err != nil {
		t.Fatalf("read: %v", err)
	}
	if string(buf) != "ping\n" {
		t.Fatalf("payload = %q", buf)
	}
}

func TestListenPipeSecondInstanceIsAlreadyRunning(t *testing.T) {
	path := filepath.Join(t.TempDir(), "svc.sock")
	ln, err := listenPipe(path)
	if err != nil {
		t.Fatalf("first listenPipe: %v", err)
	}
	defer func() { _ = ln.Close() }()

	if _, err := listenPipe(path); !errors.Is(err, ErrAlreadyRunning) {
		t.Fatalf("second listenPipe err = %v, want ErrAlreadyRunning", err)
	}
}

func TestListenPipeReclaimsStaleSocket(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, socketFileName)
	// 造一个本产品目录内的残留 socket 文件（无人监听）。
	f, err := os.Create(path)
	if err != nil {
		t.Fatalf("create stale file: %v", err)
	}
	_ = f.Close()

	ln, err := listenPipe(path)
	if err != nil {
		t.Fatalf("listenPipe after stale reclaim: %v", err)
	}
	defer func() { _ = ln.Close() }()
	if _, err := dialPipe(path, time.Second); err != nil {
		t.Fatalf("dial after reclaim: %v", err)
	}
}

func TestListenPipeRejectsForeignEndpoint(t *testing.T) {
	// 外部端点**正在监听**（Dial 可连上）→ 单实例判定优先：ErrAlreadyRunning，
	// 且绝不删除他人文件（D-LNX-4）。
	dir := t.TempDir()
	foreign := filepath.Join(dir, "other-app.sock")
	l, err := net.Listen("unix", foreign)
	if err != nil {
		t.Fatalf("occupy: %v", err)
	}
	defer func() { _ = l.Close() }()

	if _, err := listenPipe(foreign); !errors.Is(err, ErrAlreadyRunning) {
		t.Fatalf("err = %v, want ErrAlreadyRunning", err)
	}
	if _, statErr := os.Stat(foreign); statErr != nil {
		t.Fatalf("foreign socket must remain: %v", statErr)
	}
}

func TestListenPipeBusyOnForeignStaleFile(t *testing.T) {
	// 外部**残留文件**（无监听，Dial 失败）且不在本产品目录内 → 不得删除，
	// 报 ErrEndpointBusy（D-LNX-4 清理边界）。用普通文件占位即可触发
	// EADDRINUSE（unix 域下已存在路径的 bind 一律 EADDRINUSE）。
	dir := t.TempDir()
	foreign := filepath.Join(dir, "other-app.sock")
	if err := os.WriteFile(foreign, []byte("stale"), 0o600); err != nil {
		t.Fatalf("create stale foreign file: %v", err)
	}
	defer func() { _ = os.Remove(foreign) }()

	if _, err := listenPipe(foreign); !errors.Is(err, ErrEndpointBusy) {
		t.Fatalf("err = %v, want ErrEndpointBusy", err)
	}
	if _, statErr := os.Stat(foreign); statErr != nil {
		t.Fatalf("foreign stale file must remain: %v", statErr)
	}
}

func TestDialPipeMissingEndpointFails(t *testing.T) {
	path := filepath.Join(t.TempDir(), "absent.sock")
	if _, err := dialPipe(path, 200*time.Millisecond); err == nil {
		t.Fatal("expected dial failure on absent endpoint")
	}
}

func TestWithinOwnDir(t *testing.T) {
	dir := "/run/user/1000/dev-toolbox"
	cases := []struct {
		path string
		want bool
	}{
		{"/run/user/1000/dev-toolbox/service.sock", true},
		{"/run/user/1000/dev-toolbox/other.sock", false},
		{"/run/user/1000/other-app/service.sock", false},
		{"/run/user/1000/dev-toolbox/sub/service.sock", false},
	}
	for _, c := range cases {
		if got := withinOwnDir(c.path, dir); got != c.want {
			t.Errorf("withinOwnDir(%q) = %v, want %v", c.path, got, c.want)
		}
	}
}

func TestIsAddrInUse(t *testing.T) {
	if !isAddrInUse(&net.OpError{Err: syscall.EADDRINUSE}) {
		t.Fatal("EADDRINUSE not detected")
	}
	if isAddrInUse(syscall.ECONNREFUSED) {
		t.Fatal("ECONNREFUSED must not be treated as addr-in-use")
	}
}
