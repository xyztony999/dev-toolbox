package ipc

import (
	"sync"
	"time"
)

// lifecycleState 实现服务实例生命周期状态机（§4.2 ipc.lifecycleState）：
//
//	starting →（监听就绪）→ ready →（refs=0 且无活跃会话）→ idle-exiting
//	  →（新连接）→ ready
//	  →（宽限 30s 计满）→ 通知各连接后退出进程 → stopped
//
// 不变量：
//   - INV-2：connection_refs = 活跃（已握手）ChannelConnection 数；
//   - INV-3：活跃会话子进程存在 ⇒ 不得进入 idle-exiting（会话优先）；
//   - INV-1 单实例由监听器的首实例语义保证（pipe_windows.go）。
//
// 状态变更历史不持久化（进程内对象，§4.2）。
type lifecycleState struct {
	svc *Service

	mu          sync.Mutex
	state       string
	refs        int
	sessions    int
	startedAt   time.Time
	idleTimer   *time.Timer
	stoppedChan chan struct{}
	stopOnce    sync.Once
}

func newLifecycle(svc *Service) *lifecycleState {
	return &lifecycleState{
		svc:         svc,
		state:       LifecycleStarting,
		startedAt:   timeNow(),
		stoppedChan: make(chan struct{}),
	}
}

func (l *lifecycleState) setStarting() {
	l.mu.Lock()
	l.state = LifecycleStarting
	l.mu.Unlock()
}

func (l *lifecycleState) setReady() {
	l.mu.Lock()
	l.state = LifecycleReady
	l.mu.Unlock()
}

// stateString 返回当前生命周期状态（诊断/测试用）。
func (l *lifecycleState) stateString() string {
	l.mu.Lock()
	defer l.mu.Unlock()
	return l.state
}

// refsCount 返回活跃引用计数（INV-2；测试用）。
func (l *lifecycleState) refsCount() int {
	l.mu.Lock()
	defer l.mu.Unlock()
	return l.refs
}

// connActivated 新连接完成握手：refs+1；若在 idle-exiting 宽限内则取消
// 计时回到 ready（§4.2 idle-exiting --新连接建立--> ready）。
func (l *lifecycleState) connActivated() {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.refs++
	l.state = LifecycleReady
	if l.idleTimer != nil {
		l.idleTimer.Stop()
		l.idleTimer = nil
	}
}

// connReleased 连接断开：refs-1；清零且无活跃会话时进入空闲宽限计时。
func (l *lifecycleState) connReleased() {
	l.mu.Lock()
	defer l.mu.Unlock()
	if l.refs > 0 {
		l.refs--
	}
	l.evaluateIdleLocked()
}

// sessionStarted / sessionEnded 维护活跃会话子进程计数（INV-3 会话优先：
// PRD FR-P04-04——UI 关闭不连带终止由服务启动的会话子进程）。
func (l *lifecycleState) sessionStarted() {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.sessions++
	l.state = LifecycleReady
	if l.idleTimer != nil {
		l.idleTimer.Stop()
		l.idleTimer = nil
	}
}

func (l *lifecycleState) sessionEnded() {
	l.mu.Lock()
	defer l.mu.Unlock()
	if l.sessions > 0 {
		l.sessions--
	}
	l.evaluateIdleLocked()
}

// evaluateIdle：外部触发的空闲条件复评（Serve 监听就绪后调用：此时
// refs=0 且无活跃会话，宽限计时立即启动；首个握手连接会取消它）。
func (l *lifecycleState) evaluateIdle() {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.evaluateIdleLocked()
}

// evaluateIdleLocked：ready 且 refs=0 且无活跃会话 → 启动宽限计时
// （idle-exiting）；宽限计满 → 停机（stopped，进程退出，退出码 0）。
func (l *lifecycleState) evaluateIdleLocked() {
	if l.state != LifecycleReady || l.refs != 0 || l.sessions != 0 {
		return
	}
	l.state = LifecycleIdleExiting
	grace := l.svc.opts.IdleGrace
	l.svc.debugf("no connection refs and no active sessions: idle grace %s", grace)
	l.idleTimer = time.AfterFunc(grace, l.idleExpired)
}

func (l *lifecycleState) idleExpired() {
	l.mu.Lock()
	if l.state != LifecycleIdleExiting {
		l.mu.Unlock()
		return
	}
	l.state = LifecycleStopped
	l.mu.Unlock()
	l.shutdown()
}

// shutdown 停机：关闭监听端并断开全部连接（服务进程随后退出，退出码
// 0=正常，D-IPC-10）。
func (l *lifecycleState) shutdown() {
	l.svc.debugf("service stopped")
	l.stopOnce.Do(func() {
		close(l.stoppedChan)
	})
	if l.svc.listener != nil {
		_ = l.svc.listener.Close()
	}
	l.svc.closeAllConns()
}

// waitStopped 阻塞等待停机信号（Serve 退出路径）。
func (l *lifecycleState) waitStopped() <-chan struct{} {
	return l.stoppedChan
}
