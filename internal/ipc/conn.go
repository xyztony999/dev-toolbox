package ipc

import (
	"bufio"
	"context"
	"encoding/json"
	"io"
	"sync"
	"time"
)

// Conn 是一条通道连接（ChannelConnection 域内实体，§4.1）：断开即销毁。
// 每连接独立读循环；方法在独立 goroutine 并发执行、响应可乱序返回；
// 写出经单一 writer goroutine 串行化。
type Conn struct {
	svc *Service

	rwc io.ReadWriteCloser

	id string

	// writeCh 是 writer goroutine 的输入：响应帧与事件通知帧都经此处
	// 串行写出。cap 取响应缓冲（64）+事件队列（256），保证响应不与
	// 事件背压策略互相挤占。
	writeCh chan []byte

	ctx    context.Context
	cancel context.CancelFunc

	mu sync.Mutex
	// hello 保存握手结果（service.hello 成功后非 nil）；未握手为 nil。
	hello         *HelloResult
	clientKind    string
	clientVersion string

	// lastSeen 是最后一帧到达时刻（保活判死依据，D-IPC-6）。
	lastSeenMu sync.Mutex
	lastSeen   time.Time

	subsMu  sync.Mutex
	subs    map[string]subscription
	nextSub int

	// events 是事件队列（cap=EventQueueLimit，D-IPC-7）；由 hub 生产、
	// pump goroutine 消费转发到 writeCh。
	events       []outboundEvent
	eventsMu     sync.Mutex
	eventsNotify chan struct{}
	overflowAt   []time.Time

	closeOnce sync.Once
	closed    chan struct{}
}

type outboundEvent struct {
	notify Notification
	// droppable 为 true 表示带 sequence 的中间进度事件，背压下允许丢弃
	// （D-IPC-7）；终态事件与 settings 事件不可丢。
	droppable bool
}

type subscription struct {
	id        string
	eventType string
	topic     string
	createdAt time.Time
}

// 事件类型（ipc.eventType，§4.5）。
const (
	EventTypeInstall    = "install"
	EventTypeSettings   = "settings"
	EventTypeSSHConfirm = "sshConfirm"
)

// clientKind 枚举（ipc.clientKind）。mcp 是 ssh-access 增加的本机桥，原值不改义。
var validClientKinds = map[string]bool{"client": true, "cli": true, "tray": true, "mcp": true}

func newConn(svc *Service, id string, rwc io.ReadWriteCloser) *Conn {
	ctx, cancel := context.WithCancel(svc.baseCtx)
	c := &Conn{
		svc:          svc,
		rwc:          rwc,
		id:           id,
		writeCh:      make(chan []byte, 64+EventQueueLimit),
		ctx:          ctx,
		cancel:       cancel,
		subs:         map[string]subscription{},
		eventsNotify: make(chan struct{}, 1),
		closed:       make(chan struct{}),
	}
	c.touch()
	go c.writeLoop()
	go c.eventPump()
	go c.keepaliveWatch()
	return c
}

func (c *Conn) touch() {
	c.lastSeenMu.Lock()
	c.lastSeen = time.Now()
	c.lastSeenMu.Unlock()
}

func (c *Conn) idle() time.Duration {
	c.lastSeenMu.Lock()
	defer c.lastSeenMu.Unlock()
	return time.Since(c.lastSeen)
}

// ClientKind 返回握手登记的调用方。未握手时为空。
func (c *Conn) ClientKind() string {
	c.mu.Lock()
	defer c.mu.Unlock()
	return c.clientKind
}

// helloState 返回握手结果；未握手返回 nil（INV-5 判定依据）。
func (c *Conn) helloState() *HelloResult {
	c.mu.Lock()
	defer c.mu.Unlock()
	return c.hello
}

// attachHello 登记握手结果并递增连接引用计数（INV-2）。
func (c *Conn) attachHello(result *HelloResult, kind, version string) {
	c.mu.Lock()
	c.hello = result
	c.clientKind = kind
	c.clientVersion = version
	c.mu.Unlock()
	c.svc.lifecycle.connActivated()
}

// writeLoop 单一写出方：逐帧写 NDJSON（JSON + '\n'）。写出失败即断开。
// 连接关闭后排空已入队帧再退出——保证 VERSION_MISMATCH / FRAME_TOO_LARGE
// 等错误帧与终态事件尽力送达（D-IPC-5/D-IPC-7）。
func (c *Conn) writeLoop() {
	for {
		select {
		case <-c.closed:
			for {
				select {
				case frame := <-c.writeCh:
					_, _ = c.rwc.Write(frame)
				default:
					return
				}
			}
		case frame := <-c.writeCh:
			if _, err := c.rwc.Write(frame); err != nil {
				c.closeBy("write-failed")
				return
			}
		}
	}
}

