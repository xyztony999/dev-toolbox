package main

import (
	"bufio"
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"strings"
	"time"

	"dev-toolbox/internal/ipc"
)

func runMCP(ctx context.Context, args []string) int {
	if len(args) != 0 {
		return usage("mcp")
	}
	return runMCPWith(ctx, os.Stdin, os.Stdout, func() (rpcCall, func(), error) {
		return connectCaller(ctx, "mcp")
	})
}

func runMCPWith(ctx context.Context, in io.Reader, out io.Writer, dial func() (rpcCall, func(), error)) int {
	call, closeFn, err := dial()
	if err != nil {
		fmt.Fprintln(os.Stderr, err.Error())
		return exitFromError(err)
	}
	defer closeFn()
	if err := serveMCP(ctx, in, out, call); err != nil && !errors.Is(err, io.EOF) {
		fmt.Fprintln(os.Stderr, err.Error())
		return 5
	}
	return 0
}

func serveMCP(ctx context.Context, in io.Reader, out io.Writer, call rpcCall) error {
	reader := bufio.NewReader(in)
	framed := false
	for {
		body, sawFrame, err := readMCPMessage(reader)
		if err != nil {
			return err
		}
		if sawFrame {
			framed = true
		}
		var msg struct {
			ID     *json.RawMessage `json:"id"`
			Method string           `json:"method"`
			Params json.RawMessage  `json:"params"`
		}
		if err := json.Unmarshal(body, &msg); err != nil {
			continue
		}
		if msg.ID == nil {
			continue
		}
		result, rpcErr := dispatchMCP(ctx, call, msg.Method, msg.Params)
		response := map[string]any{"jsonrpc": "2.0", "id": msg.ID}
		if rpcErr != nil {
			response["error"] = rpcErr
		} else {
			response["result"] = result
		}
		if err := writeMCPMessage(out, response, framed); err != nil {
			return err
		}
	}
}

func dispatchMCP(ctx context.Context, call rpcCall, method string, params json.RawMessage) (any, any) {
	switch method {
	case "initialize":
		version := "2024-11-05"
		var init struct {
			ProtocolVersion string `json:"protocolVersion"`
		}
		_ = json.Unmarshal(params, &init)
		if init.ProtocolVersion != "" {
			version = init.ProtocolVersion
		}
		return map[string]any{
			"protocolVersion": version,
			"capabilities":    map[string]any{"tools": map[string]any{}},
			"serverInfo":      map[string]any{"name": "dev-toolbox-ssh", "version": ipc.ServiceVersion},
		}, nil
	case "ping":
		return map[string]any{}, nil
	case "tools/list":
		return map[string]any{"tools": mcpTools()}, nil
	case "tools/call":
		return callMCPTool(ctx, call, params), nil
	default:
		return nil, map[string]any{"code": -32601, "message": "method not found"}
	}
}

func mcpTools() []map[string]any {
	note := "只传主机别名，不要传地址、口令或私钥。调用会阻塞到本机用户确认或超时。"
	return []map[string]any{
		tool("ssh_probe", "按主机别名测试连通。"+note, map[string]any{
			"hostAlias": map[string]string{"type": "string"},
		}, "hostAlias"),
		tool("ssh_exec", "按主机别名执行远程命令。"+note, map[string]any{
			"hostAlias": map[string]string{"type": "string"},
			"command":   map[string]string{"type": "string"},
		}, "hostAlias", "command"),
		tool("ssh_upload", "按主机别名上传本地文件。"+note, map[string]any{
			"hostAlias":  map[string]string{"type": "string"},
			"localPath":  map[string]string{"type": "string"},
			"remotePath": map[string]string{"type": "string"},
		}, "hostAlias", "localPath", "remotePath"),
		tool("ssh_download", "按主机别名下载远程文件。"+note, map[string]any{
			"hostAlias":  map[string]string{"type": "string"},
			"remotePath": map[string]string{"type": "string"},
		}, "hostAlias", "remotePath"),
	}
}

func tool(name, description string, properties map[string]any, required ...string) map[string]any {
	return map[string]any{
		"name":        name,
		"description": description,
		"inputSchema": map[string]any{
			"type":                 "object",
			"properties":           properties,
			"required":             required,
			"additionalProperties": false,
		},
	}
}

