//go:build !windows

package ipc

// 非 Windows 平台会话追踪桩：服务层在这些平台无管道监听器（见
// pipe_other.go），会话追踪不会被触发；保留编译位。
type platformSessionTracker struct{}

func newPlatformSessionTracker() SessionTracker { return &platformSessionTracker{} }

func (t *platformSessionTracker) Track(pid int, onEnd func()) {
	// 无进程观察实现：立即按结束处理（平台未支持即不承诺会话优先）。
	onEnd()
}
