package main

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"io"
	"os"
	"strings"
	"testing"

	"dev-toolbox/internal/ipc"
)

func TestSSHUsageDoesNotDial(t *testing.T) {
	called := false
	code := runSSHWith(context.Background(), nil, bytes.NewReader(nil), func(context.Context, string, any) (json.RawMessage, error) {
		called = true
		return nil, errors.New("dialed")
	})
	if code != 2 || called {
		t.Fatalf("code %d called %v", code, called)
	}
}

func TestSSHExitCodeMapping(t *testing.T) {
	cases := map[string]int{
		"CONFIRMATION_REQUIRED": 3,
		"SSH_INVALID_REQUEST":   2,
		"SSH_HOST_ALIAS_TAKEN":  4,
		"SSH_EXECUTION_DECIDED": 4,
		"SSH_SSH_FAILED":        5,
		"SSH_NO_DESKTOP":        5,
	}
	for code, want := range cases {
		if got := exitFromCode(code); got != want {
			t.Fatalf("%s -> %d", code, got)
		}
	}
	if exitFromError(errors.New("open pipe: failed")) != 6 {
		t.Fatal("transport errors must exit 6")
	}
	rpc := &ipc.RPCError{Message: "CONFIRMATION_REQUIRED"}
	if exitFromError(rpc) != 3 {
		t.Fatal("confirmation exit")
	}
}

func TestSSHImportReadsStdinAndDoesNotEchoIt(t *testing.T) {
	const secret = "SUPER-PRIVATE-KEY-MATERIAL"
	var got string
	var method string
	call := func(_ context.Context, name string, params any) (json.RawMessage, error) {
		method = name
		body, _ := params.(map[string]any)
		got, _ = body["privateKey"].(string)
		if body["confirm"] != true {
			t.Fatal("confirm not forwarded")
		}
		return json.Marshal(map[string]string{"id": "k1", "publicKey": "ssh-ed25519 AAAA", "purpose": "repo"})
	}
	stdout := captureStdout(t, func() {
		code := runSSHWith(context.Background(), []string{"key", "import", "--purpose", "repo", "--confirm"}, strings.NewReader(secret), call)
		if code != 0 {
			t.Fatalf("exit %d", code)
		}
	})
	if method != "ssh.key.import" || got != secret {
		t.Fatal("stdin was not passed as the private key param")
	}
	if strings.Contains(stdout, secret) {
		t.Fatal("import echoed the private key")
	}
}

func TestSSHMissingConfirmExits3(t *testing.T) {
	call := func(context.Context, string, any) (json.RawMessage, error) {
		return nil, &ipc.RPCError{Message: "CONFIRMATION_REQUIRED"}
	}
	code := runSSHWith(context.Background(), []string{"key", "generate", "--purpose", "host_login"}, strings.NewReader(""), call)
	if code != 3 {
		t.Fatalf("exit %d", code)
	}
}

func TestMCPToolsAndForwarding(t *testing.T) {
	var seen []struct {
		method string
		params map[string]any
	}
	call := func(_ context.Context, method string, params any) (json.RawMessage, error) {
		body, _ := params.(map[string]any)
		seen = append(seen, struct {
			method string
			params map[string]any
		}{method, body})
		switch method {
		case "ssh.execution.start":
			if _, ok := body["address"]; ok {
				t.Fatal("bridge forwarded an address")
			}
			if _, ok := body["password"]; ok || body["privateKey"] != nil {
				t.Fatal("bridge forwarded a secret")
			}
			return json.RawMessage(`{"id":"e1","status":"pending_confirm"}`), nil
		case "ssh.execution.wait":
			return json.RawMessage(`{"id":"e1","status":"completed","resultSummary":"ok","exitCode":0}`), nil
		default:
			t.Fatalf("unexpected %s", method)
			return nil, nil
		}
	}
	input := strings.Join([]string{
		`{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05"}}`,
		`{"jsonrpc":"2.0","method":"notifications/initialized"}`,
		`{"jsonrpc":"2.0","id":2,"method":"tools/list"}`,
		`{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"ssh_exec","arguments":{"hostAlias":"box","command":"uname","address":"203.0.113.10","password":"hunter2","privateKey":"SECRETKEY"}}}`,
	}, "\n") + "\n"
	var out bytes.Buffer
	if err := serveMCP(context.Background(), strings.NewReader(input), &out, call); err != nil && !errors.Is(err, io.EOF) {
		t.Fatal(err)
	}
	text := out.String()
	if strings.Contains(text, "203.0.113.10") || strings.Contains(text, "hunter2") || strings.Contains(text, "SECRETKEY") {
		t.Fatal("mcp output contains address or secret")
	}
	for _, name := range []string{"ssh_probe", "ssh_exec", "ssh_upload", "ssh_download"} {
		if !strings.Contains(text, name) {
			t.Fatalf("missing tool %s", name)
		}
	}
	if strings.Contains(text, "ssh_admin") {
		t.Fatal("unexpected tool")
	}
	if len(seen) != 2 || seen[0].method != "ssh.execution.start" || seen[1].method != "ssh.execution.wait" {
		t.Fatalf("calls %+v", seen)
	}
	if seen[0].params["hostAlias"] != "box" || seen[0].params["op"] != "exec" || seen[0].params["command"] != "uname" {
		t.Fatalf("start params %+v", seen[0].params)
	}
	if len(seen[0].params) != 3 {
		t.Fatalf("bridge kept extra fields: %+v", seen[0].params)
	}
}

func TestMCPUnreachable(t *testing.T) {
	code := runMCPWith(context.Background(), strings.NewReader(""), io.Discard, func() (rpcCall, func(), error) {
		return nil, nil, errors.New("dial failed")
	})
	if code != 6 {
		t.Fatalf("exit %d", code)
	}
}

func captureStdout(t *testing.T, fn func()) string {
	t.Helper()
	read, write, err := os.Pipe()
	if err != nil {
		t.Fatal(err)
	}
	old := os.Stdout
	os.Stdout = write
	defer func() { os.Stdout = old }()
	fn()
	_ = write.Close()
	body, err := io.ReadAll(read)
	if err != nil {
		t.Fatal(err)
	}
	return string(body)
}
