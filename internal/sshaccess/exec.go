package sshaccess

import (
	"context"
	"encoding/base64"
	"errors"
	"os"
	"strings"
	"time"
)

func (s *Service) Start(actor, owner string, in StartInput) (Execution, *ConfirmEvent, error) {
	if err := allowMCP(actor); err != nil {
		return Execution{}, nil, err
	}
	if err := validateStart(in); err != nil {
		return Execution{}, nil, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	host := s.hostByAlias(in.HostAlias)
	if host == nil {
		return Execution{}, nil, codeErr(CodeHostNotFound, "host not found")
	}
	if host.Status != HostEnabled {
		return Execution{}, nil, codeErr(CodeHostDisabled, "host disabled")
	}
	if err := s.requireActiveKey(host.KeyID, PurposeHostLogin); err != nil {
		return Execution{}, nil, err
	}
	if err := s.grantDecision(in.HostAlias, in.Op); err != nil {
		return Execution{}, nil, err
	}
	id, err := newID()
	if err != nil {
		return Execution{}, nil, err
	}
	now := s.now()
	stamp := now.UTC().Format(time.RFC3339)
	record := persistedExecution{Execution: Execution{
		ID: id, HostAlias: in.HostAlias, Op: in.Op,
		Command: commandFor(in), LocalPath: localFor(in), RemotePath: remoteFor(in),
		CreatedAt: stamp, UpdatedAt: stamp,
	}}
	ready := s.desktop != nil && s.desktop()
	if !ready {
		record.Status = StatusRejected
		record.ResultSummary = "无桌面确认"
		s.state.Executions = append(s.state.Executions, record)
		if err := s.saveLocked(); err != nil {
			s.state.Executions = s.state.Executions[:len(s.state.Executions)-1]
			return Execution{}, nil, err
		}
		return record.Execution, nil, codeErr(CodeNoDesktop, "no desktop subscriber")
	}
	deadline := now.Add(s.confirmTimeout())
	record.Status = StatusPending
	record.ConfirmDeadline = deadline.UTC().Format(time.RFC3339)
	s.state.Executions = append(s.state.Executions, record)
	s.runtime[id] = newRuntime(owner)
	if err := s.saveLocked(); err != nil {
		s.state.Executions = s.state.Executions[:len(s.state.Executions)-1]
		delete(s.runtime, id)
		return Execution{}, nil, err
	}
	s.armTimer(id, s.confirmTimeout())
	event := &ConfirmEvent{
		ID: id, HostAlias: in.HostAlias, Op: in.Op,
		Command: commandFor(in), LocalPath: localFor(in), RemotePath: remoteFor(in),
		Deadline: record.ConfirmDeadline,
	}
	return record.Execution, event, nil
}

func (s *Service) Wait(ctx context.Context, actor, id string) (WaitResult, error) {
	if err := allowMCP(actor); err != nil {
		return WaitResult{}, err
	}
	s.mu.Lock()
	ex := s.execution(id)
	if ex == nil {
		s.mu.Unlock()
		return WaitResult{}, codeErr(CodeExecNotFound, "execution not found")
	}
	if terminalStatus(ex.Status) {
		result, err := s.waitResult(ex)
		s.mu.Unlock()
		return result, err
	}
	rt := s.runtime[id]
	if rt == nil {
		rt = newRuntime("")
		s.runtime[id] = rt
	}
	done := rt.done
	s.mu.Unlock()

	select {
	case <-ctx.Done():
		_ = s.abort(id, "已取消")
		return WaitResult{}, ctx.Err()
	case <-done:
	}

	s.mu.Lock()
	defer s.mu.Unlock()
	ex = s.execution(id)
	if ex == nil {
		return WaitResult{}, codeErr(CodeExecNotFound, "execution not found")
	}
	return s.waitResult(ex)
}

func (s *Service) Confirm(actor, id string, accept bool) (Execution, error) {
	if err := allowDeveloper(actor); err != nil {
		return Execution{}, err
	}
	s.mu.Lock()
	ex := s.execution(id)
	if ex == nil {
		s.mu.Unlock()
		return Execution{}, codeErr(CodeExecNotFound, "execution not found")
	}
	if ex.Status != StatusPending {
		out := ex.Execution
		s.mu.Unlock()
		return out, codeErr(CodeExecDecided, "execution already decided")
	}
	if !accept {
		ex.Status = StatusRejected
		ex.ResultSummary = "已拒绝"
		ex.UpdatedAt = s.stamp()
		s.wake(id)
		if err := s.saveLocked(); err != nil {
			s.mu.Unlock()
			return Execution{}, err
		}
		out := ex.Execution
		s.mu.Unlock()
		return out, nil
	}
	if err := s.recheck(ex); err != nil {
		ex.Status = StatusRejected
		ex.ResultSummary = "未执行"
		ex.UpdatedAt = s.stamp()
		s.wake(id)
		_ = s.saveLocked()
		out := ex.Execution
		s.mu.Unlock()
		return out, err
	}
	host := s.hostByAlias(ex.HostAlias)
	req := s.runRequest(*host, ex.Op, ex.Command, ex.LocalPath, ex.RemotePath)
	ex.Status = StatusRunning
	ex.UpdatedAt = s.stamp()
	ctx, cancel := context.WithTimeout(context.Background(), s.commandTimeout())
	if rt := s.runtime[id]; rt != nil {
		rt.cancel = cancel
	} else {
		rt = newRuntime("")
		rt.cancel = cancel
		s.runtime[id] = rt
	}
	runner := s.runner
	if err := s.saveLocked(); err != nil {
		cancel()
		s.mu.Unlock()
		return Execution{}, err
	}
	out := ex.Execution
	s.mu.Unlock()
	go s.finishRun(id, ctx, cancel, runner, req)
	return out, nil
}

func (s *Service) Cancel(actor, owner, id string, confirm bool) (Execution, error) {
	switch actor {
	case "client", "cli":
		if err := requireConfirm(confirm); err != nil {
			return Execution{}, err
		}
	case "mcp":
	default:
		return Execution{}, codeErr(CodeActor, "actor forbidden")
	}
	s.mu.Lock()
	ex := s.execution(id)
	if ex == nil {
		s.mu.Unlock()
		return Execution{}, codeErr(CodeExecNotFound, "execution not found")
	}
	if actor == "mcp" {
		rt := s.runtime[id]
		if rt == nil || rt.owner != owner {
			s.mu.Unlock()
			return Execution{}, codeErr(CodeActor, "actor forbidden")
		}
	}
	if terminalStatus(ex.Status) {
		s.mu.Unlock()
		return ex.Execution, codeErr(CodeExecDecided, "execution already decided")
	}
	s.mu.Unlock()
	if err := s.abort(id, "已取消"); err != nil {
		return Execution{}, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	ex = s.execution(id)
	if ex == nil {
		return Execution{}, codeErr(CodeExecNotFound, "execution not found")
	}
	return ex.Execution, codeErr(CodeCancelled, "cancelled")
}

func (s *Service) GetExecution(actor, id string) (Execution, error) {
	if err := allowExecutionReader(actor); err != nil {
		return Execution{}, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	ex := s.execution(id)
	if ex == nil {
		return Execution{}, codeErr(CodeExecNotFound, "execution not found")
	}
	return ex.Execution, nil
}

func (s *Service) ListPending(actor string) ([]Execution, error) {
	if err := allowDeveloper(actor); err != nil {
		return nil, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	items := make([]Execution, 0)
	for _, ex := range s.state.Executions {
		if ex.Status == StatusPending {
			items = append(items, ex.Execution)
		}
	}
	return items, nil
}

func (s *Service) abort(id, summary string) error {
	s.mu.Lock()
	ex := s.execution(id)
	if ex == nil {
		s.mu.Unlock()
		return codeErr(CodeExecNotFound, "execution not found")
	}
	if terminalStatus(ex.Status) {
		s.mu.Unlock()
		return codeErr(CodeExecDecided, "execution already decided")
	}
	ex.Status = StatusFailed
	ex.ResultSummary = summary
	ex.UpdatedAt = s.stamp()
	var cancel context.CancelFunc
	if rt := s.runtime[id]; rt != nil {
		rt.aborted = true
		rt.waitErr = codeErr(CodeCancelled, "cancelled")
		cancel = rt.cancel
		rt.wake()
	}
	err := s.saveLocked()
	s.mu.Unlock()
	if cancel != nil {
		cancel()
	}
	return err
}

func (s *Service) finishRun(id string, ctx context.Context, cancel context.CancelFunc, runner Runner, req RunRequest) {
	defer cancel()
	result, runErr := runner.Run(ctx, req)
	s.mu.Lock()
	defer s.mu.Unlock()
	ex := s.execution(id)
	rt := s.runtime[id]
	if ex == nil || rt == nil || rt.aborted || terminalStatus(ex.Status) {
		if rt != nil {
			rt.wake()
		}
		return
	}
	host := s.hostByAlias(ex.HostAlias)
	secrets := []string{}
	if host != nil {
		secrets = s.secretStrings(*host)
	}
	switch {
	case errors.Is(runErr, errClientMissing):
		ex.Status = StatusFailed
		ex.ResultSummary = "本机没有 ssh 客户端"
		if ex.Op == OpProbe {
			s.markProbe(host, false)
		}
	case errors.Is(runErr, errPayloadTooBig) || result.TooLarge || len(result.Content) > maxPayloadBytes || len(result.Stdout) > maxPayloadBytes:
		ex.Status = StatusFailed
		ex.ResultSummary = "结果超过 4MB"
		rt.waitErr = codeErr(CodePayloadTooLarge, "download exceeds 4MB")
		rt.content = nil
		if ex.Op == OpProbe {
			s.markProbe(host, false)
		}
	case errors.Is(runErr, errLocalFile):
		ex.Status = StatusFailed
		ex.ResultSummary = "本地文件不可读"
	case result.TimedOut:
		ex.Status = StatusFailed
		ex.ResultSummary = "命令超时"
		if ex.Op == OpProbe {
			s.markProbe(host, false)
		}
	case runErr != nil || result.ExitCode != 0:
		ex.Status = StatusFailed
		ex.ResultSummary = s.failureSummary(ex.Op, result, secrets)
		if ex.Op == OpExec {
			code := result.ExitCode
			ex.ExitCode = &code
		}
		if ex.Op == OpProbe {
			s.markProbe(host, false)
		}
	default:
		ex.Status = StatusCompleted
		ex.ResultSummary = s.successSummary(ex.Op, result, secrets)
		if ex.Op == OpExec {
			code := result.ExitCode
			ex.ExitCode = &code
		}
		if ex.Op == OpDownload {
			rt.content = append([]byte{}, result.Content...)
		}
		if ex.Op == OpProbe {
			s.markProbe(host, true)
		}
	}
	ex.UpdatedAt = s.stamp()
	rt.wake()
	_ = s.saveLocked()
}

func (s *Service) failureSummary(op string, result RunResult, secrets []string) string {
	if op == OpProbe {
		return "failed"
	}
	text := result.Stdout
	if strings.TrimSpace(text) == "" {
		text = result.Stderr
	}
	text = redact(text, secrets)
	if strings.TrimSpace(text) == "" {
		return "failed"
	}
	return text
}

func (s *Service) successSummary(op string, result RunResult, secrets []string) string {
	switch op {
	case OpProbe:
		return "ok"
	case OpUpload:
		return "uploaded"
	case OpDownload:
		return "downloaded"
	default:
		text := redact(result.Stdout, secrets)
		if strings.TrimSpace(text) == "" {
			return "completed"
		}
		return text
	}
}

func (s *Service) secretStrings(host Host) []string {
	secrets := []string{}
	if host.Address != "" {
		secrets = append(secrets, host.Address, host.LoginUser+"@"+host.Address)
		if strings.Contains(host.Address, ":") {
			secrets = append(secrets, "["+host.Address+"]")
		}
	}
	if host.PasswordPresence == PasswordSet {
		if data, err := os.ReadFile(s.secretPath(host.ID)); err == nil {
			secrets = append(secrets, string(data))
		}
	}
	if data, err := os.ReadFile(s.keyPath(host.KeyID)); err == nil {
		secrets = append(secrets, string(data))
	}
	return secrets
}

func (s *Service) markProbe(host *Host, ok bool) {
	if host == nil {
		return
	}
	exHost := s.hostByAlias(host.Alias)
	if exHost == nil {
		return
	}
	// 只有探测才改连通性。调用方在非探测时不会进来；这里再看当前执行由调用点保证。
	idx := s.hostIndex(exHost.ID)
	if idx < 0 {
		return
	}
	s.markConnectivity(idx, ok)
}

func (s *Service) waitResult(ex *persistedExecution) (WaitResult, error) {
	rt := s.runtime[ex.ID]
	if rt != nil && rt.waitErr != nil && codeOf(rt.waitErr) == CodePayloadTooLarge {
		return WaitResult{}, rt.waitErr
	}
	result := WaitResult{
		ID: ex.ID, Status: ex.Status, ResultSummary: ex.ResultSummary, ExitCode: ex.ExitCode,
	}
	if ex.Op == OpDownload && ex.Status == StatusCompleted && rt != nil && rt.content != nil {
		if len(rt.content) > maxPayloadBytes {
			return WaitResult{}, codeErr(CodePayloadTooLarge, "download exceeds 4MB")
		}
		result.ContentBase64 = base64.StdEncoding.EncodeToString(rt.content)
		result.IncludeContent = true
	}
	return result, nil
}

func (s *Service) recheck(ex *persistedExecution) error {
	host := s.hostByAlias(ex.HostAlias)
	if host == nil {
		return codeErr(CodeHostNotFound, "host not found")
	}
	if host.Status != HostEnabled {
		return codeErr(CodeHostDisabled, "host disabled")
	}
	if err := s.requireActiveKey(host.KeyID, PurposeHostLogin); err != nil {
		if codeOf(err) == CodeKeyNotFound || codeOf(err) == CodePurposeMismatch {
			return codeErr(CodeKeyRetired, "key retired")
		}
		return err
	}
	if err := s.grantDecision(ex.HostAlias, ex.Op); err != nil {
		if codeOf(err) == CodeGrantNotFound {
			return codeErr(CodeGrantRevoked, "grant revoked")
		}
		return err
	}
	return nil
}

func validateStart(in StartInput) error {
	if !validAlias(in.HostAlias) || !validOp(in.Op) {
		return codeErr(CodeInvalid, "execution request invalid")
	}
	if strings.ContainsAny(in.Command, "\x00") || strings.ContainsAny(in.LocalPath, "\r\n\x00") || strings.ContainsAny(in.RemotePath, "\r\n\x00") {
		return codeErr(CodeInvalid, "execution request invalid")
	}
	if len(in.Command) > 64*1024 || len(in.LocalPath) > 4096 || len(in.RemotePath) > 4096 {
		return codeErr(CodeInvalid, "execution request invalid")
	}
	switch in.Op {
	case OpExec:
		if strings.TrimSpace(in.Command) == "" {
			return codeErr(CodeInvalid, "command required")
		}
	case OpUpload:
		if in.LocalPath == "" || in.RemotePath == "" {
			return codeErr(CodeInvalid, "paths required")
		}
	case OpDownload:
		if in.RemotePath == "" {
			return codeErr(CodeInvalid, "path required")
		}
	}
	return nil
}

func commandFor(in StartInput) string {
	if in.Op == OpExec {
		return in.Command
	}
	return ""
}

func localFor(in StartInput) string {
	if in.Op == OpUpload {
		return in.LocalPath
	}
	return ""
}

func remoteFor(in StartInput) string {
	if in.Op == OpUpload || in.Op == OpDownload {
		return in.RemotePath
	}
	return ""
}
