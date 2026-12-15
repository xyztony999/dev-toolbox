package sshaccess

import (
	"encoding/json"
	"errors"
	"os"
	"path/filepath"
)

type stateFile struct {
	Keys       []Key                `json:"keys"`
	Hosts      []Host               `json:"hosts"`
	Repos      []Repo               `json:"repos"`
	Grants     []Grant              `json:"grants"`
	Executions []persistedExecution `json:"executions"`
}

// persistedExecution 比对外摘要多一个确认截止时间，便于进程重启后续上超时。
// 截止时间不进入 RPC 结果。
type persistedExecution struct {
	Execution
	ConfirmDeadline string `json:"confirmDeadline,omitempty"`
}

func (s *Service) statePath() string    { return filepath.Join(s.dir, "state.json") }
func (s *Service) settingsPath() string { return filepath.Join(s.dir, "settings.json") }
func (s *Service) knownHostsPath() string {
	return filepath.Join(s.dir, "known_hosts")
}

func (s *Service) keyPath(id string) string {
	return filepath.Join(s.dir, "keys", id)
}

func (s *Service) secretPath(id string) string {
	return filepath.Join(s.dir, "secrets", id)
}

func (s *Service) ensureDirs() error {
	for _, sub := range []string{"", "keys", "secrets"} {
		path := filepath.Join(s.dir, sub)
		if err := os.MkdirAll(path, 0o700); err != nil {
			return err
		}
		if err := restrictPath(path, 0o700); err != nil {
			return err
		}
	}
	return nil
}

func (s *Service) load() error {
	s.state = &stateFile{}
	data, err := os.ReadFile(s.statePath())
	if err != nil && !errors.Is(err, os.ErrNotExist) {
		return codeErr(CodeInvalid, "state unreadable")
	}
	if len(data) > 0 {
		if err := json.Unmarshal(data, s.state); err != nil {
			return codeErr(CodeInvalid, "state unreadable")
		}
	}
	if s.state.Keys == nil {
		s.state.Keys = []Key{}
	}
	if s.state.Hosts == nil {
		s.state.Hosts = []Host{}
	}
	if s.state.Repos == nil {
		s.state.Repos = []Repo{}
	}
	if s.state.Grants == nil {
		s.state.Grants = []Grant{}
	}
	if s.state.Executions == nil {
		s.state.Executions = []persistedExecution{}
	}
	settings, err := s.readSettings()
	if err != nil {
		return err
	}
	s.settings = settings
	s.normalizeLoadedExecutions()
	return nil
}

func (s *Service) readSettings() (Settings, error) {
	current := Settings{ConfirmTimeoutSec: defaultConfirmTimeout, CommandTimeoutSec: defaultCommandTimeout}
	data, err := os.ReadFile(s.settingsPath())
	if errors.Is(err, os.ErrNotExist) {
		return current, nil
	}
	if err != nil {
		return Settings{}, codeErr(CodeInvalid, "settings unreadable")
	}
	var stored Settings
	if err := json.Unmarshal(data, &stored); err != nil {
		return Settings{}, codeErr(CodeInvalid, "settings unreadable")
	}
	if validConfirmTimeout(stored.ConfirmTimeoutSec) {
		current.ConfirmTimeoutSec = stored.ConfirmTimeoutSec
	}
	if validCommandTimeout(stored.CommandTimeoutSec) {
		current.CommandTimeoutSec = stored.CommandTimeoutSec
	}
	return current, nil
}

func (s *Service) normalizeLoadedExecutions() {
	changed := false
	now := s.now()
	var arm []pendingTimer
	for i := range s.state.Executions {
		ex := &s.state.Executions[i]
		switch ex.Status {
		case StatusRunning:
			ex.Status = StatusFailed
			ex.ResultSummary = "执行已中断"
			ex.UpdatedAt = s.stamp()
			changed = true
		case StatusPending:
			deadline, err := parseStamp(ex.ConfirmDeadline)
			if err != nil {
				created, cerr := parseStamp(ex.CreatedAt)
				if cerr != nil {
					created = now
				}
				deadline = created.Add(s.confirmTimeout())
			}
			if !deadline.After(now) {
				ex.Status = StatusTimedOut
				ex.ResultSummary = "确认超时"
				ex.UpdatedAt = s.stamp()
				changed = true
				continue
			}
			s.runtime[ex.ID] = newRuntime("")
			arm = append(arm, pendingTimer{id: ex.ID, wait: deadline.Sub(now)})
		}
	}
	if changed {
		_ = s.saveLocked()
	}
	for _, item := range arm {
		s.armTimer(item.id, item.wait)
	}
}

func (s *Service) saveLocked() error {
	if err := s.ensureDirs(); err != nil {
		return err
	}
	return writeRestrictedJSON(s.statePath(), s.state)
}

func (s *Service) saveSettingsLocked() error {
	if err := s.ensureDirs(); err != nil {
		return err
	}
	return writeRestrictedJSON(s.settingsPath(), s.settings)
}

func writeRestrictedJSON(path string, value any) error {
	data, err := json.MarshalIndent(value, "", "  ")
	if err != nil {
		return err
	}
	data = append(data, '\n')
	return writeRestricted(path, data)
}

func writeRestricted(path string, data []byte) error {
	if err := os.MkdirAll(filepath.Dir(path), 0o700); err != nil {
		return err
	}
	if err := restrictPath(filepath.Dir(path), 0o700); err != nil {
		return err
	}
	tmp, err := os.CreateTemp(filepath.Dir(path), ".ssh-*.tmp")
	if err != nil {
		return err
	}
	tmpName := tmp.Name()
	defer os.Remove(tmpName)
	if err := restrictPath(tmpName, 0o600); err != nil {
		_ = tmp.Close()
		return err
	}
	if _, err := tmp.Write(data); err != nil {
		_ = tmp.Close()
		return err
	}
	if err := tmp.Sync(); err != nil {
		_ = tmp.Close()
		return err
	}
	if err := tmp.Close(); err != nil {
		return err
	}
	if err := os.Rename(tmpName, path); err != nil {
		return err
	}
	return restrictPath(path, 0o600)
}