// sendResponse 序列化并投递响应帧；ctx 取消（连接已断）时不阻塞。
func (c *Conn) sendResponse(resp *Response) {
	frame, err := json.Marshal(resp)
	if err != nil {
		frame, _ = json.Marshal(&Response{JSONRPC: "2.0", ID: resp.ID, Error: &RPCError{Code: codeInternalError, Message: "response marshal failed", Data: &errorData{Code: codeOperationFailed}}})
	}
	frame = append(frame, '\n')
	select {
	case <-c.closed:
	case c.writeCh <- frame:
	case <-c.ctx.Done():
	}
}

// mustResult 把处理器结果序列化为响应 result 字段；nil 显式落为 null
// （契约中 app.open / git.credentialSet 等方法 result=null）。
func mustResult(result any) json.RawMessage {
	raw, err := json.Marshal(result)
	if err != nil {
		return json.RawMessage("null")
	}
	return raw
}

// eventPump 把事件队列内容按序转发到 writer。生产端由 hub 驱动。
func (c *Conn) eventPump() {
	for {
		select {
		case <-c.closed:
			return
		case <-c.ctx.Done():
			return
		case <-c.eventsNotify:
			for {
				c.eventsMu.Lock()
				if len(c.events) == 0 {
					c.eventsMu.Unlock()
					break
				}
				ev := c.events[0]
				c.events = c.events[1:]
				c.eventsMu.Unlock()
				frame, err := json.Marshal(ev.notify)
				if err != nil {
					continue
				}
				frame = append(frame, '\n')
				select {
				case c.writeCh <- frame:
				case <-c.closed:
					return
				case <-c.ctx.Done():
					return
				}
			}
		}
	}
}

// enqueueEvent 按 D-IPC-7 入队：队列满时保留终态/不可丢事件——先丢弃队内
// 带序号的中间进度事件腾位；1 秒窗口内连续溢出 3 次断开该连接。
func (c *Conn) enqueueEvent(ev outboundEvent) bool {
	c.eventsMu.Lock()
	defer c.eventsMu.Unlock()
	if len(c.events) >= EventQueueLimit {
		now := time.Now()
		c.overflowAt = append(c.overflowAt, now)
		// 只保留窗口内的溢出记录。
		kept := c.overflowAt[:0]
		overflows := 0
		for _, at := range c.overflowAt {
			if now.Sub(at) <= OverflowDisconnectWindow {
				kept = append(kept, at)
				overflows++
			}
		}
		c.overflowAt = kept
		if overflows >= OverflowDisconnectCount {
			go c.closeBy("event-overflow")
			return false
		}
		if ev.droppable {
			return false // 中间进度事件允许丢弃（sequence 供消费方去重）
		}
		// 终态/不可丢事件：丢弃最旧的中间进度事件腾位。
		for i := range c.events {
			if c.events[i].droppable {
				c.events = append(c.events[:i], c.events[i+1:]...)
				break
			}
		}
		if len(c.events) >= EventQueueLimit {
			// 队列已全为不可丢事件：仍保留该事件（终态在连接存活期必达，
			// §4.5），队列短暂越过上限；持续不可消费由溢出断开兜底。
			c.events = append(c.events, ev)
			c.signalPump()
			return true
		}
	}
	c.events = append(c.events, ev)
	c.signalPump()
	return true
}

func (c *Conn) signalPump() {
	select {
	case c.eventsNotify <- struct{}{}:
	default:
	}
}

// keepaliveWatch 判死看门狗：对任一连接 45s 无任何帧断开（D-IPC-6）。
func (c *Conn) keepaliveWatch() {
	ticker := time.NewTicker(time.Second)
	defer ticker.Stop()
	for {
		select {
		case <-c.closed:
			return
		case <-ticker.C:
			if c.idle() > c.svc.opts.KeepAliveTimeout {
				c.closeBy("keepalive-timeout")
				return
			}
		}
	}
}

// closeBy 幂等关闭：连接断开即销毁——退订、引用计数-1、关闭读写端。
// 断开期间事件不补发（ipc.connectionState → disconnected，§4.2）。
// 句柄延迟短宽限关闭：writer 先把已入队帧（错误帧/终态事件）排空写出
// （对端仍在连接的关闭路径，如 VERSION_MISMATCH/FRAME_TOO_LARGE）。
func (c *Conn) closeBy(reason string) {
	c.closeOnce.Do(func() {
		c.svc.debugf("conn %s closed: %s", c.id, reason)
		if c.helloState() != nil {
			c.svc.lifecycle.connReleased()
		}
		c.svc.hub.detach(c)
		c.cancel()
		close(c.closed)
		time.AfterFunc(connFlushGrace, func() { _ = c.rwc.Close() })
	})
}

