//go:build linux

package ipc

// Linux Unix domain socket 适配器（GC-02：OS 差异经本文件隔离；无 CGO）。
//
// 与 Windows 命名管道适配器（pipe_windows.go）逐条平行，契约依据
// D-LNX-1~D-LNX-9（workspace/02-detailed/api/linux-client/api-linux-client.md）：
//
//   - 端点路径（D-LNX-2）：$XDG_RUNTIME_DIR/dev-toolbox/service.sock，
//     回退 $XDG_STATE_HOME、$HOME/.local/state；sun_path 108 字节上限。
//   - 访问控制（D-LNX-3）：目录 0700、socket 文件 0600——语义等价于
//     Windows 的受保护 DACL「仅当前用户」。
//   - 单实例互斥（D-LNX-4）：listen 因 EADDRINUSE 失败时先 Dial 判定——
//     Dial 成功=已有服务在运行（ErrAlreadyRunning，进程退出码 0）；
//     Dial 失败=本产品残留的僵尸 socket，仅删除本产品目录内的残留后重试。
//   - 断开语义（D-LNX-6）：无 Disconnect 概念，读循环读到 EOF/错误即断开，
//     与 Windows 的 hangup/Disconnect 路径等价。
//   - 帧协议与本文件无关（NDJSON 由 conn.go 处理，两端一致）。

import (
	"errors"
	"fmt"
	"io"
	"net"
	"os"
	"path/filepath"
	"strings"
	"syscall"
	"time"
)

// 传输层稳定错误码对应的哨兵（D-LNX-9）。IPC_TRANSPORT_UNSUPPORTED 保留
// ErrNamedPipeUnsupported 作为泛化前的兼容名（Windows 侧从不触达）。
var (
	// ErrEndpointBusy：端点被占用且不可清理（不属于本产品目录 / 删除失败）。
	ErrEndpointBusy = errors.New("ipc endpoint is busy and cannot be reclaimed")
	// ErrEndpointPathTooLong：sun_path 108 字节上限且无法回退到更短路径。
	ErrEndpointPathTooLong = errors.New("ipc endpoint path exceeds unix socket limit (108 bytes)")
)

// ErrAlreadyRunning 表示端点已有服务在监听（D-LNX-4 单实例互斥）。服务
// 进程应以此退出码 0 结束（serve.go 既有判定）。
var ErrAlreadyRunning = errors.New("dev-toolbox service already running")

// socketDirName / socketFileName：本产品端点目录与文件名（D-LNX-2）。
const (
	socketDirName  = "dev-toolbox"
	socketFileName = "service.sock"
)

// socketPath 解析 Unix socket 端点路径。
//
// name 为 Options.PipeName：测试可传绝对路径直接具现端点；生产留空时按
// D-LNX-2 的回退链解析。回退链：XDG_RUNTIME_DIR → XDG_STATE_HOME →
// HOME/.local/state，均拼接 dev-toolbox/service.sock。
func socketPath(name string) (string, error) {
	if strings.HasPrefix(name, "/") {
		// 显式路径（测试注入）：仍做长度校验，但跳过目录创建约定。
		if err := checkSocketPathLen(name); err != nil {
			return "", err
		}
		return name, nil
	}
	base := ""
	if v := os.Getenv("XDG_RUNTIME_DIR"); v != "" {
		base = v
	} else if v := os.Getenv("XDG_STATE_HOME"); v != "" {
		base = v
	} else if v := os.Getenv("HOME"); v != "" {
		base = filepath.Join(v, ".local", "state")
	} else {
		return "", errors.New("cannot resolve socket directory: XDG_RUNTIME_DIR / XDG_STATE_HOME / HOME are all unset")
	}
	dir := filepath.Join(base, socketDirName)
	p := filepath.Join(dir, socketFileName)
	if err := checkSocketPathLen(p); err != nil {
		return "", err
	}
	return p, nil
}

// checkSocketPathLen 校验 sun_path 上限（Linux struct sockaddr_un.sun_path
// 为 108 字节，含结尾 NUL）。超限不静默截断——截断会让客户端连到另一个
// 名字的端点（D-LNX-2 纪律）。
func checkSocketPathLen(p string) error {
	if len(p) >= 108 {
		return fmt.Errorf("%w: %s", ErrEndpointPathTooLong, p)
	}
	return nil
}

// socketDir 返回端点所在目录，用于单实例判定与僵尸清理的边界检查
// （只删本产品目录内的残留，D-LNX-4）。
func socketDir(p string) string { return filepath.Dir(p) }

