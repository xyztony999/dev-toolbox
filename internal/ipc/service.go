package ipc

import (
	"context"
	"io"
	"log"
	"os"
	"sync"
	"time"

	"dev-toolbox/internal/sshaccess"
	"dev-toolbox/internal/updatecheck"
)

// SessionTracker 追踪由服务进程启动的会话终端子进程（INV-3：会话优先）。
// 平台实现见 tracker_windows.go / tracker_other.go；测试可注入替身
// （GC-04 依赖注入点）。
type SessionTracker interface {
	// Track 登记 pid 并在其退出时回调 onEnd。返回后服务立即视为该
	// 会话活跃。
	Track(pid int, onEnd func())
}

// Options 汇总服务基座的可注入依赖与常量缺省（GC-04 可测试注入点）。
// 零值即为契约缺省：固定管道名、45s 保活、30s 空闲宽限、版本配对。
type Options struct {
	// PipeName 覆盖管道名；仅测试与未来多实例实验用，生产留空使用
	// PipeName 常量（D-IPC-1）。
	PipeName string

	// ServiceVersion 服务版本（service.hello 配对值）；留空用
	// ServiceVersion 常量。
	ServiceVersion string

	// UpdateBaseURL 覆盖检查更新的出站 base URL（§4.4.2b 可注入点）。
	// 仅测试注入——指向本地测试服务器，不访问真实网络；生产留空用
	// updatecheck.ReleaseURL 常量（§3.4：发布源不做用户配置）。
	UpdateBaseURL string

	// KeepAliveTimeout 判死阈值（D-IPC-6）；留空用 45s 常量。测试可调短。
	KeepAliveTimeout time.Duration

	// IdleGrace 空闲宽限（§4.2）；留空用 30s 常量。测试可调短。
	IdleGrace time.Duration

	// SessionTracker 注入会话追踪器；留空用平台实现。
	SessionTracker SessionTracker

	// DebugLog 覆盖诊断输出（默认 stderr，仅写生命周期摘要，不含帧
	// 载荷——INV-4：凭据与敏感数据不进日志）。
	DebugLog *log.Logger
}

// Service 是服务实例聚合根（§4.1）：单实例管道端点 + 分发器 + 订阅
// 管理器 + 生命周期计时器。
type Service struct {
	opts      Options
	version   string
	handlers  map[string]Handler
	hub       *Hub
	lifecycle *lifecycleState
	tracker   SessionTracker
	updater   *updatecheck.Checker

	baseCtx  context.Context
	listener listener

	connsMu sync.Mutex
	conns   map[string]*Conn
	connSeq int

	debugMu sync.Mutex
	debug   *log.Logger

	ssh *sshaccess.Service
}

// NewService 组装服务实例与全部方法处理器（含 69 个继承方法 + 4 个
// 通道/服务方法 + 2 个检查更新方法，§4.4.1 / §4.4.2b）。
func NewService(ctx context.Context, opts Options) (*Service, error) {
	if opts.PipeName == "" {
		opts.PipeName = PipeName
	}
	if opts.ServiceVersion == "" {
		opts.ServiceVersion = ServiceVersion
	}
	if opts.KeepAliveTimeout == 0 {
		opts.KeepAliveTimeout = KeepAliveTimeout
	}
	if opts.IdleGrace == 0 {
		opts.IdleGrace = IdleGrace
	}
	if ctx == nil {
		ctx = context.Background()
	}
	if opts.DebugLog == nil {
		opts.DebugLog = log.New(os.Stderr, "[dev-toolbox ipc] ", 0)
	}
	svc := &Service{
		opts:    opts,
		version: opts.ServiceVersion,
		hub:     newHub(),
		baseCtx: ctx,
		conns:   map[string]*Conn{},
		debug:   opts.DebugLog,
	}
	updateOpts := []updatecheck.Option{}
	if opts.UpdateBaseURL != "" {
		updateOpts = append(updateOpts, updatecheck.WithBaseURL(opts.UpdateBaseURL))
	}
	svc.updater = updatecheck.NewChecker(updateOpts...)
	svc.lifecycle = newLifecycle(svc)
	svc.tracker = opts.SessionTracker
	if svc.tracker == nil {
		svc.tracker = newPlatformSessionTracker()
	}
	sshSvc, err := sshaccess.Open(sshaccess.Config{Logger: svc.debug})
	if err != nil {
		return nil, err
	}
	sshSvc.SetDesktopReady(func() bool {
		return svc.hub.HasClientSubscriber(EventTypeSSHConfirm)
	})
	svc.ssh = sshSvc
	svc.handlers = buildHandlers(svc)
	return svc, nil
}

