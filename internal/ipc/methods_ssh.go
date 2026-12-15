package ipc

import (
	"dev-toolbox/internal/sshaccess"
)

// ssh-access 方法是薄适配：调用方、确认和业务规则都在 sshaccess。
// 导入私钥与设置口令只解码进局部变量，日志只记方法名。

func (s *Service) sshActor(call *Call) string {
	if call == nil || call.Conn == nil {
		return ""
	}
	return call.Conn.ClientKind()
}

func decodeSensitive(call *Call, target any) error {
	if err := decodeParams(call.Params, target); err != nil {
		return &RPCError{Code: codeInvalidParams, Message: "invalid params", Data: &errorData{Code: codeInvalidRequest}}
	}
	return nil
}

func (s *Service) handleSSHKeyList(call *Call) (any, error) {
	var p struct {
		Purpose string `json:"purpose"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	items, err := s.ssh.ListKeys(s.sshActor(call), p.Purpose)
	if err != nil {
		return nil, err
	}
	return map[string]any{"items": items}, nil
}

func (s *Service) handleSSHKeyPublic(call *Call) (any, error) {
	var p struct {
		ID string `json:"id"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.PublicKey(s.sshActor(call), p.ID)
}

func (s *Service) handleSSHKeyGenerate(call *Call) (any, error) {
	var p struct {
		Purpose   string `json:"purpose"`
		Algorithm string `json:"algorithm"`
		Confirm   bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.GenerateKey(s.sshActor(call), p.Purpose, p.Algorithm, p.Confirm)
}

func (s *Service) handleSSHKeyImport(call *Call) (any, error) {
	var p struct {
		Purpose    string `json:"purpose"`
		PrivateKey string `json:"privateKey"`
		Confirm    bool   `json:"confirm"`
	}
	if err := decodeSensitive(call, &p); err != nil {
		return nil, err
	}
	defer func() { p.PrivateKey = "" }()
	s.debugf("method=%s", "ssh.key.import")
	return s.ssh.ImportKey(s.sshActor(call), p.Purpose, p.PrivateKey, p.Confirm)
}

func (s *Service) handleSSHKeySetStatus(call *Call) (any, error) {
	var p struct {
		ID      string `json:"id"`
		Status  string `json:"status"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.SetKeyStatus(s.sshActor(call), p.ID, p.Status, p.Confirm)
}

func (s *Service) handleSSHHostList(call *Call) (any, error) {
	items, err := s.ssh.ListHosts(s.sshActor(call))
	if err != nil {
		return nil, err
	}
	return map[string]any{"items": items}, nil
}

func (s *Service) handleSSHHostGet(call *Call) (any, error) {
	var p struct {
		ID string `json:"id"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.GetHost(s.sshActor(call), p.ID)
}

func (s *Service) handleSSHHostSave(call *Call) (any, error) {
	var p struct {
		ID        string `json:"id"`
		Alias     string `json:"alias"`
		Address   string `json:"address"`
		Port      int    `json:"port"`
		LoginUser string `json:"loginUser"`
		KeyID     string `json:"keyId"`
		Confirm   bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.SaveHost(s.sshActor(call), sshaccess.HostInput{
		ID: p.ID, Alias: p.Alias, Address: p.Address, Port: p.Port, LoginUser: p.LoginUser, KeyID: p.KeyID,
	}, p.Confirm)
}

func (s *Service) handleSSHHostSetStatus(call *Call) (any, error) {
	var p struct {
		ID      string `json:"id"`
		Status  string `json:"status"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.SetHostStatus(s.sshActor(call), p.ID, p.Status, p.Confirm)
}

func (s *Service) handleSSHHostProbe(call *Call) (any, error) {
	var p struct {
		ID      string `json:"id"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.ProbeHost(s.sshActor(call), p.ID, p.Confirm)
}

func (s *Service) handleSSHPasswordSet(call *Call) (any, error) {
	var p struct {
		HostID   string `json:"hostId"`
		Password string `json:"password"`
		Confirm  bool   `json:"confirm"`
	}
	if err := decodeSensitive(call, &p); err != nil {
		return nil, err
	}
	defer func() { p.Password = "" }()
	s.debugf("method=%s", "ssh.password.set")
	host, err := s.ssh.SetPassword(s.sshActor(call), p.HostID, p.Password, p.Confirm)
	if err != nil {
		return nil, err
	}
	return map[string]string{"hostId": host.ID, "passwordPresence": host.PasswordPresence}, nil
}

func (s *Service) handleSSHPasswordClear(call *Call) (any, error) {
	var p struct {
		HostID  string `json:"hostId"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	host, err := s.ssh.ClearPassword(s.sshActor(call), p.HostID, p.Confirm)
	if err != nil {
		return nil, err
	}
	return map[string]string{"hostId": host.ID, "passwordPresence": host.PasswordPresence}, nil
}

func (s *Service) handleSSHRepoList(call *Call) (any, error) {
	items, err := s.ssh.ListRepos(s.sshActor(call))
	if err != nil {
		return nil, err
	}
	return map[string]any{"items": items}, nil
}

func (s *Service) handleSSHRepoSave(call *Call) (any, error) {
	var p struct {
		ID            string `json:"id"`
		Platform      string `json:"platform"`
		AccountOrRepo string `json:"accountOrRepo"`
		KeyID         string `json:"keyId"`
		Confirm       bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.SaveRepo(s.sshActor(call), sshaccess.RepoInput{
		ID: p.ID, Platform: p.Platform, AccountOrRepo: p.AccountOrRepo, KeyID: p.KeyID,
	}, p.Confirm)
}

func (s *Service) handleSSHGrantList(call *Call) (any, error) {
	items, err := s.ssh.ListGrants(s.sshActor(call))
	if err != nil {
		return nil, err
	}
	return map[string]any{"items": items}, nil
}

func (s *Service) handleSSHGrantCreate(call *Call) (any, error) {
	var p struct {
		HostAlias string   `json:"hostAlias"`
		Ops       []string `json:"ops"`
		Confirm   bool     `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.CreateGrant(s.sshActor(call), p.HostAlias, p.Ops, p.Confirm)
}

func (s *Service) handleSSHGrantUpdate(call *Call) (any, error) {
	var p struct {
		ID      string   `json:"id"`
		Ops     []string `json:"ops"`
		Confirm bool     `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.UpdateGrant(s.sshActor(call), p.ID, p.Ops, p.Confirm)
}

func (s *Service) handleSSHGrantSetStatus(call *Call) (any, error) {
	var p struct {
		ID      string `json:"id"`
		Status  string `json:"status"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.SetGrantStatus(s.sshActor(call), p.ID, p.Status, p.Confirm)
}

func (s *Service) handleSSHExecutionStart(call *Call) (any, error) {
	var p struct {
		HostAlias  string `json:"hostAlias"`
		Op         string `json:"op"`
		Command    string `json:"command"`
		LocalPath  string `json:"localPath"`
		RemotePath string `json:"remotePath"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	ex, ev, err := s.ssh.Start(s.sshActor(call), call.Conn.id, sshaccess.StartInput{
		HostAlias: p.HostAlias, Op: p.Op, Command: p.Command, LocalPath: p.LocalPath, RemotePath: p.RemotePath,
	})
	if ev != nil {
		s.hub.PublishSSHConfirm(*ev)
	}
	if err != nil {
		return nil, err
	}
	return map[string]string{"id": ex.ID, "status": ex.Status}, nil
}

func (s *Service) handleSSHExecutionWait(call *Call) (any, error) {
	var p struct {
		ID string `json:"id"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	res, err := s.ssh.Wait(callOrBackground(call), s.sshActor(call), p.ID)
	if err != nil {
		return nil, err
	}
	out := map[string]any{
		"id":            res.ID,
		"status":        res.Status,
		"resultSummary": res.ResultSummary,
	}
	if res.ExitCode != nil {
		out["exitCode"] = *res.ExitCode
	}
	if res.IncludeContent {
		out["contentBase64"] = res.ContentBase64
	}
	return out, nil
}

func (s *Service) handleSSHExecutionConfirm(call *Call) (any, error) {
	var p struct {
		ID     string `json:"id"`
		Accept bool   `json:"accept"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.Confirm(s.sshActor(call), p.ID, p.Accept)
}

func (s *Service) handleSSHExecutionCancel(call *Call) (any, error) {
	var p struct {
		ID      string `json:"id"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	_, err := s.ssh.Cancel(s.sshActor(call), call.Conn.id, p.ID, p.Confirm)
	return nil, err
}

func (s *Service) handleSSHExecutionGet(call *Call) (any, error) {
	var p struct {
		ID string `json:"id"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.GetExecution(s.sshActor(call), p.ID)
}

func (s *Service) handleSSHExecutionListPending(call *Call) (any, error) {
	items, err := s.ssh.ListPending(s.sshActor(call))
	if err != nil {
		return nil, err
	}
	return map[string]any{"items": items}, nil
}

func (s *Service) handleSSHSettingsGet(call *Call) (any, error) {
	return s.ssh.GetSettings(s.sshActor(call))
}

func (s *Service) handleSSHSettingsSet(call *Call) (any, error) {
	var p struct {
		ConfirmTimeoutSec int  `json:"confirmTimeoutSec"`
		CommandTimeoutSec int  `json:"commandTimeoutSec"`
		Confirm           bool `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return s.ssh.SetSettings(s.sshActor(call), sshaccess.Settings{
		ConfirmTimeoutSec: p.ConfirmTimeoutSec,
		CommandTimeoutSec: p.CommandTimeoutSec,
	}, p.Confirm)
}
