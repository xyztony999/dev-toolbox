//go:build windows

package ipc

import (
	"errors"
	"fmt"
	"io"
	"sync"
	"time"
	"unsafe"

	"golang.org/x/sys/windows"
)

// Windows 命名管道适配器（GC-02：OS 差异经本文件隔离；无 CGO）。
//
//   - 单实例互斥（D-IPC-10 / INV-1）：首实例以 FILE_FLAG_FIRST_PIPE_INSTANCE
//     创建；管道已存在时 CreateNamedPipe 返回 ERROR_ACCESS_DENIED，映射为
//     ErrAlreadyRunning，新进程直接退出（退出码 0=正常）。
//   - ACL 限当前用户（D-IPC-9 / INV-4）：受保护 DACL（SDDL "D:P(A;;GA;;;
//     <当前用户SID>)"），除当前用户外一律拒绝——跨用户连接在打开管道时
//     即被系统拒绝（ACCESS_DENIED 语义）。
//   - 所有句柄以 FILE_FLAG_OVERLAPPED 创建：经 os.NewFile 交给 Go 运行时
//     的 IO 完成端口派发（go-winio 同款模式），阻塞读写与连接等待由运行
//     时统一调度；同步模式句柄在 Go 下读写会互等卡死。
//   - 帧协议与本文件无关（NDJSON 由 conn.go 处理）。

// fileFlagOverlapped 与 PIPE_ACCESS_DUPLEX 等一起用于全部句柄。
const fileFlagOverlapped = 0x40000000

// ErrAlreadyRunning 表示固定管道名已被占用：已有服务实例在运行
// （D-IPC-10）。服务进程应以此退出码 0 结束。
var ErrAlreadyRunning = errors.New("dev-toolbox service already running on " + PipeName)

type pipeListener struct {
	name string
	sa   *windows.SecurityAttributes

	mu       sync.Mutex
	next     windows.Handle
	closed   bool
	closeErr error
}

// createPipeInstance 创建一个监听中的管道实例（overlapped、当前用户
// DACL）。firstInstance 为 true 时附加 FILE_FLAG_FIRST_PIPE_INSTANCE，
// 管道已存在即失败（单实例互斥判定点）。
func createPipeInstance(name string, sa *windows.SecurityAttributes, firstInstance bool) (windows.Handle, error) {
	openMode := uint32(windows.PIPE_ACCESS_DUPLEX | fileFlagOverlapped)
	if firstInstance {
		openMode |= windows.FILE_FLAG_FIRST_PIPE_INSTANCE
	}
	namePtr, err := windows.UTF16PtrFromString(name)
	if err != nil {
		return 0, err
	}
	handle, err := windows.CreateNamedPipe(namePtr, openMode,
		windows.PIPE_TYPE_BYTE|windows.PIPE_WAIT|windows.PIPE_REJECT_REMOTE_CLIENTS,
		windows.PIPE_UNLIMITED_INSTANCES, 64*1024, 64*1024, 0, sa)
	if err != nil {
		if firstInstance && errors.Is(err, windows.ERROR_ACCESS_DENIED) {
			return 0, ErrAlreadyRunning
		}
		return 0, fmt.Errorf("CreateNamedPipe(%s): %w", name, err)
	}
	return handle, nil
}

// listenPipe 创建监听端首实例；管道已存在返回 ErrAlreadyRunning。
func listenPipe(name string) (*pipeListener, error) {
	sid, err := currentUserSID()
	if err != nil {
		return nil, fmt.Errorf("resolve current user sid: %w", err)
	}
	// 受保护 DACL：仅当前用户 GENERIC_ALL；P 阻断继承，无其他 ACE
	// （跨用户/管理员一律拒绝 → ACCESS_DENIED）。
	sddl := "D:P(A;;GA;;;" + sid + ")"
	sd, err := windows.SecurityDescriptorFromString(sddl)
	if err != nil {
		return nil, fmt.Errorf("build current-user-only DACL: %w", err)
	}
	sa := &windows.SecurityAttributes{
		Length:             uint32(unsafe.Sizeof(windows.SecurityAttributes{})),
		SecurityDescriptor: sd,
	}
	handle, err := createPipeInstance(name, sa, true)
	if err != nil {
		return nil, err
	}
	return &pipeListener{name: name, sa: sa, next: handle}, nil
}

