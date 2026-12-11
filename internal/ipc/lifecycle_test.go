package ipc

import (
	"testing"
	"time"
)

// 空闲退出状态机（§4.2）：refs=0 且无活跃会话 → 宽限计时 → stopped；
// 新连接取消宽限回 ready；活跃会话阻止 idle-exiting（INV-3）。
func TestIdleExitAfterRefsZero(t *testing.T) {
	svc, _ := newTestService(t, func(o *Options) { o.IdleGrace = 120 * time.Millisecond })
	svc.lifecycle.setReady()
	conn := newTestConn(svc)
	conn.rwc = &nopRWC{closed: make(chan struct{})}
	svc.hub.attach(conn)
	defer svc.hub.detach(conn)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	if svc.lifecycle.stateString() != LifecycleReady {
		t.Fatalf("state after hello = %s", svc.lifecycle.stateString())
	}
	conn.closeBy("test-release")
	select {
	case <-svc.lifecycle.waitStopped():
		if svc.lifecycle.stateString() != LifecycleStopped {
			t.Fatalf("final state = %s", svc.lifecycle.stateString())
		}
	case <-time.After(3 * time.Second):
		t.Fatal("service did not idle-exit after refs dropped to zero")
	}
}

func TestNewConnectionCancelsGrace(t *testing.T) {
	svc, _ := newTestService(t, func(o *Options) { o.IdleGrace = 200 * time.Millisecond })
	svc.lifecycle.setReady()
	// 第一条连接释放 → 进入 idle-exiting。
	c1 := newTestConn(svc)
	c1.rwc = &nopRWC{closed: make(chan struct{})}
	svc.hub.attach(c1)
	defer svc.hub.detach(c1)
	if _, err := doHello(t, svc, c1, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	c1.closeBy("release-1")
	if svc.lifecycle.stateString() != LifecycleIdleExiting {
		t.Fatalf("state after release = %s", svc.lifecycle.stateString())
	}
	// 新连接在宽限内建立 → 取消计时回 ready。
	c2 := newTestConn(svc)
	svc.hub.attach(c2)
	defer svc.hub.detach(c2)
	if _, err := doHello(t, svc, c2, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	if svc.lifecycle.stateString() != LifecycleReady {
		t.Fatalf("state after reconnect = %s", svc.lifecycle.stateString())
	}
	select {
	case <-svc.lifecycle.waitStopped():
		t.Fatal("grace must be canceled by a new connection")
	case <-time.After(400 * time.Millisecond):
	}
	// 宽限计时随最后一次释放重新启动。
	c2.rwc = &nopRWC{closed: make(chan struct{})}
	c2.closeBy("release-2")
	select {
	case <-svc.lifecycle.waitStopped():
	case <-time.After(3 * time.Second):
		t.Fatal("service must idle-exit after final release")
	}
}

func TestActiveSessionBlocksIdleExit(t *testing.T) {
	svc, _ := newTestService(t, func(o *Options) { o.IdleGrace = 120 * time.Millisecond })
	svc.lifecycle.setReady()
	conn := newTestConn(svc)
	conn.rwc = &nopRWC{closed: make(chan struct{})}
	svc.hub.attach(conn)
	defer svc.hub.detach(conn)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	// 会话子进程登记（INV-3）：refs 清零也不得进入退出。
	svc.lifecycle.sessionStarted()
	conn.closeBy("release")
	if svc.lifecycle.stateString() != LifecycleReady {
		t.Fatalf("active session must keep state ready, got %s", svc.lifecycle.stateString())
	}
	select {
	case <-svc.lifecycle.waitStopped():
		t.Fatal("idle exit must be blocked while a session subprocess is active")
	case <-time.After(400 * time.Millisecond):
	}
	// 会话结束 → 宽限计时重启并退出。
	svc.lifecycle.sessionEnded()
	select {
	case <-svc.lifecycle.waitStopped():
	case <-time.After(3 * time.Second):
		t.Fatal("service must idle-exit after session end")
	}
}

// fakeSessionTracker 是 SessionTracker 注入替身（GC-04）：手动触发会话
// 结束回调，模拟终端子进程退出。
type fakeSessionTracker struct{ ends []func() }

func (f *fakeSessionTracker) Track(pid int, onEnd func()) {
	f.ends = append(f.ends, onEnd)
}

func TestTrackSessionWiresLifecycle(t *testing.T) {
	fake := &fakeSessionTracker{}
	svc, _ := newTestService(t, func(o *Options) { o.SessionTracker = fake; o.IdleGrace = 100 * time.Millisecond })
	svc.lifecycle.setReady()
	svc.trackSession(12345)
	if svc.lifecycle.refsCount() != 0 {
		t.Fatal("session must not add conn refs")
	}
	if len(fake.ends) != 1 {
		t.Fatalf("tracker must be called once, got %d", len(fake.ends))
	}
	fake.ends[0]()
	select {
	case <-svc.lifecycle.waitStopped():
		t.Fatal("session end with no idle condition must not stop service")
	default:
	}
}

// 监听就绪即零出口：空闲宽限从启动时刻起算；无连接时服务自行退出
// （真实 serve 冒烟发现的回归）。
func TestIdleExitFromStartupWithoutConnections(t *testing.T) {
	svc, _ := newTestService(t, func(o *Options) { o.IdleGrace = 120 * time.Millisecond })
	svc.lifecycle.setReady()
	svc.lifecycle.evaluateIdle()
	if svc.lifecycle.stateString() != LifecycleIdleExiting {
		t.Fatalf("state at startup = %s, want idle-exiting", svc.lifecycle.stateString())
	}
	select {
	case <-svc.lifecycle.waitStopped():
	case <-time.After(3 * time.Second):
		t.Fatal("service must idle-exit when no client ever connects")
	}
}
