package ipc

import (
	"context"
	"encoding/json"
)

// Call 是一次方法调用的处理器上下文：params 原始 JSON、调用所在连接与
// 服务实例。处理器只面向本结构编程，不感知管道帧细节（GC-01）。
type Call struct {
	Service *Service
	Conn    *Conn
	Ctx     context.Context
	Params  json.RawMessage
}

// Handler 方法处理器：返回 (result, error)。业务错误经 toRPCError 映射。
type Handler func(call *Call) (any, error)

// decodeParams 把 params 解到目标结构；失败按 -32602/INVALID_REQUEST
// 回（§3.1 参数无效保留码）。
func decodeParams(params json.RawMessage, target any) error {
	// params 为空对象视为零值入参（继承桥接 payload 缺省语义）。
	if len(params) == 0 || string(params) == "null" {
		params = []byte("{}")
	}
	if err := json.Unmarshal(params, target); err != nil {
		return &RPCError{Code: codeInvalidParams, Message: "invalid params: " + err.Error(), Data: &errorData{Code: codeInvalidRequest}}
	}
	return nil
}

// dispatch 校验顺序约束并路由方法：
//   - service.hello 必须为连接后第一帧（D-IPC-5）；未握手调用其他方法
//     回 HELLO_REQUIRED（INV-5）；
//   - 未知方法回 -32601 语义（data.code=OPERATION_NOT_ALLOWED，§3.4）。
//
// 处理器在调用方 goroutine 并发执行（响应可乱序返回，按 id 匹配，§3.1）。
func (s *Service) dispatch(call *Call, method string) (any, error) {
	if method == "service.hello" {
		return s.handleHello(call)
	}
	if call.Conn.helloState() == nil {
		return nil, &RPCError{Code: codeBusinessError, Message: codeHelloRequired + ": call service.hello first", Data: &errorData{Code: codeHelloRequired}}
	}
	handler, ok := s.handlers[method]
	if !ok {
		return nil, &RPCError{Code: codeMethodNotFound, Message: "unknown method: " + method, Data: &errorData{Code: codeOperationNotAllowed}}
	}
	return handler(call)
}

// operationNotAllowed 是显式构造未知方法错误的帮助函数（测试用）。
func operationNotAllowed(method string) error {
	return &RPCError{Code: codeMethodNotFound, Message: "unknown method: " + method, Data: &errorData{Code: codeOperationNotAllowed}}
}