// Accept 等待一条客户端连接（overlapped ConnectNamedPipe）；连接建立后
// 立即创建下一个实例供后续客户端排队（PIPE_UNLIMITED_INSTANCES）。
func (l *pipeListener) Accept() (io.ReadWriteCloser, error) {
	l.mu.Lock()
	if l.closed {
		err := l.closeErr
		l.mu.Unlock()
		return nil, err
	}
	handle := l.next
	l.mu.Unlock()

	if err := connectPipeInstance(handle); err != nil {
		_ = windows.CloseHandle(handle)
		if errors.Is(err, windows.ERROR_NO_DATA) {
			// 客户端在连接前退出：弃置实例，重建后重试。
			if l.replenish() != nil {
				return nil, err
			}
			return l.Accept()
		}
		return nil, err
	}
	if err := l.replenish(); err != nil {
		// 已接受的连接不受影响；次实例重建失败推迟到下次 Accept 暴露。
		_ = err
	}
	return newPipeConn(l.name, handle), nil
}

// connectPipeInstance 等待一个客户端连到该实例（overlapped 等待）。
func connectPipeInstance(handle windows.Handle) error {
	event, err := windows.CreateEvent(nil, 0, 0, nil)
	if err != nil {
		return fmt.Errorf("CreateEvent: %w", err)
	}
	defer windows.CloseHandle(event)
	var ol windows.Overlapped
	ol.HEvent = event
	err = windows.ConnectNamedPipe(handle, &ol)
	switch {
	case err == nil:
		return nil
	case errors.Is(err, windows.ERROR_IO_PENDING):
		s, waitErr := windows.WaitForSingleObject(event, windows.INFINITE)
		if waitErr != nil || s != windows.WAIT_OBJECT_0 {
			return fmt.Errorf("wait connect: %v/%v", s, waitErr)
		}
		return nil
	case errors.Is(err, windows.ERROR_PIPE_CONNECTED):
		// 客户端先于等待到达：连接已成立。
		return nil
	case errors.Is(err, windows.ERROR_NO_DATA):
		// 客户端在连接前退出。
		return err
	default:
		return fmt.Errorf("ConnectNamedPipe: %w", err)
	}
}

func (l *pipeListener) replenish() error {
	l.mu.Lock()
	defer l.mu.Unlock()
	if l.closed {
		return nil
	}
	handle, err := createPipeInstance(l.name, l.sa, false)
	if err != nil {
		return err
	}
	l.next = handle
	return nil
}

func (l *pipeListener) Close() error {
	l.mu.Lock()
	defer l.mu.Unlock()
	if l.closed {
		return nil
	}
	l.closed = true
	l.closeErr = errors.New("pipe listener closed")
	if l.next != 0 {
		_ = windows.DisconnectNamedPipe(l.next)
		_ = windows.CloseHandle(l.next)
		l.next = 0
	}
	return nil
}

// pipeConn 是单条已连接管道实例。读写不经过 os.File/Go 运行时 poller：
// 外部创建的 overlapped 管道句柄交由运行时 IOCP 派发时写侧可能长期
// 挂起（本机实测：句柄级最小写即时完成，经 os.File 包装的同一写阻塞
// 至句柄关闭）。这里以「自管 OVERLAPPED + 事件 + WaitForSingleObject」
// 实现阻塞语义，行为与 go-winio 的 win32file 同型。
type pipeConn struct {
	name   string
	handle windows.Handle
}

func newPipeConn(name string, handle windows.Handle) *pipeConn {
	return &pipeConn{name: name, handle: handle}
}

func (c *pipeConn) Read(p []byte) (int, error)  { return overlappedIO(c.handle, false, p) }
func (c *pipeConn) Write(p []byte) (int, error) { return overlappedIO(c.handle, true, p) }

