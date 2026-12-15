package ipc

import (
	"fmt"
)

// HelloResult 是 service.hello 的返回（§4.4.2）：版本配对结论 + 实例
// 标识。compat 仅取 compatible|mismatch（ipc.compatResult）。
type HelloResult struct {
	ServiceVersion string       `json:"serviceVersion"`
	FrameProtocol  int          `json:"frameProtocol"`
	Compat         string       `json:"compat"`
	Instance       HelloInsight `json:"instance"`
}

type HelloInsight struct {
	StartedAt string `json:"startedAt"`
	PID       int    `json:"pid"`
}

// helloPayload 是 service.hello 的 params：clientKind/clientVersion 均必填。
type helloPayload struct {
	ClientKind    string `json:"clientKind"`
	ClientVersion string `json:"clientVersion"`
}

// handleHello 握手 + 版本配对（D-IPC-5）：
//   - 连接内仅一次：重复调用返回同结果，不重建状态；
//   - 版本不配对 → VERSION_MISMATCH 错误帧并关闭连接；
//   - 成功副作用：建立 ChannelConnection、引用计数 +1（INV-2）。
func (s *Service) handleHello(call *Call) (any, error) {
	conn := call.Conn
	if existing := conn.helloState(); existing != nil {
		return existing, nil
	}
	var p helloPayload
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !validClientKinds[p.ClientKind] {
		return nil, &RPCError{Code: codeInvalidParams, Message: "clientKind must be one of client|cli|tray|mcp", Data: &errorData{Code: codeInvalidRequest}}
	}
	if p.ClientVersion == "" {
		return nil, &RPCError{Code: codeInvalidParams, Message: "clientVersion required", Data: &errorData{Code: codeInvalidRequest}}
	}
	if p.ClientVersion != s.version {
		return nil, &RPCError{Code: codeBusinessError, Message: fmt.Sprintf("%s: client %s != service %s", codeVersionMismatch, p.ClientVersion, s.version), Data: &errorData{Code: codeVersionMismatch}}
	}
	result := &HelloResult{
		ServiceVersion: s.version,
		FrameProtocol:  FrameProtocol,
		Compat:         "compatible",
		Instance: HelloInsight{
			StartedAt: s.lifecycle.startedAt.UTC().Format(timeFormatRFC3339),
			PID:       osPID(),
		},
	}
	conn.attachHello(result, p.ClientKind, p.ClientVersion)
	s.debugf("conn %s handshaked: kind=%s version=%s", conn.id, p.ClientKind, p.ClientVersion)
	return result, nil
}

// service/channel 方法注册（§4.4.2）与其余处理器由 buildHandlers 汇总。
func (s *Service) handlePing(call *Call) (any, error) {
	var p struct{}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return map[string]string{"now": timeNow().UTC().Format(timeFormatRFC3339)}, nil
}

type subscribeResult struct {
	SubscriptionID string `json:"subscriptionId"`
}

// handleSubscribe 订阅事件通知（eventType=install|settings，topic 可空
// 预留按 taskId 过滤）。重复订阅同类型产生新订阅（§4.4.2）。
func (s *Service) handleSubscribe(call *Call) (any, error) {
	var p struct {
		EventType string `json:"eventType"`
		Topic     string `json:"topic"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	switch p.EventType {
	case EventTypeInstall, EventTypeSettings, EventTypeSSHConfirm:
	default:
		return nil, &RPCError{Code: codeInvalidParams, Message: "eventType must be install|settings|sshConfirm", Data: &errorData{Code: codeInvalidRequest}}
	}
	sub := s.hub.subscribe(call.Conn, p.EventType, p.Topic)
	return subscribeResult{SubscriptionID: sub.id}, nil
}

// handleUnsubscribe 退订；订阅不存在回 SUBSCRIPTION_NOT_FOUND（幂等友好）。
func (s *Service) handleUnsubscribe(call *Call) (any, error) {
	var p struct {
		SubscriptionID string `json:"subscriptionId"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !s.hub.unsubscribe(call.Conn, p.SubscriptionID) {
		return nil, &RPCError{Code: codeBusinessError, Message: codeSubscriptionNotFound + ": " + p.SubscriptionID, Data: &errorData{Code: codeSubscriptionNotFound}}
	}
	return map[string]any{}, nil
}
