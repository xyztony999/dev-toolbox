package sshaccess

import (
	"bytes"
	"context"
	"encoding/json"
	"log"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"testing"
	"time"
)

type scriptedRunner struct {
	mu    sync.Mutex
	calls int
	fn    func(context.Context, RunRequest) (RunResult, error)
}

func (r *scriptedRunner) Run(ctx context.Context, req RunRequest) (RunResult, error) {
	r.mu.Lock()
	r.calls++
	fn := r.fn
	r.mu.Unlock()
	if fn == nil {
		return RunResult{ExitCode: 0, Stdout: "ok"}, nil
	}
	return fn(ctx, req)
}

func (r *scriptedRunner) Calls() int {
	r.mu.Lock()
	defer r.mu.Unlock()
	return r.calls
}

func sandbox(t *testing.T) string {
	t.Helper()
	root := t.TempDir()
	t.Setenv("HOME", root)
	t.Setenv("USERPROFILE", root)
	t.Setenv("APPDATA", filepath.Join(root, "AppData", "Roaming"))
	t.Setenv("LOCALAPPDATA", filepath.Join(root, "AppData", "Local"))
	t.Setenv("XDG_CONFIG_HOME", filepath.Join(root, ".config"))
	return root
}

// requireUserOnly 断言 path 的权限仅限当前用户；失败时附带 DACL 与卷信息等判定依据。
func requireUserOnly(t *testing.T, root, path string, related ...string) {
	t.Helper()
	if err := permissionsAreCurrentUser(path); err != nil {
		t.Fatalf("%v%s", err, permissionDiagnostics(root, append([]string{path}, related...)...))
	}
}

func newSvc(t *testing.T, runner Runner, desktop bool, after func(time.Duration) <-chan time.Time) (*Service, string) {
	t.Helper()
	root := sandbox(t)
	dir := filepath.Join(root, "ssh")
	if runner == nil {
		runner = &scriptedRunner{}
	}
	svc, err := Open(Config{
		Dir:     dir,
		Runner:  runner,
		Desktop: func() bool { return desktop },
		After:   after,
	})
	if err != nil {
		t.Fatalf("Open: %v", err)
	}
	return svc, dir
}

func TestDefaultDirStaysInSandbox(t *testing.T) {
	root := sandbox(t)
	dir, err := DefaultDir()
	if err != nil {
		t.Fatal(err)
	}
	if !strings.HasPrefix(dir, root) {
		t.Fatalf("config dir left the sandbox")
	}
	if strings.Contains(dir, ".ssh") {
		t.Fatalf("config dir points at an ssh user directory")
	}
}

func TestGenerateWithoutConfirmHasNoSideEffect(t *testing.T) {
	svc, dir := newSvc(t, nil, false, nil)
	before, err := os.ReadFile(svc.statePath())
	if err != nil && !os.IsNotExist(err) {
		t.Fatal(err)
	}
	if _, err := svc.GenerateKey("client", PurposeHostLogin, "", false); codeOf(err) != CodeConfirmRequired {
		t.Fatalf("code %v", err)
	}
	if _, err := svc.GenerateKey("mcp", PurposeHostLogin, "", true); codeOf(err) != CodeActor {
		t.Fatalf("actor %v", err)
	}
	after, err := os.ReadFile(svc.statePath())
	if err != nil && !os.IsNotExist(err) {
		t.Fatal(err)
	}
	if !bytes.Equal(before, after) {
		t.Fatal("confirm or forbidden actor wrote state")
	}
	entries, _ := os.ReadDir(filepath.Join(dir, "keys"))
	if len(entries) != 0 {
		t.Fatal("private key file was written")
	}
}

