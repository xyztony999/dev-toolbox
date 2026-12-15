package sshaccess

import (
	"context"
	"crypto/rand"
	"encoding/base64"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"time"
)

// Logger 只接收方法名。导入私钥和设置口令的参数不得传给它。
type Logger interface {
	Printf(format string, args ...any)
}

// Config 是服务的注入点。Dir 为空时使用 os.UserConfigDir()/DevToolbox/ssh。
type Config struct {
	Dir     string
	Runner  Runner
	Now     func() time.Time
	After   func(time.Duration) <-chan time.Time
	Desktop func() bool
	Logger  Logger
}

// Service 是 ssh-access 的应用服务。CLI 与桌面经 IPC 调用同一实现。
type Service struct {
	mu       sync.Mutex
	dir      string
	runner   Runner
	now      func() time.Time
	after    func(time.Duration) <-chan time.Time
	desktop  func() bool
	log      Logger
	state    *stateFile
	settings Settings
	runtime  map[string]*runtimeExec
}

type runtimeExec struct {
	owner   string
	done    chan struct{}
	once    sync.Once
	cancel  context.CancelFunc
	content []byte
	waitErr error
	aborted bool
}

type pendingTimer struct {
	id   string
	wait time.Duration
}

func newRuntime(owner string) *runtimeExec {
	return &runtimeExec{owner: owner, done: make(chan struct{})}
}

func (r *runtimeExec) wake() {
	if r == nil {
		return
	}
	r.once.Do(func() { close(r.done) })
}

// DefaultDir 是档案根目录：os.UserConfigDir()/DevToolbox/ssh。
func DefaultDir() (string, error) {
	base, err := os.UserConfigDir()
	if err != nil {
		return "", err
	}
	return filepath.Join(base, "DevToolbox", "ssh"), nil
}

// Open 加载档案。测试应传入沙箱 Dir，并隔离用户配置环境变量。
func Open(cfg Config) (*Service, error) {
	if cfg.Now == nil {
		cfg.Now = time.Now
	}
	if cfg.After == nil {
		cfg.After = time.After
	}
	if cfg.Runner == nil {
		cfg.Runner = newSystemRunner()
	}
	dir := cfg.Dir
	if dir == "" {
		resolved, err := DefaultDir()
		if err != nil {
			return nil, err
		}
		dir = resolved
	}
	svc := &Service{
		dir:      dir,
		runner:   cfg.Runner,
		now:      cfg.Now,
		after:    cfg.After,
		desktop:  cfg.Desktop,
		log:      cfg.Logger,
		settings: Settings{ConfirmTimeoutSec: defaultConfirmTimeout, CommandTimeoutSec: defaultCommandTimeout},
		runtime:  map[string]*runtimeExec{},
	}
	if err := svc.ensureDirs(); err != nil {
		return nil, err
	}
	if err := svc.load(); err != nil {
		return nil, err
	}
	return svc, nil
}

func (s *Service) SetRunner(runner Runner) {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.runner = runner
}

func (s *Service) SetDesktopReady(fn func() bool) {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.desktop = fn
}

func (s *Service) SetLogger(logger Logger) {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.log = logger
}

func (s *Service) SetAfter(after func(time.Duration) <-chan time.Time) {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.after = after
}

func (s *Service) audit(method string) {
	if s.log != nil {
		s.log.Printf("method=%s", method)
	}
}

func (s *Service) stamp() string { return s.now().UTC().Format(time.RFC3339) }

func (s *Service) confirmTimeout() time.Duration {
	sec := s.settings.ConfirmTimeoutSec
	if !validConfirmTimeout(sec) {
		sec = defaultConfirmTimeout
	}
	return time.Duration(sec) * time.Second
}

func (s *Service) commandTimeout() time.Duration {
	sec := s.settings.CommandTimeoutSec
	if !validCommandTimeout(sec) {
		sec = defaultCommandTimeout
	}
	return time.Duration(sec) * time.Second
}

func (s *Service) wake(id string) {
	if rt := s.runtime[id]; rt != nil {
		rt.wake()
	}
}

func (s *Service) armTimer(id string, wait time.Duration) {
	after := s.after
	if after == nil {
		after = time.After
	}
	go func() {
		<-after(wait)
		s.expire(id)
	}()
}