func callMCPTool(ctx context.Context, call rpcCall, params json.RawMessage) map[string]any {
	var req struct {
		Name      string         `json:"name"`
		Arguments map[string]any `json:"arguments"`
	}
	if err := json.Unmarshal(params, &req); err != nil {
		return mcpText(true, "SSH_INVALID_REQUEST")
	}
	alias, _ := req.Arguments["hostAlias"].(string)
	command, _ := req.Arguments["command"].(string)
	localPath, _ := req.Arguments["localPath"].(string)
	remotePath, _ := req.Arguments["remotePath"].(string)
	op := ""
	start := map[string]any{"hostAlias": alias}
	switch req.Name {
	case "ssh_probe":
		op = "probe"
	case "ssh_exec":
		op = "exec"
		start["command"] = command
	case "ssh_upload":
		op = "upload"
		start["localPath"] = localPath
		start["remotePath"] = remotePath
	case "ssh_download":
		op = "download"
		start["remotePath"] = remotePath
	default:
		return mcpText(true, "SSH_INVALID_REQUEST")
	}
	start["op"] = op
	raw, err := call(ctx, "ssh.execution.start", start)
	if err != nil {
		return mcpText(true, safeRPCText(err))
	}
	var started struct {
		ID string `json:"id"`
	}
	if err := json.Unmarshal(raw, &started); err != nil || started.ID == "" {
		return mcpText(true, "SSH_SSH_FAILED")
	}
	waitRaw, err := call(ctx, "ssh.execution.wait", map[string]any{"id": started.ID})
	if err != nil {
		if ctx.Err() != nil {
			cctx, cancel := context.WithTimeout(context.Background(), 3*time.Second)
			_, _ = call(cctx, "ssh.execution.cancel", map[string]any{"id": started.ID})
			cancel()
		}
		return mcpText(true, safeRPCText(err))
	}
	return mcpText(false, string(waitRaw))
}

func mcpText(isError bool, text string) map[string]any {
	return map[string]any{
		"content": []map[string]string{{"type": "text", "text": text}},
		"isError": isError,
	}
}

func safeRPCText(err error) string {
	text := strings.TrimSpace(err.Error())
	if text == "" {
		return "SSH_SSH_FAILED"
	}
	return text
}

func readMCPMessage(r *bufio.Reader) ([]byte, bool, error) {
	for {
		peek, err := r.Peek(1)
		if err != nil {
			return nil, false, err
		}
		if peek[0] == ' ' || peek[0] == '\n' || peek[0] == '\r' || peek[0] == '\t' {
			if _, err := r.ReadByte(); err != nil {
				return nil, false, err
			}
			continue
		}
		if peek[0] == '{' {
			line, err := r.ReadBytes('\n')
			if err != nil && !errors.Is(err, io.EOF) {
				return nil, false, err
			}
			line = bytes.TrimSpace(line)
			if len(line) == 0 {
				if err != nil {
					return nil, false, err
				}
				continue
			}
			return line, false, nil
		}
		headers := ""
		for {
			line, err := r.ReadString('\n')
			if err != nil {
				return nil, true, err
			}
			headers += line
			if line == "\r\n" || line == "\n" {
				break
			}
		}
		length := 0
		for _, line := range strings.Split(headers, "\n") {
			line = strings.TrimSpace(line)
			if strings.HasPrefix(strings.ToLower(line), "content-length:") {
				fmt.Sscanf(strings.TrimSpace(line[len("content-length:"):]), "%d", &length)
			}
		}
		if length <= 0 || length > 8<<20 {
			return nil, true, errors.New("invalid mcp frame")
		}
		buf := make([]byte, length)
		if _, err := io.ReadFull(r, buf); err != nil {
			return nil, true, err
		}
		return buf, true, nil
	}
}

func writeMCPMessage(w io.Writer, value any, framed bool) error {
	body, err := json.Marshal(value)
	if err != nil {
		return err
	}
	if framed {
		_, err = fmt.Fprintf(w, "Content-Length: %d\r\n\r\n%s", len(body), body)
		return err
	}
	body = append(body, '\n')
	_, err = w.Write(body)
	return err
}
