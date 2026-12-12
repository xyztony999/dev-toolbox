package ipc

// 传输层平台抽象（GC-02：OS 差异经小型适配器隔离）。
//
// listener / dialPipe 的平台具现：pipe_windows.go（命名管道）、
// sock_unix.go（Unix domain socket，D-LNX-1~9）、pipe_other.go（其余
// 平台桩）。本文件只放**跨平台共有**的接口与约束，不含任何平台分支。

import "io"

// listener 是端点监听器的平台抽象：阻塞接受一条客户端连接；停机后返回
// 错误。Windows 为命名管道实例，Linux 为 UnixListener。
type listener interface {
	// Accept 阻塞接受一条客户端连接；停机后返回错误。
	Accept() (io.ReadWriteCloser, error)
	// Close 关闭监听端（已排队未 Accept 的连接一并释放）。
	Close() error
}

// pipeDisconnecter 是连接的可选增强接口：Windows 命名管道实例支持
// Disconnect（服务端主动断开该连接而不关闭句柄）；Unix socket 无对应
// 概念（断开即 Close，conn.go 的 hangup 路径经读循环 EOF 等价实现，
// 见 D-LNX-6）。conn.go 在所有平台上引用本接口，故声明于此。
type pipeDisconnecter interface {
	Disconnect() error
}

// endpointDescriber：监听端可自述真实端点（Windows=管道名，Linux=socket 路径）。
// 仅供诊断日志与错误消息使用（D-LNX-2）。
type endpointDescriber interface {
	Endpoint() string
}
