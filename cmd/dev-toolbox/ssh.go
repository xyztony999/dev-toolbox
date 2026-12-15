package main

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"strconv"
	"strings"

	"dev-toolbox/internal/ipc"
)

func runSSH(ctx context.Context, args []string) int {
	return runSSHWith(ctx, args, os.Stdin, func(ctx context.Context, method string, params any) (json.RawMessage, error) {
		call, closeFn, err := connectCaller(ctx, "cli")
		if err != nil {
			return nil, err
		}
		defer closeFn()
		return call(ctx, method, params)
	})
}

func runSSHWith(ctx context.Context, args []string, stdin io.Reader, call rpcCall) int {
	method, params, readKey, usageLine, ok := parseSSH(args)
	if !ok {
		return usage(usageLine)
	}
	if readKey {
		body, err := io.ReadAll(io.LimitReader(stdin, 1<<20+1))
		if err != nil || len(body) == 0 || len(body) > 1<<20 {
			fmt.Fprintln(os.Stderr, "SSH_INVALID_REQUEST")
			return 2
		}
		params["privateKey"] = string(body)
	}
	raw, err := call(ctx, method, params)
	if err != nil {
		fmt.Fprintln(os.Stderr, err.Error())
		return exitFromError(err)
	}
	var value any
	if err := json.Unmarshal(raw, &value); err != nil {
		fmt.Fprintln(os.Stderr, err.Error())
		return 5
	}
	return output(value)
}

func parseSSH(args []string) (method string, params map[string]any, readKey bool, usageLine string, ok bool) {
	usageLine = "ssh <key|host|grant|execution> ..."
	if len(args) < 2 {
		return "", nil, false, usageLine, false
	}
	flags := parseSSHFlags(args[2:])
	if flags.bad {
		return "", nil, false, usageLine, false
	}
	switch args[0] + " " + args[1] {
	case "key list":
		params = map[string]any{}
		if purpose := flags.values["--purpose"]; purpose != "" {
			params["purpose"] = purpose
		}
		return "ssh.key.list", params, false, "ssh key list [--purpose P]", true
	case "key generate":
		purpose := flags.values["--purpose"]
		if purpose == "" {
			return "", nil, false, "ssh key generate --purpose <host_login|repo> --confirm [--algorithm ed25519|rsa]", false
		}
		params = map[string]any{"purpose": purpose, "confirm": flags.confirm}
		if algorithm := flags.values["--algorithm"]; algorithm != "" {
			params["algorithm"] = algorithm
		}
		return "ssh.key.generate", params, false, "", true
	case "key import":
		purpose := flags.values["--purpose"]
		if purpose == "" {
			return "", nil, false, "ssh key import --purpose <host_login|repo> --confirm", false
		}
		return "ssh.key.import", map[string]any{"purpose": purpose, "confirm": flags.confirm}, true, "", true
	case "host save":
		alias := flags.values["--alias"]
		address := flags.values["--address"]
		user := flags.values["--login-user"]
		keyID := flags.values["--key-id"]
		if alias == "" || address == "" || user == "" || keyID == "" {
			return "", nil, false, "ssh host save --confirm --alias A --address ADDR --login-user U --key-id ID [--port N] [--id ID]", false
		}
		params = map[string]any{
			"alias": alias, "address": address, "loginUser": user, "keyId": keyID, "confirm": flags.confirm,
		}
		if id := flags.values["--id"]; id != "" {
			params["id"] = id
		}
		if raw := flags.values["--port"]; raw != "" {
			port, err := strconv.Atoi(raw)
			if err != nil {
				return "", nil, false, "ssh host save --port <1-65535>", false
			}
			params["port"] = port
		}
		return "ssh.host.save", params, false, "", true
	case "host probe":
		id := flags.values["--id"]
		if id == "" {
			return "", nil, false, "ssh host probe --id ID --confirm", false
		}
		return "ssh.host.probe", map[string]any{"id": id, "confirm": flags.confirm}, false, "", true
	case "grant create":
		alias := flags.values["--alias"]
		if alias == "" || len(flags.ops) == 0 {
			return "", nil, false, "ssh grant create --alias A --op OP [--op OP] --confirm", false
		}
		return "ssh.grant.create", map[string]any{"hostAlias": alias, "ops": flags.ops, "confirm": flags.confirm}, false, "", true
	case "execution confirm":
		id := flags.values["--id"]
		accept := strings.ToLower(flags.values["--accept"])
		if id == "" || (accept != "true" && accept != "false") {
			return "", nil, false, "ssh execution confirm --id ID --accept true|false", false
		}
		return "ssh.execution.confirm", map[string]any{"id": id, "accept": accept == "true"}, false, "", true
	default:
		return "", nil, false, usageLine, false
	}
}

type sshFlagSet struct {
	values  map[string]string
	ops     []string
	confirm bool
	bad     bool
}

func parseSSHFlags(args []string) sshFlagSet {
	flags := sshFlagSet{values: map[string]string{}}
	for i := 0; i < len(args); i++ {
		arg := args[i]
		name, value, consumed, ok := takeFlag(args, i)
		if !ok {
			flags.bad = true
			return flags
		}
		i += consumed
		switch name {
		case "--confirm":
			flags.confirm = true
		case "--op":
			flags.ops = append(flags.ops, value)
		default:
			flags.values[name] = value
		}
		_ = arg
	}
	return flags
}

func takeFlag(args []string, i int) (name, value string, consumed int, ok bool) {
	arg := args[i]
	if !strings.HasPrefix(arg, "--") {
		return "", "", 0, false
	}
	if eq := strings.IndexByte(arg, '='); eq >= 0 {
		return arg[:eq], arg[eq+1:], 0, true
	}
	if arg == "--confirm" {
		return arg, "", 0, true
	}
	if i+1 >= len(args) || strings.HasPrefix(args[i+1], "--") {
		return "", "", 0, false
	}
	return arg, args[i+1], 1, true
}

func exitFromError(err error) int {
	if err == nil {
		return 0
	}
	var rpcErr *ipc.RPCError
	if errors.As(err, &rpcErr) {
		code := ""
		if rpcErr.Data != nil && rpcErr.Data.Code != "" {
			code = rpcErr.Data.Code
		} else {
			code = firstToken(rpcErr.Message)
		}
		return exitFromCode(code)
	}
	return 6
}

func exitFromCode(code string) int {
	switch code {
	case "CONFIRMATION_REQUIRED":
		return 3
	case "SSH_INVALID_REQUEST", "INVALID_REQUEST":
		return 2
	case "SSH_HOST_ALIAS_TAKEN", "SSH_KEY_PURPOSE_MISMATCH", "SSH_KEY_RETIRED",
		"SSH_HOST_DISABLED", "SSH_GRANT_REVOKED", "SSH_OP_NOT_ALLOWED",
		"SSH_EXECUTION_DECIDED", "SSH_KEY_NOT_FOUND", "SSH_HOST_NOT_FOUND",
		"SSH_GRANT_NOT_FOUND", "SSH_ACTOR_FORBIDDEN", "SSH_EXECUTION_NOT_FOUND":
		return 4
	default:
		return 5
	}
}

func firstToken(message string) string {
	fields := strings.Fields(message)
	if len(fields) == 0 {
		return ""
	}
	return strings.TrimRight(fields[0], ":")
}
