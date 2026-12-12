//go:build !windows && !linux

package ipc

import (
	"errors"
	"io"
	"time"
)

// 非 Windows 且非 Linux 平台桩（GC-02：无 GUI/桌面依赖泄漏；D1 §1.3——
// macOS 仅留架构位不实现）。命名管道与 Unix socket 服务层均不可运行；
// Linux 侧的 Unix domain socket 具现见 sock_unix.go（D-LNX-1~9）。

// ErrNamedPipeUnsupported 表示当前平台无命名管道适配器。
var ErrNamedPipeUnsupported = errors.New("named pipe IPC is implemented on windows only")

// ErrAlreadyRunning 的非 Windows 桩：serve.go 单实例语义按错误哨兵比对
// （windows 侧为固定管道名占用）；其它平台 listenPipe 恒返回 unsupported，
// 该哨兵不会被触发，仅为编译完整性存在。
var ErrAlreadyRunning = errors.New("dev-toolbox service already running")

func listenPipe(name string) (listener, error) {
	return nil, ErrNamedPipeUnsupported
}

func dialPipe(name string, timeout time.Duration) (io.ReadWriteCloser, error) {
	return nil, ErrNamedPipeUnsupported
}