func TestAliasConflictPurposeAndRetiredKey(t *testing.T) {
	svc, _ := newSvc(t, nil, true, nil)
	hostKey, err := svc.GenerateKey("cli", PurposeHostLogin, AlgoED25519, true)
	if err != nil {
		t.Fatal(err)
	}
	repoKey, err := svc.GenerateKey("client", PurposeRepo, "", true)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := svc.SaveHost("client", HostInput{Alias: "box", Address: "203.0.113.10", LoginUser: "dev", KeyID: repoKey.ID}, true); codeOf(err) != CodePurposeMismatch {
		t.Fatalf("purpose %v", err)
	}
	if hosts, _ := svc.ListHosts("client"); len(hosts) != 0 {
		t.Fatal("mismatched key created a host")
	}
	first, err := svc.SaveHost("client", HostInput{Alias: "box", Address: "203.0.113.10", LoginUser: "dev", KeyID: hostKey.ID}, true)
	if err != nil {
		t.Fatal(err)
	}
	stateAfter, err := os.ReadFile(svc.statePath())
	if err != nil {
		t.Fatal(err)
	}
	if _, err := svc.SaveHost("client", HostInput{Alias: "box", Address: "203.0.113.11", LoginUser: "dev", KeyID: hostKey.ID}, true); codeOf(err) != CodeAliasTaken {
		t.Fatalf("alias %v", err)
	}
	stateConflict, _ := os.ReadFile(svc.statePath())
	if !bytes.Equal(stateAfter, stateConflict) {
		t.Fatal("alias conflict wrote state")
	}
	if _, err := svc.SetKeyStatus("client", hostKey.ID, KeyRetired, true); err != nil {
		t.Fatal(err)
	}
	if _, err := svc.SaveHost("client", HostInput{Alias: "other", Address: "203.0.113.12", LoginUser: "dev", KeyID: hostKey.ID}, true); codeOf(err) != CodeKeyRetired {
		t.Fatalf("retired %v", err)
	}
	if _, err := svc.SaveRepo("client", RepoInput{Platform: "git", AccountOrRepo: "example/repo", KeyID: hostKey.ID}, true); codeOf(err) != CodePurposeMismatch {
		t.Fatalf("repo purpose %v", err)
	}
	hosts, _ := svc.ListHosts("client")
	if len(hosts) != 1 || hosts[0].ID != first.ID {
		t.Fatal("retired key created a host")
	}
	if _, err := svc.CreateGrant("client", "box", []string{OpProbe, OpExec}, true); err != nil {
		t.Fatal(err)
	}
	if _, _, err := svc.Start("mcp", "owner", StartInput{HostAlias: "box", Op: OpProbe}); codeOf(err) != CodeKeyRetired {
		t.Fatalf("start retired %v", err)
	}
	if pending, _ := svc.ListPending("client"); len(pending) != 0 {
		t.Fatal("rejected start left a pending execution")
	}
	if _, err := svc.SetKeyStatus("client", hostKey.ID, KeyActive, true); err != nil {
		t.Fatal(err)
	}
	if _, _, err := svc.Start("mcp", "owner", StartInput{HostAlias: "box", Op: OpProbe}); err != nil {
		t.Fatal(err)
	}
}

func TestNoDesktopRejectsWithoutWaiting(t *testing.T) {
	runner := &scriptedRunner{}
	svc, _ := newSvc(t, runner, false, nil)
	prepareHost(t, svc)
	ex, ev, err := svc.Start("mcp", "mcp-1", StartInput{HostAlias: "box", Op: OpProbe})
	if codeOf(err) != CodeNoDesktop || ev != nil {
		t.Fatalf("err %v event %v", err, ev)
	}
	if ex.Status != StatusRejected {
		t.Fatalf("status %s", ex.Status)
	}
	if runner.Calls() != 0 {
		t.Fatal("ssh ran without a desktop")
	}
	got, err := svc.GetExecution("client", ex.ID)
	if err != nil || got.Status != StatusRejected {
		t.Fatalf("stored %+v %v", got, err)
	}
}

func TestConfirmTimeoutAndTerminalConfirm(t *testing.T) {
	ch := make(chan time.Time, 1)
	svc, _ := newSvc(t, &scriptedRunner{}, true, func(time.Duration) <-chan time.Time { return ch })
	prepareHost(t, svc)
	ex, ev, err := svc.Start("mcp", "mcp-1", StartInput{HostAlias: "box", Op: OpExec, Command: "uname"})
	if err != nil || ev == nil || ex.Status != StatusPending {
		t.Fatalf("start %v %+v %v", err, ex, ev)
	}
	if ev.HostAlias != "box" || ev.Op != OpExec || ev.Command != "uname" || ev.Deadline == "" {
		t.Fatalf("event %+v", ev)
	}
	raw, _ := json.Marshal(ev)
	if strings.Contains(string(raw), "203.0.113.10") {
		t.Fatal("confirm event contains the address")
	}
	ch <- time.Now()
	deadline := time.Now().Add(2 * time.Second)
	for {
		got, err := svc.GetExecution("client", ex.ID)
		if err == nil && got.Status == StatusTimedOut {
			break
		}
		if time.Now().After(deadline) {
			t.Fatalf("status %s err %v", got.Status, err)
		}
		time.Sleep(10 * time.Millisecond)
	}
	if _, err := svc.Confirm("client", ex.ID, true); codeOf(err) != CodeExecDecided {
		t.Fatalf("terminal confirm %v", err)
	}
}