func (s *Service) expire(id string) {
	s.mu.Lock()
	defer s.mu.Unlock()
	ex := s.execution(id)
	if ex == nil || ex.Status != StatusPending {
		return
	}
	ex.Status = StatusTimedOut
	ex.ResultSummary = "确认超时"
	ex.UpdatedAt = s.stamp()
	s.wake(id)
	_ = s.saveLocked()
}

func (s *Service) ListKeys(actor, purpose string) ([]Key, error) {
	if err := allowDeveloper(actor); err != nil {
		return nil, err
	}
	if purpose != "" && !validPurpose(purpose) {
		return nil, codeErr(CodeInvalid, "purpose invalid")
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	items := make([]Key, 0)
	for _, key := range s.state.Keys {
		if purpose == "" || key.Purpose == purpose {
			items = append(items, key)
		}
	}
	return items, nil
}

func (s *Service) PublicKey(actor, id string) (PublicKeyResult, error) {
	if err := allowDeveloper(actor); err != nil {
		return PublicKeyResult{}, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	idx := s.keyIndex(id)
	if idx < 0 {
		return PublicKeyResult{}, codeErr(CodeKeyNotFound, "key not found")
	}
	key := s.state.Keys[idx]
	return PublicKeyResult{ID: key.ID, PublicKey: key.PublicKey}, nil
}

func (s *Service) GenerateKey(actor, purpose, algorithm string, confirm bool) (Key, error) {
	if err := allowDeveloper(actor); err != nil {
		return Key{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Key{}, err
	}
	if !validPurpose(purpose) || !validAlgorithm(algorithm) {
		return Key{}, codeErr(CodeInvalid, "key request invalid")
	}
	if algorithm == "" {
		algorithm = AlgoED25519
	}
	pemBytes, publicKey, err := generatePrivateKey(algorithm)
	if err != nil {
		return Key{}, err
	}
	return s.storeNewKey(purpose, algorithm, publicKey, pemBytes, "ssh.key.generate")
}

func (s *Service) ImportKey(actor, purpose, privateKey string, confirm bool) (key Key, err error) {
	if err := allowDeveloper(actor); err != nil {
		return Key{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Key{}, err
	}
	if !validPurpose(purpose) {
		return Key{}, codeErr(CodeInvalid, "purpose invalid")
	}
	defer func() { privateKey = "" }()
	pemBytes, algorithm, publicKey, err := parsePrivateKey(privateKey)
	if err != nil {
		return Key{}, err
	}
	return s.storeNewKey(purpose, algorithm, publicKey, pemBytes, "ssh.key.import")
}

func (s *Service) storeNewKey(purpose, algorithm, publicKey string, pemBytes []byte, method string) (Key, error) {
	id, err := newID()
	if err != nil {
		return Key{}, err
	}
	if !safeID(id) {
		return Key{}, codeErr(CodeInvalid, "id rejected")
	}
	if err := s.ensureDirs(); err != nil {
		return Key{}, err
	}
	path := s.keyPath(id)
	if err := writeRestricted(path, pemBytes); err != nil {
		return Key{}, err
	}
	now := s.stamp()
	key := Key{
		ID: id, Purpose: purpose, PublicKey: publicKey, Algorithm: algorithm,
		Status: KeyActive, CreatedAt: now, UpdatedAt: now,
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	s.audit(method)
	s.state.Keys = append(s.state.Keys, key)
	if err := s.saveLocked(); err != nil {
		s.state.Keys = s.state.Keys[:len(s.state.Keys)-1]
		_ = os.Remove(path)
		return Key{}, err
	}
	return key, nil
}

func (s *Service) SetKeyStatus(actor, id, status string, confirm bool) (Key, error) {
	if err := allowDeveloper(actor); err != nil {
		return Key{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Key{}, err
	}
	if !validKeyStatus(status) {
		return Key{}, codeErr(CodeInvalid, "status invalid")
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	idx := s.keyIndex(id)
	if idx < 0 {
		return Key{}, codeErr(CodeKeyNotFound, "key not found")
	}
	if s.state.Keys[idx].Status == status {
		return s.state.Keys[idx], nil
	}
	s.state.Keys[idx].Status = status
	s.state.Keys[idx].UpdatedAt = s.stamp()
	if err := s.saveLocked(); err != nil {
		return Key{}, err
	}
	return s.state.Keys[idx], nil
}

func (s *Service) ListHosts(actor string) ([]Host, error) {
	if err := allowDeveloper(actor); err != nil {
		return nil, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	return append([]Host{}, s.state.Hosts...), nil
}

func (s *Service) GetHost(actor, id string) (Host, error) {
	if err := allowDeveloper(actor); err != nil {
		return Host{}, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	idx := s.hostIndex(id)
	if idx < 0 {
		return Host{}, codeErr(CodeHostNotFound, "host not found")
	}
	return s.state.Hosts[idx], nil
}

func (s *Service) SaveHost(actor string, in HostInput, confirm bool) (Host, error) {
	if err := allowDeveloper(actor); err != nil {
		return Host{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Host{}, err
	}
	port, err := normalizePort(in.Port)
	if err != nil {
		return Host{}, err
	}
	if !validAlias(in.Alias) {
		return Host{}, codeErr(CodeInvalid, "alias invalid")
	}
	if err := validEndpoint(in.Address, in.LoginUser); err != nil {
		return Host{}, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	if err := s.requireActiveKey(in.KeyID, PurposeHostLogin); err != nil {
		return Host{}, err
	}
	if other := s.hostByAlias(in.Alias); other != nil && other.ID != in.ID {
		return Host{}, codeErr(CodeAliasTaken, "alias already used")
	}
	now := s.stamp()
	if in.ID == "" {
		id, err := newID()
		if err != nil {
			return Host{}, err
		}
		host := Host{
			ID: id, Alias: in.Alias, Address: in.Address, Port: port, LoginUser: in.LoginUser,
			KeyID: in.KeyID, PasswordPresence: PasswordUnset, Status: HostEnabled,
			Connectivity: ConnectivityUnknown, CreatedAt: now, UpdatedAt: now,
		}
		s.state.Hosts = append(s.state.Hosts, host)
		if err := s.saveLocked(); err != nil {
			s.state.Hosts = s.state.Hosts[:len(s.state.Hosts)-1]
			return Host{}, err
		}
		return host, nil
	}
	idx := s.hostIndex(in.ID)
	if idx < 0 {
		return Host{}, codeErr(CodeHostNotFound, "host not found")
	}
	host := &s.state.Hosts[idx]
	host.Alias = in.Alias
	host.Address = in.Address
	host.Port = port
	host.LoginUser = in.LoginUser
	host.KeyID = in.KeyID
	host.UpdatedAt = now
	if err := s.saveLocked(); err != nil {
		return Host{}, err
	}
	return *host, nil
}

func (s *Service) SetHostStatus(actor, id, status string, confirm bool) (Host, error) {
	if err := allowDeveloper(actor); err != nil {
		return Host{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Host{}, err
	}
	if !validHostStatus(status) {
		return Host{}, codeErr(CodeInvalid, "status invalid")
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	idx := s.hostIndex(id)
	if idx < 0 {
		return Host{}, codeErr(CodeHostNotFound, "host not found")
	}
	if s.state.Hosts[idx].Status == status {
		return s.state.Hosts[idx], nil
	}
	s.state.Hosts[idx].Status = status
	s.state.Hosts[idx].UpdatedAt = s.stamp()
	if err := s.saveLocked(); err != nil {
		return Host{}, err
	}
	return s.state.Hosts[idx], nil
}

func (s *Service) ProbeHost(actor, id string, confirm bool) (ProbeResult, error) {
	if err := allowDeveloper(actor); err != nil {
		return ProbeResult{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return ProbeResult{}, err
	}
	s.mu.Lock()
	idx := s.hostIndex(id)
	if idx < 0 {
		s.mu.Unlock()
		return ProbeResult{}, codeErr(CodeHostNotFound, "host not found")
	}
	if s.state.Hosts[idx].Status != HostEnabled {
		s.mu.Unlock()
		return ProbeResult{}, codeErr(CodeHostDisabled, "host disabled")
	}
	if err := s.requireActiveKey(s.state.Hosts[idx].KeyID, PurposeHostLogin); err != nil {
		s.mu.Unlock()
		return ProbeResult{}, err
	}
	req := s.runRequest(s.state.Hosts[idx], OpProbe, "", "", "")
	runner := s.runner
	timeout := s.commandTimeout()
	s.mu.Unlock()

	ctx, cancel := context.WithTimeout(context.Background(), timeout)
	defer cancel()
	result, runErr := runner.Run(ctx, req)

	s.mu.Lock()
	defer s.mu.Unlock()
	idx = s.hostIndex(id)
	if idx < 0 {
		return ProbeResult{}, codeErr(CodeHostNotFound, "host not found")
	}
	if errorsIsClientMissing(runErr) {
		s.markConnectivity(idx, false)
		_ = s.saveLocked()
		return ProbeResult{}, codeErr(CodeClientMissing, "local ssh client not found")
	}
	if runErr != nil || result.TimedOut || result.TooLarge || result.ExitCode != 0 {
		s.markConnectivity(idx, false)
		_ = s.saveLocked()
		return ProbeResult{}, codeErr(CodeSSHFailed, "connection failed")
	}
	s.markConnectivity(idx, true)
	if err := s.saveLocked(); err != nil {
		return ProbeResult{}, err
	}
	return ProbeResult{ID: id, Connectivity: ConnectivityOK}, nil
}

func (s *Service) SetPassword(actor, hostID, password string, confirm bool) (host Host, err error) {
	if err := allowDeveloper(actor); err != nil {
		return Host{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Host{}, err
	}
	defer func() { password = "" }()
	if password == "" || strings.ContainsRune(password, 0) || len(password) > 1024 {
		return Host{}, codeErr(CodeInvalid, "password required")
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	s.audit("ssh.password.set")
	idx := s.hostIndex(hostID)
	if idx < 0 {
		return Host{}, codeErr(CodeHostNotFound, "host not found")
	}
	if err := s.ensureDirs(); err != nil {
		return Host{}, err
	}
	if err := writeRestricted(s.secretPath(hostID), []byte(password)); err != nil {
		return Host{}, err
	}
	s.state.Hosts[idx].PasswordPresence = PasswordSet
	s.state.Hosts[idx].UpdatedAt = s.stamp()
	if err := s.saveLocked(); err != nil {
		return Host{}, err
	}
	return s.state.Hosts[idx], nil
}

func (s *Service) ClearPassword(actor, hostID string, confirm bool) (Host, error) {
	if err := allowDeveloper(actor); err != nil {
		return Host{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Host{}, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	idx := s.hostIndex(hostID)
	if idx < 0 {
		return Host{}, codeErr(CodeHostNotFound, "host not found")
	}
	_ = os.Remove(s.secretPath(hostID))
	if s.state.Hosts[idx].PasswordPresence == PasswordUnset {
		return s.state.Hosts[idx], nil
	}
	s.state.Hosts[idx].PasswordPresence = PasswordUnset
	s.state.Hosts[idx].UpdatedAt = s.stamp()
	if err := s.saveLocked(); err != nil {
		return Host{}, err
	}
	return s.state.Hosts[idx], nil
}

func (s *Service) ListRepos(actor string) ([]Repo, error) {
	if err := allowDeveloper(actor); err != nil {
		return nil, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	return append([]Repo{}, s.state.Repos...), nil
}

func (s *Service) SaveRepo(actor string, in RepoInput, confirm bool) (Repo, error) {
	if err := allowDeveloper(actor); err != nil {
		return Repo{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Repo{}, err
	}
	if !validLabel(in.Platform) || !validLabel(in.AccountOrRepo) {
		return Repo{}, codeErr(CodeInvalid, "repo request invalid")
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	if err := s.requireActiveKey(in.KeyID, PurposeRepo); err != nil {
		return Repo{}, err
	}
	now := s.stamp()
	if in.ID == "" {
		id, err := newID()
		if err != nil {
			return Repo{}, err
		}
		repo := Repo{ID: id, Platform: in.Platform, AccountOrRepo: in.AccountOrRepo, KeyID: in.KeyID, CreatedAt: now, UpdatedAt: now}
		s.state.Repos = append(s.state.Repos, repo)
		if err := s.saveLocked(); err != nil {
			s.state.Repos = s.state.Repos[:len(s.state.Repos)-1]
			return Repo{}, err
		}
		return repo, nil
	}
	idx := s.repoIndex(in.ID)
	if idx < 0 {
		return Repo{}, codeErr(CodeInvalid, "repo not found")
	}
	s.state.Repos[idx].Platform = in.Platform
	s.state.Repos[idx].AccountOrRepo = in.AccountOrRepo
	s.state.Repos[idx].KeyID = in.KeyID
	s.state.Repos[idx].UpdatedAt = now
	if err := s.saveLocked(); err != nil {
		return Repo{}, err
	}
	return s.state.Repos[idx], nil
}

func (s *Service) ListGrants(actor string) ([]Grant, error) {
	if err := allowDeveloper(actor); err != nil {
		return nil, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	items := make([]Grant, len(s.state.Grants))
	for i, grant := range s.state.Grants {
		items[i] = grant
		items[i].Ops = append([]string{}, grant.Ops...)
	}
	return items, nil
}

func (s *Service) CreateGrant(actor, alias string, ops []string, confirm bool) (Grant, error) {
	if err := allowDeveloper(actor); err != nil {
		return Grant{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Grant{}, err
	}
	normalized, err := normalizeOps(ops)
	if err != nil {
		return Grant{}, err
	}
	if !validAlias(alias) {
		return Grant{}, codeErr(CodeInvalid, "alias invalid")
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	host := s.hostByAlias(alias)
	if host == nil {
		return Grant{}, codeErr(CodeHostNotFound, "host not found")
	}
	if host.Status != HostEnabled {
		return Grant{}, codeErr(CodeHostDisabled, "host disabled")
	}
	now := s.stamp()
	id, err := newID()
	if err != nil {
		return Grant{}, err
	}
	grant := Grant{ID: id, HostAlias: alias, Ops: normalized, Status: GrantActive, CreatedAt: now, UpdatedAt: now}
	s.state.Grants = append(s.state.Grants, grant)
	if err := s.saveLocked(); err != nil {
		s.state.Grants = s.state.Grants[:len(s.state.Grants)-1]
		return Grant{}, err
	}
	return grant, nil
}

func (s *Service) UpdateGrant(actor, id string, ops []string, confirm bool) (Grant, error) {
	if err := allowDeveloper(actor); err != nil {
		return Grant{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Grant{}, err
	}
	normalized, err := normalizeOps(ops)
	if err != nil {
		return Grant{}, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	idx := s.grantIndex(id)
	if idx < 0 {
		return Grant{}, codeErr(CodeGrantNotFound, "grant not found")
	}
	if s.state.Grants[idx].Status == GrantRevoked {
		return Grant{}, codeErr(CodeGrantRevoked, "grant revoked")
	}
	s.state.Grants[idx].Ops = normalized
	s.state.Grants[idx].UpdatedAt = s.stamp()
	if err := s.saveLocked(); err != nil {
		return Grant{}, err
	}
	grant := s.state.Grants[idx]
	grant.Ops = append([]string{}, grant.Ops...)
	return grant, nil
}

func (s *Service) SetGrantStatus(actor, id, status string, confirm bool) (Grant, error) {
	if err := allowDeveloper(actor); err != nil {
		return Grant{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Grant{}, err
	}
	if !validGrantStatus(status) {
		return Grant{}, codeErr(CodeInvalid, "status invalid")
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	idx := s.grantIndex(id)
	if idx < 0 {
		return Grant{}, codeErr(CodeGrantNotFound, "grant not found")
	}
	if s.state.Grants[idx].Status == status {
		grant := s.state.Grants[idx]
		grant.Ops = append([]string{}, grant.Ops...)
		return grant, nil
	}
	s.state.Grants[idx].Status = status
	s.state.Grants[idx].UpdatedAt = s.stamp()
	if err := s.saveLocked(); err != nil {
		return Grant{}, err
	}
	grant := s.state.Grants[idx]
	grant.Ops = append([]string{}, grant.Ops...)
	return grant, nil
}

func (s *Service) GetSettings(actor string) (Settings, error) {
	if err := allowDeveloper(actor); err != nil {
		return Settings{}, err
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.settings, nil
}

func (s *Service) SetSettings(actor string, in Settings, confirm bool) (Settings, error) {
	if err := allowDeveloper(actor); err != nil {
		return Settings{}, err
	}
	if err := requireConfirm(confirm); err != nil {
		return Settings{}, err
	}
	if !validConfirmTimeout(in.ConfirmTimeoutSec) || !validCommandTimeout(in.CommandTimeoutSec) {
		return Settings{}, codeErr(CodeInvalid, "timeout out of range")
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.settings == in {
		return s.settings, nil
	}
	s.settings = in
	if err := s.saveSettingsLocked(); err != nil {
		return Settings{}, err
	}
	return s.settings, nil
}

func allowDeveloper(actor string) error {
	if actor == "client" || actor == "cli" {
		return nil
	}
	return codeErr(CodeActor, "actor forbidden")
}

func allowMCP(actor string) error {
	if actor == "mcp" {
		return nil
	}
	return codeErr(CodeActor, "actor forbidden")
}

func allowExecutionReader(actor string) error {
	if actor == "client" || actor == "cli" || actor == "mcp" {
		return nil
	}
	return codeErr(CodeActor, "actor forbidden")
}

func requireConfirm(confirm bool) error {
	if !confirm {
		return errConfirm()
	}
	return nil
}

func newID() (string, error) {
	buf := make([]byte, 16)
	if _, err := rand.Read(buf); err != nil {
		return "", err
	}
	return base64.RawURLEncoding.EncodeToString(buf), nil
}

func safeID(id string) bool {
	if id == "" || id == "." || id == ".." {
		return false
	}
	return !strings.ContainsAny(id, `/\`)
}

func validEndpoint(address, user string) error {
	if address == "" || user == "" || len(address) > 255 || len(user) > 64 {
		return codeErr(CodeInvalid, "endpoint invalid")
	}
	if strings.ContainsAny(address, " \t\r\n@") || strings.ContainsAny(user, " \t\r\n@") {
		return codeErr(CodeInvalid, "endpoint invalid")
	}
	return nil
}

func validLabel(value string) bool {
	return value != "" && len(value) <= 512 && !strings.ContainsAny(value, "\r\n\x00")
}

func (s *Service) keyIndex(id string) int {
	for i := range s.state.Keys {
		if s.state.Keys[i].ID == id {
			return i
		}
	}
	return -1
}

func (s *Service) hostIndex(id string) int {
	for i := range s.state.Hosts {
		if s.state.Hosts[i].ID == id {
			return i
		}
	}
	return -1
}

func (s *Service) hostByAlias(alias string) *Host {
	for i := range s.state.Hosts {
		if s.state.Hosts[i].Alias == alias {
			return &s.state.Hosts[i]
		}
	}
	return nil
}

func (s *Service) repoIndex(id string) int {
	for i := range s.state.Repos {
		if s.state.Repos[i].ID == id {
			return i
		}
	}
	return -1
}

func (s *Service) grantIndex(id string) int {
	for i := range s.state.Grants {
		if s.state.Grants[i].ID == id {
			return i
		}
	}
	return -1
}

func (s *Service) execution(id string) *persistedExecution {
	for i := range s.state.Executions {
		if s.state.Executions[i].ID == id {
			return &s.state.Executions[i]
		}
	}
	return nil
}

func (s *Service) requireActiveKey(id, purpose string) error {
	idx := s.keyIndex(id)
	if idx < 0 {
		return codeErr(CodeKeyNotFound, "key not found")
	}
	key := s.state.Keys[idx]
	if key.Purpose != purpose {
		return codeErr(CodePurposeMismatch, "key purpose mismatch")
	}
	if key.Status != KeyActive {
		return codeErr(CodeKeyRetired, "key retired")
	}
	return nil
}

func (s *Service) grantDecision(alias, op string) error {
	active := false
	for _, grant := range s.state.Grants {
		if grant.HostAlias != alias || grant.Status != GrantActive {
			continue
		}
		active = true
		for _, allowed := range grant.Ops {
			if allowed == op {
				return nil
			}
		}
	}
	if active {
		return codeErr(CodeOpNotAllowed, "op not allowed")
	}
	return codeErr(CodeGrantNotFound, "grant not found")
}

func (s *Service) markConnectivity(idx int, ok bool) {
	if ok {
		s.state.Hosts[idx].Connectivity = ConnectivityOK
	} else {
		s.state.Hosts[idx].Connectivity = ConnectivityFailed
	}
	s.state.Hosts[idx].ConnectivityCheckedAt = s.stamp()
	s.state.Hosts[idx].UpdatedAt = s.state.Hosts[idx].ConnectivityCheckedAt
}

func (s *Service) runRequest(host Host, op, command, localPath, remotePath string) RunRequest {
	port := host.Port
	if port == 0 {
		port = 22
	}
	req := RunRequest{
		Op: op, Address: host.Address, Port: port, LoginUser: host.LoginUser,
		KeyPath: s.keyPath(host.KeyID), Command: command, LocalPath: localPath, RemotePath: remotePath,
		WorkDir: s.dir, KnownHostsPath: s.knownHostsPath(),
	}
	if host.PasswordPresence == PasswordSet {
		req.SecretPath = s.secretPath(host.ID)
	}
	return req
}

func parseStamp(value string) (time.Time, error) {
	return time.Parse(time.RFC3339, value)
}

func errorsIsClientMissing(err error) bool {
	return err != nil && (err == errClientMissing || codeOf(err) == CodeClientMissing)
}