// unixListener 具现 listener 接口（GC-02 平台抽象）。
type unixListener struct {
	path string
	ln   *net.UnixListener
}

func (l *unixListener) Accept() (io.ReadWriteCloser, error) {
	// UnixListener.Accept 返回 *net.UnixConn（实现 io.ReadWriteCloser）。
	// 监听端关闭或 ctx 停机时返回错误，交由 service.go 的 acceptErrs 处理。
	c, err := l.ln.Accept()
	if err != nil {
		return nil, err
	}
	return c, nil
}

func (l *unixListener) Close() error { return l.ln.Close() }

// Endpoint 返回本监听端的 socket 绝对路径（诊断与错误消息用，D-LNX-2）。
func (l *unixListener) Endpoint() string { return l.path }

// listenPipe 在 Unix domain socket 上监听（D-LNX-1~4）。
//
// 单实例语义：net.Listen 对已存在的 socket 文件返回 EADDRINUSE，此时先
// Dial 判定——能连上就是已有服务（ErrAlreadyRunning）；连不上说明是残留
// 文件，仅当它位于本产品目录内才删除后重听。删除失败或路径不在本产品
// 目录内 → ErrEndpointBusy（进程按非 0 退出，由拉起方处理）。
func listenPipe(name string) (listener, error) {
	path, err := socketPath(name)
	if err != nil {
		return nil, err
	}
	dir := socketDir(path)
	// 目录 0700：与本产品端点同属一个受控目录（D-LNX-3）。
	if err := os.MkdirAll(dir, 0o700); err != nil {
		return nil, fmt.Errorf("create socket directory %s: %w", dir, err)
	}
	if err := os.Chmod(dir, 0o700); err != nil {
		// umask 可能削弱 MkdirAll 的权限位，显式收敛（D-LNX-3）。
		return nil, fmt.Errorf("restrict socket directory %s: %w", dir, err)
	}

	ln, err := net.Listen("unix", path)
	if err != nil {
		if !isAddrInUse(err) {
			return nil, fmt.Errorf("listen unix socket %s: %w", path, err)
		}
		// EADDRINUSE：判定「已有服务在运行」还是「僵尸残留」。
		if dialOK(path) {
			return nil, ErrAlreadyRunning
		}
		if !withinOwnDir(path, dir) {
			return nil, fmt.Errorf("%w: %s", ErrEndpointBusy, path)
		}
		if rmErr := os.Remove(path); rmErr != nil && !os.IsNotExist(rmErr) {
			return nil, fmt.Errorf("%w: remove stale %s: %v", ErrEndpointBusy, path, rmErr)
		}
		ln, err = net.Listen("unix", path)
		if err != nil {
			return nil, fmt.Errorf("listen unix socket %s after reclaim: %w", path, err)
		}
	}

	// socket 文件 0600（D-LNX-3）：显式收敛，不受 umask 影响。
	if err := os.Chmod(path, 0o600); err != nil {
		_ = ln.Close()
		return nil, fmt.Errorf("restrict socket file %s: %w", path, err)
	}
	return &unixListener{path: path, ln: ln.(*net.UnixListener)}, nil
}

// dialPipe 连接既有端点（客户端接入路径）。超时沿用调用方参数。
func dialPipe(name string, timeout time.Duration) (io.ReadWriteCloser, error) {
	path, err := socketPath(name)
	if err != nil {
		return nil, err
	}
	c, err := net.DialTimeout("unix", path, timeout)
	if err != nil {
		return nil, err
	}
	return c, nil
}

// dialOK 探测端点是否真有服务在听（单实例判定与僵尸判定的共同依据）。
func dialOK(path string) bool {
	c, err := net.DialTimeout("unix", path, 500*time.Millisecond)
	if err != nil {
		return false
	}
	_ = c.Close()
	return true
}

// isAddrInUse 判定 EADDRINUSE（已存在的 socket 文件 / 已绑定地址）。
func isAddrInUse(err error) bool {
	return errors.Is(err, syscall.EADDRINUSE)
}

// withinOwnDir 边界检查（D-LNX-4）：只清理本产品目录内的残留，避免删除
// 其他应用占用的同名路径。
func withinOwnDir(path, dir string) bool {
	clean := filepath.Clean(path)
	if filepath.Base(clean) != socketFileName {
		return false
	}
	return filepath.Dir(clean) == filepath.Clean(dir)
}
