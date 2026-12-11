package ipc

import (
	"testing"
	"time"

	"dev-toolbox/internal/runtimeinstall"
)

// pendingEvents 直读连接事件队列（不经 pump goroutine）。
func pendingEvents(c *Conn) []outboundEvent {
	c.eventsMu.Lock()
	defer c.eventsMu.Unlock()
	return append([]outboundEvent{}, c.events...)
}

func TestSubscribeUnsubscribeFlow(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	if _, err := doHello(t, svc, conn, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	raw, err := call(t, svc, conn, "channel.subscribe", `{"eventType":"install"}`)
	if err != nil {
		t.Fatalf("subscribe: %v", err)
	}
	subID := raw.(map[string]any)["subscriptionId"].(string)
	if subID == "" {
		t.Fatal("subscriptionId required")
	}
	// 重复订阅同类型产生新订阅（客户端负责退订）。
	raw2, err := call(t, svc, conn, "channel.subscribe", `{"eventType":"install"}`)
	if err != nil {
		t.Fatalf("subscribe again: %v", err)
	}
	if raw2.(map[string]any)["subscriptionId"].(string) == subID {
		t.Fatal("repeat subscribe must create a new subscription")
	}
	// 非法 eventType → -32602。
	if _, err := call(t, svc, conn, "channel.subscribe", `{"eventType":"bogus"}`); err == nil {
		t.Fatal("bogus eventType must be rejected")
	}
	// 退订成功。
	if _, err := call(t, svc, conn, "channel.unsubscribe", `{"subscriptionId":"`+subID+`"}`); err != nil {
		t.Fatalf("unsubscribe: %v", err)
	}
	// 再退订 → SUBSCRIPTION_NOT_FOUND（幂等友好可重试）。
	_, err = call(t, svc, conn, "channel.unsubscribe", `{"subscriptionId":"`+subID+`"}`)
	rpcErr := errData(t, err)
	if rpcErr.Code != codeBusinessError || rpcErr.Data.Code != codeSubscriptionNotFound {
		t.Fatalf("expected SUBSCRIPTION_NOT_FOUND, got %+v", rpcErr)
	}
}

func TestInstallEventDeliveredToSubscriberOnly(t *testing.T) {
	svc, _ := newTestService(t, nil)
	sub := newTestConn(svc)
	other := newTestConn(svc)
	svc.hub.attach(sub)
	defer svc.hub.detach(sub)
	svc.hub.attach(other)
	defer svc.hub.detach(other)
	if _, err := doHello(t, svc, sub, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	raw, err := call(t, svc, sub, "channel.subscribe", `{"eventType":"install"}`)
	if err != nil {
		t.Fatal(err)
	}
	_ = raw.(map[string]any)["subscriptionId"].(string)

	evt := runtimeinstall.Event{Sequence: 1, TaskID: "install-task-1", Task: runtimeinstall.InstallTask{TaskID: "install-task-1", State: runtimeinstall.StateDownloading}}
	svc.hub.PublishInstall(evt)

	deadline := time.Now().Add(2 * time.Second)
	for len(pendingEvents(sub)) == 0 && time.Now().Before(deadline) {
		time.Sleep(10 * time.Millisecond)
	}
	events := pendingEvents(sub)
	if len(events) != 1 {
		t.Fatalf("subscriber must receive exactly 1 event, got %d", len(events))
	}
	if events[0].notify.Method != NotifyInstall {
		t.Fatalf("expected %s notification, got %s", NotifyInstall, events[0].notify.Method)
	}
	if !events[0].droppable {
		t.Fatal("downloading progress event must be droppable (intermediate)")
	}
	if len(pendingEvents(other)) != 0 {
		t.Fatalf("non-subscriber must not receive events, got %d", len(pendingEvents(other)))
	}
}

func TestBackpressureKeepsTerminalDropsIntermediate(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	svc.hub.attach(conn)
	defer svc.hub.detach(conn)
	svc.hub.subscribe(conn, EventTypeInstall, "")

	// 填满队列：中间进度事件（可丢）。
	for seq := 1; seq <= EventQueueLimit; seq++ {
		svc.hub.PublishInstall(runtimeinstall.Event{Sequence: uint64(seq), TaskID: "t", Task: runtimeinstall.InstallTask{TaskID: "t", State: runtimeinstall.StateDownloading}})
	}
	if len(pendingEvents(conn)) != EventQueueLimit {
		t.Fatalf("queue must be full, got %d", len(pendingEvents(conn)))
	}
	// 终态事件在满队时被保留（D-IPC-7：终态必达）。
	svc.hub.PublishInstall(runtimeinstall.Event{Sequence: 999, TaskID: "t", Task: runtimeinstall.InstallTask{TaskID: "t", State: runtimeinstall.StateComplete}})
	events := pendingEvents(conn)
	if len(events) != EventQueueLimit {
		t.Fatalf("terminal enqueue keeps cap: %d", len(events))
	}
	last := events[len(events)-1]
	if last.droppable {
		t.Fatal("terminal event must be at the tail and non-droppable")
	}
	// 再来一条中间进度事件：溢出 1 次，事件被丢弃，连接不断。
	svc.hub.PublishInstall(runtimeinstall.Event{Sequence: 1000, TaskID: "t", Task: runtimeinstall.InstallTask{TaskID: "t", State: runtimeinstall.StateDownloading}})
	if len(pendingEvents(conn)) != EventQueueLimit {
		t.Fatalf("intermediate overflow must be dropped, len=%d", len(pendingEvents(conn)))
	}
	select {
	case <-conn.closed:
		t.Fatal("single overflow must not disconnect")
	default:
	}
}

func TestOverflowThreeTimesDisconnects(t *testing.T) {
	svc, _ := newTestService(t, nil)
	conn := newTestConn(svc)
	conn.rwc = &nopRWC{closed: make(chan struct{})}
	svc.hub.attach(conn)
	defer svc.hub.detach(conn)
	svc.hub.subscribe(conn, EventTypeSettings, "")

	// 填满不可丢事件（settings 通知不可丢）。
	for i := 0; i < EventQueueLimit; i++ {
		svc.hub.PublishSettings(uint64(i + 1))
	}
	// 1 秒窗口内连续溢出 3 次 → 断开（D-IPC-7）。断开经 goroutine 触发，
	// 轮询等待。
	for i := 0; i < OverflowDisconnectCount; i++ {
		svc.hub.PublishSettings(10000 + uint64(i))
	}
	deadline := time.Now().Add(2 * time.Second)
	for {
		select {
		case <-conn.closed:
			return
		default:
		}
		if time.Now().After(deadline) {
			t.Fatal("3 overflows in window must disconnect the conn")
		}
		time.Sleep(10 * time.Millisecond)
	}
}