// debugf 记录生命周期摘要；载荷不入日志（INV-4）。
func (s *Service) debugf(format string, args ...any) {
	s.debugMu.Lock()
	defer s.debugMu.Unlock()
	s.debug.Printf(format, args...)
}

// trackSession 在 session.open 成功后登记终端子进程（INV-3）。
func (s *Service) trackSession(pid int) {
	s.lifecycle.sessionStarted()
	s.tracker.Track(pid, s.lifecycle.sessionEnded)
}

// closeAllConns 断开全部连接（停机路径）。
func (s *Service) closeAllConns() {
	s.connsMu.Lock()
	conns := make([]*Conn, 0, len(s.conns))
	for _, c := range s.conns {
		conns = append(conns, c)
	}
	s.connsMu.Unlock()
	for _, c := range conns {
		c.closeBy("service-stopped")
	}
}

// Serve 监听管道并服务连接，直至停机（空闲宽限计满 / ctx 取消 / 监听
// 错误）。管道已存在（已有服务在运行）返回 ErrAlreadyRunning，进程应
// 直接退出码 0（D-IPC-10）。
func (s *Service) Serve(ctx context.Context) error {
	ln, err := listenPipe(s.opts.PipeName)
	if err != nil {
		return err
	}
	s.listener = ln
	s.lifecycle.setReady()
	// 监听就绪即处于「零出口」状态：空闲宽限立即计时；首个握手连接
	// 取消之（§4.2 ready --refs=0--> idle-exiting；PRD §10 规则 8）。
	s.lifecycle.evaluateIdle()
	// 诊断日志显示真实端点：Windows 为管道名，Linux 为 socket 路径
	// （此前恒打印 PipeName，Linux 上误导排障——D-LNX-2）。
	endpoint := s.opts.PipeName
	// 类型switch（listenPipe 在各平台返回具体监听器类型，非接口）
	if d, ok := ln.(endpointDescriber); ok {
		if ep := d.Endpoint(); ep != "" {
			endpoint = ep
		}
	}
	s.debugf("listening on %s", endpoint)
	acceptErrs := make(chan error, 1)
	go func() {
		for {
			rwc, err := ln.Accept()
			if err != nil {
				acceptErrs <- err
				return
			}
			// 每连接独立处理；Accept 循环立即继续等待下一个客户端。
			go s.serveConn(rwc)
		}
	}()
	select {
	case <-s.lifecycle.waitStopped():
		// 空闲退出/显式停机：进程以退出码 0 结束（D-IPC-10）。
		_ = ln.Close()
		return nil
	case <-ctx.Done():
		s.lifecycle.shutdown()
		return nil
	case err := <-acceptErrs:
		if s.lifecycle.stateString() == LifecycleStopped {
			return nil
		}
		return err
	}
}

// serveConn 包装新连接：登记、跑读循环、断开时清理。连接 ID 仅服务端
// 命名（诊断），对客户端无意义。
func (s *Service) serveConn(rwc io.ReadWriteCloser) {
	s.connsMu.Lock()
	s.connSeq++
	id := "conn-" + itoa(s.connSeq)
	s.connsMu.Unlock()
	c := newConn(s, id, rwc)
	s.connsMu.Lock()
	s.conns[id] = c
	s.connsMu.Unlock()
	s.hub.attach(c)
	defer func() {
		s.connsMu.Lock()
		delete(s.conns, id)
		s.connsMu.Unlock()
		c.closeBy("conn-loop-exit")
	}()
	c.readFrames()
}

// helpers ----------------------------------------------------------------

func itoa(n int) string {
	if n == 0 {
		return "0"
	}
	neg := n < 0
	if neg {
		n = -n
	}
	var digits []byte
	for n > 0 {
		digits = append([]byte{byte('0' + n%10)}, digits...)
		n /= 10
	}
	if neg {
		return "-" + string(digits)
	}
	return string(digits)
}

// timeNow 便于测试替换冻结时间。
var timeNow = time.Now