// overlappedIO 执行一次事件等待式读写。
func overlappedIO(handle windows.Handle, write bool, p []byte) (int, error) {
	if len(p) == 0 {
		return 0, nil
	}
	event, err := windows.CreateEvent(nil, 0, 0, nil)
	if err != nil {
		return 0, fmt.Errorf("CreateEvent: %w", err)
	}
	defer windows.CloseHandle(event)
	var ol windows.Overlapped
	ol.HEvent = event
	var n uint32
	if write {
		err = windows.WriteFile(handle, p, &n, &ol)
	} else {
		err = windows.ReadFile(handle, p, &n, &ol)
	}
	if err != nil && !errors.Is(err, windows.ERROR_IO_PENDING) {
		return 0, err
	}
	s, waitErr := windows.WaitForSingleObject(event, windows.INFINITE)
	if waitErr != nil || s != windows.WAIT_OBJECT_0 {
		return 0, fmt.Errorf("wait io: state=%v err=%v", s, waitErr)
	}
	if err := windows.GetOverlappedResult(handle, &ol, &n, false); err != nil {
		return 0, err
	}
	return int(n), nil
}

// pipeDisconnecter 由连接关闭路径检测：立即断开实例，避免对端断开后
// 的宽限期内新客户端静默重连到已无读循环的实例（实例级再连接竞态）。
type pipeDisconnecter interface {
	Disconnect() error
}

// Disconnect 断开实例并取消挂起 IO（对端下次操作得到断开错误，须重连
// 新实例）。
func (c *pipeConn) Disconnect() error {
	_ = windows.CancelIoEx(c.handle, nil)
	return windows.DisconnectNamedPipe(c.handle)
}

// Close 关闭句柄。不调用 FlushFileBuffers：字节管道上它等待客户端把
// 缓冲读空，与对端阻塞读互等会造成关闭死锁；已入队帧由 conn 的
// writer 排空写出（connFlushGrace）。
func (c *pipeConn) Close() error {
	_ = windows.CancelIoEx(c.handle, nil)
	return windows.CloseHandle(c.handle)
}

// dialPipe 是客户端拨号（测试与未来 CLI/托盘接入用）：重试至服务端
// 排队的实例就绪；timeout 到期返回错误。句柄同样以 overlapped 打开、
// 经 pipeConn 自管 IO。
func dialPipe(name string, timeout time.Duration) (io.ReadWriteCloser, error) {
	deadline := time.Now().Add(timeout)
	for {
		namePtr, err := windows.UTF16PtrFromString(name)
		if err != nil {
			return nil, err
		}
		handle, err := windows.CreateFile(namePtr, windows.GENERIC_READ|windows.GENERIC_WRITE, 0, nil, windows.OPEN_EXISTING, fileFlagOverlapped, 0)
		if err == nil {
			return newPipeConn(name, handle), nil
		}
		if errors.Is(err, windows.ERROR_ACCESS_DENIED) {
			// 受保护 DACL 拒绝本用户之外的打开者（D-IPC-9）。
			return nil, fmt.Errorf("open pipe %s: %w (ACCESS_DENIED)", name, err)
		}
		if !errors.Is(err, windows.ERROR_PIPE_BUSY) && !errors.Is(err, windows.ERROR_FILE_NOT_FOUND) {
			return nil, fmt.Errorf("open pipe %s: %w", name, err)
		}
		if time.Now().After(deadline) {
			return nil, fmt.Errorf("open pipe %s: %w", name, err)
		}
		time.Sleep(50 * time.Millisecond)
	}
}

// currentUserSID 返回当前用户 SID 字符串（DACL 主体）。
func currentUserSID() (string, error) {
	token, err := windows.OpenCurrentProcessToken()
	if err != nil {
		return "", err
	}
	defer token.Close()
	user, err := token.GetTokenUser()
	if err != nil {
		return "", err
	}
	return user.User.Sid.String(), nil
}