// hangup 在对端已断开（EOF）时使用：立即断开管道实例，避免新客户端
// 在宽限窗口内静默重连到已无读循环的实例；再走 closeBy 销毁。
func (c *Conn) hangup(reason string) {
	if d, ok := c.rwc.(pipeDisconnecter); ok {
		_ = d.Disconnect()
	}
	c.closeBy(reason)
}

// connFlushGrace 是关闭前给 writer 的排空宽限。
const connFlushGrace = 100 * time.Millisecond

// readFrames 是连接读循环：NDJSON 逐帧读取；超限帧回 FRAME_TOO_LARGE 后
// 断开该连接（D-IPC-1）。EOF/写错即退出。每收到任意帧刷新保活时钟。
func (c *Conn) readFrames() {
	reader := bufio.NewReaderSize(c.rwc, 64*1024)
	for {
		line, err := readLineLimited(reader)
		if err == errFrameTooLarge {
			c.sendResponse(&Response{JSONRPC: "2.0", Error: &RPCError{Code: codeBusinessError, Message: errFrameTooLarge.Error(), Data: &errorData{Code: codeFrameTooLarge}}})
			c.closeBy("frame-too-large")
			return
		}
		if err != nil {
			// EOF/读错：对端已不在，立即断开实例防重连竞态（hangup）。
			c.hangup("read-failed")
			return
		}
		c.touch()
		if len(line) == 0 {
			continue
		}
		if !c.handleFrame(line) {
			return
		}
	}
}

// readLineLimited 读取一行（含长度上限）；超限则排空该行后返回
// errFrameTooLarge。
func readLineLimited(reader *bufio.Reader) ([]byte, error) {
	var buf []byte
	for {
		chunk, err := reader.ReadSlice('\n')
		if err == bufio.ErrBufferFull {
			buf = append(buf, chunk...)
			if len(buf) > MaxFrameBytes {
				// 排空当前行剩余字节，保持字节流边界清晰。
				for err == bufio.ErrBufferFull {
					chunk, err = reader.ReadSlice('\n')
				}
				return nil, errFrameTooLarge
			}
			continue
		}
		if err != nil {
			if err == io.EOF && len(buf)+len(chunk) > 0 {
				// 半帧 EOF 视为断开（不补发、不解析残帧）。
				return nil, io.EOF
			}
			return nil, err
		}
		buf = append(buf, chunk...)
		if len(buf) > MaxFrameBytes+1 {
			return nil, errFrameTooLarge
		}
		return trimEOL(buf), nil
	}
}

func trimEOL(line []byte) []byte {
	for len(line) > 0 && (line[len(line)-1] == '\n' || line[len(line)-1] == '\r') {
		line = line[:len(line)-1]
	}
	return line
}

// handleFrame 解析并处理一条请求帧；返回 false 表示连接应关闭
// （VERSION_MISMATCH）。
func (c *Conn) handleFrame(line []byte) bool {
	var req Request
	if err := json.Unmarshal(line, &req); err != nil {
		c.sendResponse(&Response{JSONRPC: "2.0", ID: json.RawMessage("null"), Error: &RPCError{Code: codeParseError, Message: "parse error: " + err.Error(), Data: &errorData{Code: codeInvalidRequest}}})
		return true
	}
	invalid := func(message string) {
		c.sendResponse(&Response{JSONRPC: "2.0", ID: json.RawMessage("null"), Error: &RPCError{Code: codeInvalidFrame, Message: message, Data: &errorData{Code: codeInvalidRequest}}})
	}
	if req.JSONRPC != "2.0" || req.Method == "" {
		invalid("not a JSON-RPC 2.0 request")
		return true
	}
	id, ok := requestID(req.ID)
	if !ok {
		invalid("request id must be a string of 1..128 characters")
		return true
	}
	// 方法在独立 goroutine 并发执行；hello 的顺序校验在 dispatch 内完成。
	call := &Call{Service: c.svc, Conn: c, Ctx: c.ctx, Params: req.Params}
	go func() {
		result, err := c.svc.dispatch(call, req.Method)
		if err != nil {
			rpcErr := toRPCError(err)
			c.sendResponse(&Response{JSONRPC: "2.0", ID: mustResult(id), Error: rpcErr})
			if rpcErr.Data != nil && rpcErr.Data.Code == codeVersionMismatch {
				// 版本不配对：错误帧后关闭连接（D-IPC-5），客户端呈现
				// 阻断页（PRD FR-P04-05）。
				c.closeBy("version-mismatch")
			}
			return
		}
		c.sendResponse(&Response{JSONRPC: "2.0", ID: mustResult(id), Result: mustResult(result)})
	}()
	return true
}
