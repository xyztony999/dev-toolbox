// Package ipc 实现客户端框架的命名管道 JSON-RPC 服务基座（契约：
// workspace/02-detailed/api/client-framework/api-client-framework.md，
// D1 application-arch.md P-04 / ADR-010）。
//
// 层次纪律（GC-01/GC-02）：本包不依赖任何 GUI/WebView 运行库；Windows
// 命名管道经 x/sys/windows 适配器隔离（pipe_windows.go，非 Windows 构建为
// 编译期桩）。业务规则全部在 internal/* 各业务服务层，本包只做传输、
// 方法路由、事件通知与生命周期。
package ipc

import (
	"encoding/json"
	"errors"
	"fmt"
	"strings"
	"time"
)

// 契约常量（§3.4 配置项）：均为编译期常量，无用户可改配置文件。
const (
	// PipeName 固定管道名（D-IPC-1）。单实例互斥即以「首实例语义创建该
	// 管道」实现（D-IPC-10 / INV-1）。
	PipeName = `\\.\pipe\dev-toolbox`

	// FrameProtocol 帧协议版本（D-IPC-5；随契约 MAJOR 演进）。
	FrameProtocol = 1

	// MaxFrameBytes 单帧上限 8MB，超限回错误帧并断开该连接（D-IPC-1）。
	MaxFrameBytes = 8 << 20

	// EventQueueLimit 每连接事件队列上限（D-IPC-7）。
	EventQueueLimit = 256

	// OverflowDisconnectWindow / OverflowDisconnectCount：1 秒窗口内连续
	// 溢出 3 次断开该连接（D-IPC-7）。
	OverflowDisconnectWindow = time.Second
	OverflowDisconnectCount  = 3

	// KeepAliveTimeout 服务端对任一连接 45s 无任何帧判死并断开（D-IPC-6）。
	KeepAliveTimeout = 45 * time.Second

	// IdleGrace 全部出口断开后的空闲宽限期（§4.2 / PRD §10 规则 8）。
	IdleGrace = 30 * time.Second

	// ServiceVersion 服务版本，与 app.info 的 version 同源。
	// service.hello 以 clientVersion 与该值配对（D-IPC-5），app.checkUpdate 也拿它比较最新正式版。
	// 发版前与两端客户端的版本常量一起改（docs/RELEASING.md §五第 0 步，共五处）。
	ServiceVersion = "0.2.2"
)

// 服务实例生命周期状态（ipc.lifecycleState，§4.2 状态机）。
const (
	LifecycleStarting    = "starting"
	LifecycleReady       = "ready"
	LifecycleIdleExiting = "idle-exiting"
	LifecycleStopped     = "stopped"
)

// JSON-RPC 2.0 保留数值码（§3.1）；业务错误一律 -32000 + data.code 稳定码。
const (
	codeParseError     = -32700
	codeInvalidFrame   = -32600
	codeMethodNotFound = -32601
	codeInvalidParams  = -32602
	codeInternalError  = -32603
	codeBusinessError  = -32000
)

// 通道层稳定码（§3.4 本契约定义）。继承码由各业务包所有，本包只取
// 错误消息首 token（D-IPC-4，沿承 failed() 机制 desktop.go:1108-1114）。
const (
	codeVersionMismatch      = "VERSION_MISMATCH"
	codeAccessDenied         = "ACCESS_DENIED"
	codeHelloRequired        = "HELLO_REQUIRED"
	codeSubscriptionNotFound = "SUBSCRIPTION_NOT_FOUND"
	codeFrameTooLarge        = "FRAME_TOO_LARGE"
	codeOperationNotAllowed  = "OPERATION_NOT_ALLOWED"
	codeInvalidRequest       = "INVALID_REQUEST"
	codeConfirmationRequired = "CONFIRMATION_REQUIRED"
	codeOperationFailed      = "OPERATION_FAILED"
	codeKeygenProfileWrite   = "GIT_KEYGEN_PROFILE_WRITE_FAILED"
)

// Request 客户端→服务端帧（NDJSON，UTF-8，每行一条 JSON-RPC 2.0 消息）。
// id 仅接受字符串（1..128 字符，沿承 desktop.go:160 校验）；数字 id 或
// 缺失 id 的帧视为无效帧（-32600；契约全部方法均为调用，客户端→服务端
// 通知未定义）。
type Request struct {
	JSONRPC string          `json:"jsonrpc"`
	ID      json.RawMessage `json:"id"`
	Method  string          `json:"method"`
	Params  json.RawMessage `json:"params,omitempty"`
}

