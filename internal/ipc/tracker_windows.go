//go:build windows

package ipc

import (
	"fmt"

	"golang.org/x/sys/windows"
)

// platformSessionTracker 以 PID 观察由服务启动的终端子进程（INV-3）：
// OpenProcess(SYNCHRONIZE) + WaitForSingleObject 等待退出。进程已不存在
// 或句柄不可得时立即视为结束（不阻塞空闲退出）；等待失败按会话已结束
// 处理的取反情形（权限拒绝极罕见）按未结束处理会永久阻止空闲退出，
// 故统一按「等待有结论才活跃」实现。
type platformSessionTracker struct{}

func newPlatformSessionTracker() SessionTracker { return &platformSessionTracker{} }

func (t *platformSessionTracker) Track(pid int, onEnd func()) {
	go func() {
		handle, err := windows.OpenProcess(windows.SYNCHRONIZE, false, uint32(pid))
		if err != nil {
			// PID 已退出或不可见：会话已结束。
			onEnd()
			return
		}
		defer windows.CloseHandle(handle)
		// INFINITE 等待；终端子进程生命周期独立于客户端与服务停机
		// （ADR-010 会话脱离）。服务进程退出时本 goroutine 随进程消亡。
		_, err = windows.WaitForSingleObject(handle, windows.INFINITE)
		_ = err // 超时不会发生（INFINITE）；失败亦按退出处理
		onEnd()
	}()
}

var _ = fmt.Sprintf
