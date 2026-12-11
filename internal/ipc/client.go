package ipc

import (
	"bufio"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"sync"
	"time"
)

// Client 是服务端接入序列的参考实现（§5.1：connect → service.hello →
// 业务方法/channel.subscribe → service.ping 保活 → 断开）。测试与未来
// CLI/托盘接入共用。
type Client struct {
	rwc io.ReadWriteCloser
	ID  string

	mu       sync.Mutex
	nextSeq  int
	inflight map[string]chan clientReply
	notify   chan Notification
	closed   chan struct{}
}

type clientReply struct {
	result json.RawMessage
	err    *RPCError
}

// Dial 建立管道连接并完成握手；版本不配对返回 VERSION_MISMATCH 错误。
// 接入序列允许重试（ADR-010：连接失败重试/轮询就绪）——若握手期间
// 连接被服务端断开（如重连竞态），在 timeout 内重拨。
func Dial(ctx context.Context, pipeName string, timeout time.Duration, clientKind, clientVersion string) (*Client, *HelloResult, error) {
	deadline := time.Now().Add(timeout)
	for {
		rwc, err := dialPipe(pipeName, time.Until(deadline))
		if err != nil {
			return nil, nil, err
		}
		c := &Client{
			rwc:      rwc,
			ID:       "cli",
			inflight: map[string]chan clientReply{},
			notify:   make(chan Notification, 16),
			closed:   make(chan struct{}),
		}
		go c.readLoop()
		raw, err := c.Call(ctx, "service.hello", map[string]string{"clientKind": clientKind, "clientVersion": clientVersion})
		if err == nil {
			var hello HelloResult
			if err := json.Unmarshal(raw, &hello); err != nil {
				_ = c.Close()
				return nil, nil, err
			}
			return c, &hello, nil
		}
		_ = c.Close()
		// 业务性握手失败（版本配对等带稳定码的 RPC 错误）不重试。
		if _, isRPC := err.(*RPCError); isRPC {
			return nil, nil, err
		}
		if time.Now().After(deadline) {
			return nil, nil, err
		}
		time.Sleep(50 * time.Millisecond)
	}
}

// Call 发送一个请求并等待按 id 匹配的响应；事件通知投递到 Notifications。
func (c *Client) Call(ctx context.Context, method string, params any) (json.RawMessage, error) {
	c.mu.Lock()
	c.nextSeq++
	id := fmt.Sprintf("req-%d", c.nextSeq)
	ch := make(chan clientReply, 1)
	c.inflight[id] = ch
	c.mu.Unlock()
	defer func() {
		c.mu.Lock()
		delete(c.inflight, id)
		c.mu.Unlock()
	}()

	frame, err := json.Marshal(map[string]any{"jsonrpc": "2.0", "id": id, "method": method, "params": params})
	if err != nil {
		return nil, err
	}
	frame = append(frame, '\n')
	if _, err := c.rwc.Write(frame); err != nil {
		return nil, err
	}
	select {
	case <-ctx.Done():
		return nil, ctx.Err()
	case <-c.closed:
		return nil, io.ErrClosedPipe
	case reply := <-ch:
		if reply.err != nil {
			return nil, reply.err
		}
		return reply.result, nil
	}
}

// Notifications 返回通知流（event.install / event.settings）。
func (c *Client) Notifications() <-chan Notification { return c.notify }

// Close 断开连接（触发服务端连接销毁与引用计数释放）。
func (c *Client) Close() error {
	select {
	case <-c.closed:
		return nil
	default:
		close(c.closed)
	}
	return c.rwc.Close()
}

func (c *Client) readLoop() {
	reader := bufio.NewReaderSize(c.rwc, 64*1024)
	for {
		line, err := reader.ReadString('\n')
		if err != nil {
			c.failAll(err)
			return
		}
		var frame struct {
			ID     *string         `json:"id"`
			Method string          `json:"method"`
			Params json.RawMessage `json:"params"`
			Result json.RawMessage `json:"result"`
			Error  *RPCError       `json:"error"`
		}
		if err := json.Unmarshal([]byte(line), &frame); err != nil {
			continue
		}
		if frame.ID == nil {
			if frame.Method != "" {
				select {
				case c.notify <- Notification{JSONRPC: "2.0", Method: frame.Method, Params: frame.Params}:
				default:
				}
			}
			continue
		}
		c.mu.Lock()
		ch := c.inflight[*frame.ID]
		c.mu.Unlock()
		if ch == nil {
			continue
		}
		ch <- clientReply{result: frame.Result, err: frame.Error}
	}
}

func (c *Client) failAll(err error) {
	_ = err
	c.mu.Lock()
	defer c.mu.Unlock()
	for id, ch := range c.inflight {
		_ = id
		select {
		case ch <- clientReply{err: &RPCError{Code: codeInternalError, Message: "connection closed", Data: &errorData{Code: codeOperationFailed}}}:
		default:
		}
	}
}