// requestID 校验并取出字符串 id（D-IPC-3：1..128 字符）。
func requestID(raw json.RawMessage) (string, bool) {
	var id string
	if len(raw) == 0 || json.Unmarshal(raw, &id) != nil {
		return "", false
	}
	if len(id) == 0 || len(id) > 128 {
		return "", false
	}
	return id, true
}

// errorData 承载稳定码与可选部分结果（D-IPC-4）。
type errorData struct {
	Code    string `json:"code"`
	Partial any    `json:"partial,omitempty"`
}

// RPCError JSON-RPC error 对象：{code, message, data}。
type RPCError struct {
	Code    int        `json:"code"`
	Message string     `json:"message"`
	Data    *errorData `json:"data,omitempty"`
}

func (e *RPCError) Error() string {
	if e == nil {
		return ""
	}
	return e.Message
}

// Response 服务端→客户端响应帧。成功 result=原 data（可为 null，如
// app.open / git.credentialSet 的 result:null）；失败 error 按上表。
type Response struct {
	JSONRPC string          `json:"jsonrpc"`
	ID      json.RawMessage `json:"id,omitempty"`
	Result  json.RawMessage `json:"result,omitempty"`
	Error   *RPCError       `json:"error,omitempty"`
}

// Notification 服务→客户端通知帧（无 id，§4.5；须订阅）。params 预序列化
// （event.install=runtimeinstall.Event；event.settings={revision}）。
type Notification struct {
	JSONRPC string          `json:"jsonrpc"`
	Method  string          `json:"method"`
	Params  json.RawMessage `json:"params"`
}

// 事件通知方法名（§4.5，仅此两个）。
const (
	NotifyInstall    = "event.install"
	NotifySettings   = "event.settings"
	NotifySSHConfirm = "event.sshConfirm"
)

// PartialError 部分失败：业务已产出部分结果但整体失败。经
// error.data.partial 携带（D-IPC-4；沿承 desktop.go:858-864 的 ok:false
// 且 data 并存形态）。稳定码取自底层错误消息首 token。
type PartialError struct {
	// Partial 是随错误帧下发的部分结果对象。
	Partial any
	// Err 是携带稳定码首 token 的底层错误。
	Err error
}

func (e *PartialError) Error() string { return e.Err.Error() }
func (e *PartialError) Unwrap() error { return e.Err }

// stableCode 取错误消息首 token 作为稳定业务码（D-IPC-4）；空消息回退
// OPERATION_FAILED（沿承 desktop.go:1108-1114 failed()）。
func stableCode(err error) string {
	if err == nil {
		return codeOperationFailed
	}
	fields := strings.Fields(err.Error())
	if len(fields) == 0 || fields[0] == "" {
		return codeOperationFailed
	}
	return fields[0]
}

// toRPCError 把处理器错误映射为 JSON-RPC error 对象：
//   - *RPCError 原样（通道层已构造完整形态）；
//   - *PartialError → -32000 + data.code 稳定码 + data.partial 部分结果；
//   - 其他业务错误 → -32000 + data.code=首 token；
//   - OPERATION_NOT_ALLOWED 映射 -32601 语义（§3.4 兼容沿承）。
func toRPCError(err error) *RPCError {
	if err == nil {
		return nil
	}
	var rpcErr *RPCError
	if errors.As(err, &rpcErr) {
		return rpcErr
	}
	if stable := stableCode(err); stable == codeOperationNotAllowed {
		return &RPCError{Code: codeMethodNotFound, Message: err.Error(), Data: &errorData{Code: stable}}
	}
	var partial *PartialError
	if errors.As(err, &partial) {
		return &RPCError{Code: codeBusinessError, Message: partial.Error(), Data: &errorData{Code: stableCode(partial.Err), Partial: partial.Partial}}
	}
	return &RPCError{Code: codeBusinessError, Message: err.Error(), Data: &errorData{Code: stableCode(err)}}
}

// errFrameTooLarge 是读循环内部信号：单帧超限，回 FRAME_TOO_LARGE 后断开。
var errFrameTooLarge = errors.New("frame exceeds " + fmt.Sprint(MaxFrameBytes) + " bytes")
