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

// pipeDisconnecter 的非 Windows 桩：连接层 hangup 路径引用该接口（windows
// 侧由命名管道实例实现）；其它平台的 rwc 恒为 nil/unsupported，断言不可达。
type pipeDisconnecter interface {
	Disconnect() error
}
