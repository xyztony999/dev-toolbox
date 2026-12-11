package ipc

import (
	"errors"

	"dev-toolbox/internal/session"
)

// session 域（2 方法）。session.open 由服务进程启动终端子进程：环境仅
// 作用于该子进程，子进程属服务进程树——客户端退出/服务空闲退出均不
// 终止（INV-3 / PRD FR-P04-04），终端恢复归用户终端自身。

func (s *Service) handleSessionPreview(call *Call) (any, error) {
	var p struct {
		Path string `json:"path"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	preview, err := session.ResolveContext(callOrBackground(call), p.Path)
	if err != nil {
		return nil, err
	}
	return preview, nil
}

func (s *Service) handleSessionOpen(call *Call) (any, error) {
	var p struct {
		Path     string `json:"path"`
		Terminal string `json:"terminalId"`
		Confirm  bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	result, err := session.Open(callOrBackground(call), p.Path, p.Terminal)
	if err != nil {
		return nil, err
	}
	// INV-3：登记活跃会话子进程；空闲退出在其存活期被阻止。
	s.trackSession(result.Pid)
	return result, nil
}
