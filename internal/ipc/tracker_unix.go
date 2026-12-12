//go:build linux

package ipc

// Linux 会话追踪器（INV-3：会话优先；D-LNX-6 生命周期语义与 Windows
// 逐条一致）。以 PID 轮询观察由服务启动的终端子进程：syscall.Kill(pid, 0)
// 探活，进程消失即回调 onEnd。
//
// 与 Windows 侧（tracker_windows.go：OpenProcess + WaitForSingleObject）
// 的语义对齐：PID 不可见/权限拒绝立即按「已结束」处理（不永久阻止空闲
// 退出）；等待有结论才视为活跃。终端子进程生命周期独立于客户端与服务
// 停机（ADR-010 会话脱离），服务进程退出时轮询 goroutine 随进程消亡。

import (
	"syscall"
	"time"
)

// pollInterval：探活间隔。1s 粒度对「空闲宽限 30s」的判定的影响可忽略，
// 且不引入定时器精度依赖。
const pollInterval = time.Second

type platformSessionTracker struct{}

func newPlatformSessionTracker() SessionTracker { return &platformSessionTracker{} }

func (t *platformSessionTracker) Track(pid int, onEnd func()) {
	go func() {
		for {
			// 信号 0 只做存在性探测，不发送信号。进程已被回收或不可见
			// （权限拒绝极罕见）时 Errno != nil → 会话已结束。
			if err := syscall.Kill(pid, 0); err != nil {
				onEnd()
				return
			}
			time.Sleep(pollInterval)
		}
	}()
}