func TestFirstConfirmWinsAndSecondIsDecided(t *testing.T) {
	runner := &scriptedRunner{}
	svc, _ := newSvc(t, runner, true, nil)
	prepareHost(t, svc)
	ex, _, err := svc.Start("mcp", "mcp-1", StartInput{HostAlias: "box", Op: OpProbe})
	if err != nil {
		t.Fatal(err)
	}
	errCh := make(chan error, 2)
	var wg sync.WaitGroup
	for i := 0; i < 2; i++ {
		wg.Add(1)
		go func() {
			defer wg.Done()
			_, callErr := svc.Confirm("client", ex.ID, false)
			errCh <- callErr
		}()
	}
	wg.Wait()
	close(errCh)
	decided := 0
	accepted := 0
	for callErr := range errCh {
		switch codeOf(callErr) {
		case "":
			accepted++
		case CodeExecDecided:
			decided++
		default:
			t.Fatalf("confirm %v", callErr)
		}
	}
	if accepted != 1 || decided != 1 {
		t.Fatalf("accepted %d decided %d", accepted, decided)
	}
	if runner.Calls() != 0 {
		t.Fatal("rejected confirm still ran ssh")
	}
	got, _ := svc.GetExecution("client", ex.ID)
	if got.Status != StatusRejected {
		t.Fatalf("status %s", got.Status)
	}
}

func TestResponsesOmitPrivateKeyAndPassword(t *testing.T) {
	var logs bytes.Buffer
	logger := log.New(&logs, "", 0)
	runner := &scriptedRunner{fn: func(context.Context, RunRequest) (RunResult, error) {
		return RunResult{ExitCode: 0, Stdout: "see 203.0.113.10 hunter2"}, nil
	}}
	root := sandbox(t)
	svc, err := Open(Config{Dir: filepath.Join(root, "ssh"), Runner: runner, Desktop: func() bool { return true }, Logger: logger})
	if err != nil {
		t.Fatal(err)
	}
	key, err := svc.GenerateKey("client", PurposeHostLogin, "", true)
	if err != nil {
		t.Fatal(err)
	}
	privatePEM, err := os.ReadFile(svc.keyPath(key.ID))
	if err != nil || !bytes.Contains(privatePEM, []byte("PRIVATE KEY")) {
		t.Fatal("private key file missing")
	}
	requireUserOnly(t, root, svc.keyPath(key.ID), svc.dir)
	host, err := svc.SaveHost("client", HostInput{Alias: "box", Address: "203.0.113.10", LoginUser: "dev", KeyID: key.ID}, true)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := svc.SetPassword("client", host.ID, "hunter2", true); err != nil {
		t.Fatal(err)
	}
	requireUserOnly(t, root, svc.secretPath(host.ID), svc.dir)
	imported, err := svc.ImportKey("client", PurposeRepo, string(privatePEM), true)
	if err != nil {
		t.Fatal(err)
	}
	payload, _ := json.Marshal(map[string]any{"generated": key, "imported": imported, "public": mustPublic(t, svc, key.ID)})
	state, err := os.ReadFile(svc.statePath())
	if err != nil {
		t.Fatal(err)
	}
	requireUserOnly(t, root, svc.statePath(), svc.dir)
	assertNoMaterial(t, string(payload), privatePEM, "hunter2")
	assertNoMaterial(t, string(state), privatePEM, "hunter2")
	assertNoMaterial(t, logs.String(), privatePEM, "hunter2")
	if !bytes.Contains(state, []byte(`"address"`)) {
		t.Fatal("host archive lost the address")
	}
	if _, err := svc.CreateGrant("client", "box", []string{OpExec}, true); err != nil {
		t.Fatal(err)
	}
	ex, ev, err := svc.Start("mcp", "mcp-1", StartInput{HostAlias: "box", Op: OpExec, Command: "uname"})
	if err != nil {
		t.Fatal(err)
	}
	eventRaw, _ := json.Marshal(ev)
	assertNoMaterial(t, string(eventRaw), privatePEM, "hunter2")
	if strings.Contains(string(eventRaw), "203.0.113.10") {
		t.Fatal("event contains the address")
	}
	if _, err := svc.Confirm("client", ex.ID, true); err != nil {
		t.Fatal(err)
	}
	result, err := svc.Wait(context.Background(), "mcp", ex.ID)
	if err != nil {
		t.Fatal(err)
	}
	blob, _ := json.Marshal(result)
	assertNoMaterial(t, string(blob), privatePEM, "hunter2")
	if strings.Contains(string(blob), "203.0.113.10") || strings.Contains(result.ResultSummary, "hunter2") {
		t.Fatal("execution result contains a secret or address")
	}
	gotHost, _ := svc.GetHost("client", host.ID)
	if gotHost.Connectivity != ConnectivityUnknown {
		t.Fatal("exec updated connectivity")
	}
}

