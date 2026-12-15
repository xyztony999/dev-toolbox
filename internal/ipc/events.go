package ipc

import (
	"crypto/rand"
	"encoding/hex"
	"encoding/json"
	"sync"

	"dev-toolbox/internal/runtimeinstall"
)

// Hub 是订阅管理器（§4.1 领域服务）：维护每连接的 EventSubscription
// 集合，向订阅了对应 eventType 的连接推送通知。退订即销毁订阅实体；
// 连接断开时全部订阅随之销毁。
type Hub struct {
	mu    sync.Mutex
	conns map[string]*Conn
}

func newHub() *Hub {
	return &Hub{conns: map[string]*Conn{}}
}

func (h *Hub) attach(c *Conn) {
	h.mu.Lock()
	h.conns[c.id] = c
	h.mu.Unlock()
}

func (h *Hub) detach(c *Conn) {
	h.mu.Lock()
	delete(h.conns, c.id)
	h.mu.Unlock()
	c.subsMu.Lock()
	c.subs = map[string]subscription{}
	c.subsMu.Unlock()
}

// subscribe 登记订阅；重复订阅同类型产生新订阅（客户端负责退订，§4.4.2）。
func (h *Hub) subscribe(c *Conn, eventType, topic string) subscription {
	id := newSubscriptionID()
	sub := subscription{id: id, eventType: eventType, topic: topic, createdAt: timeNow()}
	c.subsMu.Lock()
	c.subs[id] = sub
	c.subsMu.Unlock()
	return sub
}

// unsubscribe 移除订阅；不存在返回 false（→ SUBSCRIPTION_NOT_FOUND，
// 幂等友好：客户端可安全重试）。
func (h *Hub) unsubscribe(c *Conn, subscriptionID string) bool {
	c.subsMu.Lock()
	defer c.subsMu.Unlock()
	if _, ok := c.subs[subscriptionID]; !ok {
		return false
	}
	delete(c.subs, subscriptionID)
	return true
}

// PublishInstall 推送 event.install（params=runtimeinstall.Event，§4.5）。
// 终态事件（complete/failed/cancelled/partial）在连接存活期必达；带
// sequence 的中间进度事件在背压下允许丢弃。发布方回调必须快速非阻塞
// （runtimeinstall.Manager.SetSink 纪律）。
func (h *Hub) PublishInstall(evt runtimeinstall.Event) {
	params := mustResult(evt)
	droppable := !isTerminalTaskState(evt.Task.State)
	h.deliver(EventTypeInstall, outboundEvent{
		notify:    Notification{JSONRPC: "2.0", Method: NotifyInstall, Params: json.RawMessage(params)},
		droppable: droppable,
	})
}

// PublishSettings 推送 event.settings（params={revision}）：设置变更提示，
// 客户端重拉 settings.get（FR-P02-03 多出口同步）。不可丢。
func (h *Hub) PublishSettings(revision uint64) {
	params := mustResult(map[string]any{"revision": revision})
	h.deliver(EventTypeSettings, outboundEvent{
		notify:    Notification{JSONRPC: "2.0", Method: NotifySettings, Params: json.RawMessage(params)},
		droppable: false,
	})
}

// HasClientSubscriber 报告是否有桌面连接（clientKind=client）订阅了该事件。
// CLI 与 MCP 订阅不算桌面。
func (h *Hub) HasClientSubscriber(eventType string) bool {
	h.mu.Lock()
	targets := make([]*Conn, 0, len(h.conns))
	for _, conn := range h.conns {
		targets = append(targets, conn)
	}
	h.mu.Unlock()
	for _, conn := range targets {
		if conn.ClientKind() != "client" {
			continue
		}
		conn.subsMu.Lock()
		matched := false
		for _, sub := range conn.subs {
			if sub.eventType == eventType {
				matched = true
				break
			}
		}
		conn.subsMu.Unlock()
		if matched {
			return true
		}
	}
	return false
}

// PublishSSHConfirm 推送 event.sshConfirm。这是确认请求，不是进度流：
// 无 sequence，背压下不可丢。载荷只有别名、操作、命令或路径和截止时间。
func (h *Hub) PublishSSHConfirm(params any) {
	h.deliver(EventTypeSSHConfirm, outboundEvent{
		notify:    Notification{JSONRPC: "2.0", Method: NotifySSHConfirm, Params: mustResult(params)},
		droppable: false,
	})
}

func (h *Hub) deliver(eventType string, ev outboundEvent) {
	h.mu.Lock()
	targets := make([]*Conn, 0, len(h.conns))
	for _, c := range h.conns {
		targets = append(targets, c)
	}
	h.mu.Unlock()
	for _, c := range targets {
		c.subsMu.Lock()
		matched := false
		for _, sub := range c.subs {
			if sub.eventType == eventType {
				matched = true
				break
			}
		}
		c.subsMu.Unlock()
		if matched {
			c.enqueueEvent(ev)
		}
	}
}

// isTerminalTaskState 判定安装任务终态（plan.go State* 终值）。
func isTerminalTaskState(state string) bool {
	switch state {
	case runtimeinstall.StateComplete, runtimeinstall.StateFailed, runtimeinstall.StateCancelled, runtimeinstall.StatePartial:
		return true
	}
	return false
}

func newSubscriptionID() string {
	raw := make([]byte, 12)
	if _, err := rand.Read(raw); err != nil {
		return "sub-000000000000"
	}
	return "sub-" + hex.EncodeToString(raw)
}
