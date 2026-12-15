package ipc

import (
	"bytes"
	"encoding/json"
	"log"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestSSHActorConfirmAndDesktop(t *testing.T) {
	var logs bytes.Buffer
	svc, root := newTestService(t, func(opts *Options) {
		opts.DebugLog = log.New(&logs, "", 0)
	})
	desktop := newTestConn(svc)
	svc.hub.attach(desktop)
	defer svc.hub.detach(desktop)
	mcp := newTestConn(svc)
	cli := newTestConn(svc)
	if _, err := doHello(t, svc, desktop, "client", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	if _, err := doHello(t, svc, mcp, "mcp", ServiceVersion); err != nil {
		t.Fatal(err)
	}
	if _, err := doHello(t, svc, cli, "cli", ServiceVersion); err != nil {
		t.Fatal(err)
	}

	if _, err := call(t, svc, mcp, "ssh.key.list", `{}`); err == nil || errData(t, err).Data.Code != "SSH_ACTOR_FORBIDDEN" {
		t.Fatalf("mcp list: %v", err)
	}
	if _, err := call(t, svc, desktop, "ssh.execution.start", `{"hostAlias":"box","op":"probe"}`); err == nil || errData(t, err).Data.Code != "SSH_ACTOR_FORBIDDEN" {
		t.Fatalf("client start: %v", err)
	}

	if _, err := call(t, svc, desktop, "ssh.key.generate", `{"purpose":"host_login","algorithm":"ed25519"}`); err == nil || errData(t, err).Data.Code != "CONFIRMATION_REQUIRED" {
		t.Fatalf("missing confirm: %v", err)
	}
	if _, err := os.Stat(filepath.Join(*root, "DevToolbox", "ssh", "state.json")); !os.IsNotExist(err) {
		t.Fatal("missing confirm wrote state")
	}

	raw, err := call(t, svc, desktop, "ssh.key.generate", `{"purpose":"host_login","algorithm":"ed25519","confirm":true}`)
	if err != nil {
		t.Fatal(err)
	}
	encoded, _ := json.Marshal(raw)
	if strings.Contains(string(encoded), "PRIVATE KEY") {
		t.Fatal("generate response contains a private key")
	}
	keyID := raw.(map[string]any)["id"].(string)
	pemBytes := readPrivateKey(t, filepath.Join(*root, "DevToolbox", "ssh", "keys", keyID))

	imported, err := call(t, svc, desktop, "ssh.key.import", `{"purpose":"repo","confirm":true,"privateKey":`+jsonString(string(pemBytes))+`}`)
	if err != nil {
		t.Fatal(err)
	}
	importedRaw, _ := json.Marshal(imported)
	if strings.Contains(string(importedRaw), "PRIVATE KEY") || strings.Contains(logs.String(), "PRIVATE KEY") || strings.Contains(logs.String(), string(privateBody(pemBytes))) {
		t.Fatal("import response or log contains the private key")
	}
	if _, err := call(t, svc, desktop, "ssh.key.import", `{"purpose":"repo","confirm":true,"privateKey":"SUPERSECRETKEY"`); err == nil || strings.Contains(err.Error(), "SUPERSECRETKEY") {
		t.Fatalf("decode error leaked material: %v", err)
	}

	if _, err := call(t, svc, desktop, "ssh.host.save", `{"alias":"box","address":"203.0.113.10","loginUser":"dev","keyId":"`+keyID+`","confirm":true}`); err != nil {
		t.Fatal(err)
	}
	if _, err := call(t, svc, desktop, "ssh.grant.create", `{"hostAlias":"box","ops":["probe"],"confirm":true}`); err != nil {
		t.Fatal(err)
	}

	if _, err := call(t, svc, cli, "channel.subscribe", `{"eventType":"sshConfirm"}`); err != nil {
		t.Fatal(err)
	}
	svc.hub.attach(cli)
	defer svc.hub.detach(cli)
	if _, err := call(t, svc, mcp, "ssh.execution.start", `{"hostAlias":"box","op":"probe"}`); err == nil || errData(t, err).Data.Code != "SSH_NO_DESKTOP" {
		t.Fatalf("cli subscription counted as desktop: %v", err)
	}

	if _, err := call(t, svc, desktop, "channel.subscribe", `{"eventType":"sshConfirm"}`); err != nil {
		t.Fatal(err)
	}
	started, err := call(t, svc, mcp, "ssh.execution.start", `{"hostAlias":"box","op":"probe"}`)
	if err != nil {
		t.Fatal(err)
	}
	if started.(map[string]any)["status"] != "pending_confirm" {
		t.Fatalf("start %+v", started)
	}
	events := pendingEvents(desktop)
	if len(events) != 1 || events[0].notify.Method != NotifySSHConfirm {
		t.Fatalf("events %+v", events)
	}
	if strings.Contains(string(events[0].notify.Params), "203.0.113.10") || strings.Contains(string(events[0].notify.Params), "PRIVATE KEY") {
		t.Fatal("confirm event contains address or private key")
	}
	id := started.(map[string]any)["id"].(string)
	if _, err := call(t, svc, desktop, "ssh.execution.confirm", `{"id":"`+id+`","accept":false}`); err != nil {
		t.Fatal(err)
	}
	if _, err := call(t, svc, desktop, "ssh.execution.confirm", `{"id":"`+id+`","accept":true}`); err == nil || errData(t, err).Data.Code != "SSH_EXECUTION_DECIDED" {
		t.Fatalf("second confirm: %v", err)
	}
}

func readPrivateKey(t *testing.T, path string) []byte {
	t.Helper()
	data, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	return data
}

func privateBody(pemBytes []byte) string {
	for _, line := range bytes.Split(pemBytes, []byte("\n")) {
		if len(line) > 40 && !bytes.HasPrefix(line, []byte("----")) {
			return string(line)
		}
	}
	return ""
}

func jsonString(value string) string {
	raw, _ := json.Marshal(value)
	return string(raw)
}