func TestDownloadTooLarge(t *testing.T) {
	big := bytes.Repeat([]byte("a"), maxPayloadBytes+1)
	runner := &scriptedRunner{fn: func(context.Context, RunRequest) (RunResult, error) {
		return RunResult{ExitCode: 0, Content: big}, nil
	}}
	svc, _ := newSvc(t, runner, true, nil)
	prepareHost(t, svc)
	if _, err := svc.UpdateGrant("client", mustGrantID(t, svc), []string{OpDownload}, true); err != nil {
		t.Fatal(err)
	}
	ex, _, err := svc.Start("mcp", "mcp-1", StartInput{HostAlias: "box", Op: OpDownload, RemotePath: "/tmp/data"})
	if err != nil {
		t.Fatal(err)
	}
	if _, err := svc.Confirm("client", ex.ID, true); err != nil {
		t.Fatal(err)
	}
	_, err = svc.Wait(context.Background(), "mcp", ex.ID)
	if codeOf(err) != CodePayloadTooLarge {
		t.Fatalf("wait %v", err)
	}
	got, _ := svc.GetExecution("client", ex.ID)
	if got.Status != StatusFailed {
		t.Fatalf("status %s", got.Status)
	}
	state, _ := os.ReadFile(svc.statePath())
	if bytes.Contains(state, bytes.Repeat([]byte("a"), 128)) {
		t.Fatal("oversized download was stored")
	}
	if strings.Contains(err.Error(), "203.0.113.10") {
		t.Fatal("error contains the address")
	}
}

func TestGrantRevokedAtConfirmDoesNotRun(t *testing.T) {
	runner := &scriptedRunner{}
	svc, _ := newSvc(t, runner, true, nil)
	prepareHost(t, svc)
	ex, _, err := svc.Start("mcp", "mcp-1", StartInput{HostAlias: "box", Op: OpProbe})
	if err != nil {
		t.Fatal(err)
	}
	grantID := mustGrantID(t, svc)
	if _, err := svc.SetGrantStatus("client", grantID, GrantRevoked, true); err != nil {
		t.Fatal(err)
	}
	if _, err := svc.Confirm("client", ex.ID, true); codeOf(err) != CodeGrantRevoked {
		t.Fatalf("confirm %v", err)
	}
	if runner.Calls() != 0 {
		t.Fatal("revoked grant still ran")
	}
	got, _ := svc.GetExecution("client", ex.ID)
	if got.Status != StatusRejected {
		t.Fatalf("status %s", got.Status)
	}
}

func prepareHost(t *testing.T, svc *Service) {
	t.Helper()
	key, err := svc.GenerateKey("client", PurposeHostLogin, AlgoED25519, true)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := svc.SaveHost("client", HostInput{Alias: "box", Address: "203.0.113.10", LoginUser: "dev", KeyID: key.ID}, true); err != nil {
		t.Fatal(err)
	}
	if _, err := svc.CreateGrant("client", "box", []string{OpProbe, OpExec, OpUpload, OpDownload}, true); err != nil {
		t.Fatal(err)
	}
}

func mustPublic(t *testing.T, svc *Service, id string) PublicKeyResult {
	t.Helper()
	pub, err := svc.PublicKey("client", id)
	if err != nil {
		t.Fatal(err)
	}
	return pub
}

func mustGrantID(t *testing.T, svc *Service) string {
	t.Helper()
	grants, err := svc.ListGrants("client")
	if err != nil || len(grants) != 1 {
		t.Fatalf("grants %+v %v", grants, err)
	}
	return grants[0].ID
}

func assertNoMaterial(t *testing.T, blob string, privatePEM []byte, password string) {
	t.Helper()
	if strings.Contains(blob, "PRIVATE KEY") || strings.Contains(blob, password) {
		t.Fatal("secret material leaked")
	}
	lines := bytes.Split(privatePEM, []byte("\n"))
	for _, line := range lines {
		if len(line) < 40 || bytes.HasPrefix(line, []byte("----")) {
			continue
		}
		if strings.Contains(blob, string(line)) {
			t.Fatal("private key body leaked")
		}
	}
}
