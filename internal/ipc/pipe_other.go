//go:build !windows

package ipc

import (
	"errors"
	"io"
	"time"
)

// 非 Windows 平台桩（GC-02：无 GUI/桌面依赖泄漏；D1 §1.3——macOS/Linux
// 仅留架构位不实现）。命名管道服务层仅 Windows 可运行。

// ErrNamedPipeUnsupported 表示当前平台无命名管道适配器。
var ErrNamedPipeUnsupported = errors.New("named pipe IPC is implemented on windows only")

func listenPipe(name string) (listener, error) {
	return nil, ErrNamedPipeUnsupported
}

func dialPipe(name string, timeout time.Duration) (io.ReadWriteCloser, error) {
	return nil, ErrNamedPipeUnsupported
}
