package sshaccess

import (
	"bytes"
	"context"
	"errors"
	"io"
	"os"
	"os/exec"
	"runtime"
	"strconv"
	"strings"
)

// Runner 是可替换的 SSH 调用。测试注入假实现，不连接真实主机。
type Runner interface {
	Run(ctx context.Context, req RunRequest) (RunResult, error)
}

// RunnerFunc 便于测试注入。
type RunnerFunc func(context.Context, RunRequest) (RunResult, error)

func (f RunnerFunc) Run(ctx context.Context, req RunRequest) (RunResult, error) {
	return f(ctx, req)
}

// RunRequest 是一次系统 ssh 调用。口令不在这个结构里：需要口令时只给
// 已封存文件的路径，由 SSH_ASKPASS 读取，不进入 argv。
type RunRequest struct {
	Op             string
	Address        string
	Port           int
	LoginUser      string
	KeyPath        string
	SecretPath     string
	Command        string
	LocalPath      string
	RemotePath     string
	WorkDir        string
	KnownHostsPath string
}

// RunResult 是 ssh 进程的结果。Content 仅下载使用。
type RunResult struct {
	ExitCode int
	Stdout   string
	Stderr   string
	Content  []byte
	TooLarge bool
	TimedOut bool
}

var (
	errClientMissing = errors.New("ssh client missing")
	errPayloadTooBig = errors.New("payload too large")
	errLocalFile     = errors.New("local file unreadable")
)

type systemRunner struct{}

func newSystemRunner() Runner { return systemRunner{} }

func (systemRunner) Run(ctx context.Context, req RunRequest) (RunResult, error) {
	sshPath, err := exec.LookPath("ssh")
	if err != nil {
		return RunResult{}, errClientMissing
	}
	if req.KnownHostsPath != "" {
		if _, statErr := os.Stat(req.KnownHostsPath); errors.Is(statErr, os.ErrNotExist) {
			if writeErr := writeRestricted(req.KnownHostsPath, nil); writeErr != nil {
				return RunResult{}, writeErr
			}
		}
	}
	askpass, _ := os.Executable()
	args, extraEnv, err := sshCommand(req, askpass)
	if err != nil {
		return RunResult{}, err
	}
	cmd := exec.CommandContext(ctx, sshPath, args...)
	if req.WorkDir != "" {
		cmd.Dir = req.WorkDir
	}
	cmd.Env = append(os.Environ(), extraEnv...)
	// 父进程环境里可能已有询问程序变量；以本次显式设置为准。
	if req.SecretPath == "" {
		cmd.Env = dropEnv(cmd.Env, "SSH_ASKPASS", "SSH_ASKPASS_REQUIRE", "DEVTOOLBOX_SSH_ASKPASS", "DEVTOOLBOX_SSH_ASKPASS_FILE")
	}
	var stdout, stderr bytes.Buffer
	switch req.Op {
	case OpUpload:
		file, openErr := os.Open(req.LocalPath)
		if openErr != nil {
			return RunResult{}, errLocalFile
		}
		defer file.Close()
		cmd.Stdin = file
		cmd.Stdout = &stdout
		cmd.Stderr = &stderr
	case OpDownload:
		stdoutPipe, pipeErr := cmd.StdoutPipe()
		if pipeErr != nil {
			return RunResult{}, pipeErr
		}
		cmd.Stderr = &stderr
		cmd.Stdin = nil
		if err := cmd.Start(); err != nil {
			return RunResult{}, errClientMissing
		}
		content, tooLarge, readErr := readLimited(stdoutPipe, maxPayloadBytes)
		waitErr := cmd.Wait()
		if req.KnownHostsPath != "" {
			_ = restrictPath(req.KnownHostsPath, 0o600)
		}
		if tooLarge {
			return RunResult{TooLarge: true}, errPayloadTooBig
		}
		if readErr != nil {
			return RunResult{Stderr: "ssh failed"}, nil
		}
		return finishResult(ctx, waitErr, "", stderr.String(), content, false), nil
	default:
		cmd.Stdin = nil
		cmd.Stdout = &stdout
		cmd.Stderr = &stderr
	}
	err = cmd.Run()
	if req.KnownHostsPath != "" {
		_ = restrictPath(req.KnownHostsPath, 0o600)
	}
	result := finishResult(ctx, err, stdout.String(), stderr.String(), nil, false)
	if result.TooLarge {
		return result, errPayloadTooBig
	}
	return result, nil
}

func finishResult(ctx context.Context, err error, stdout, stderr string, content []byte, tooLarge bool) RunResult {
	if tooLarge {
		return RunResult{TooLarge: true}
	}
	if len(stdout) > maxPayloadBytes || len(content) > maxPayloadBytes {
		return RunResult{TooLarge: true}
	}
	result := RunResult{Stdout: stdout, Stderr: stderr, Content: content}
	if err == nil {
		return result
	}
	if errors.Is(ctx.Err(), context.DeadlineExceeded) {
		result.TimedOut = true
		result.ExitCode = -1
		result.Stderr = "command timed out"
		return result
	}
	var exitErr *exec.ExitError
	if errors.As(err, &exitErr) {
		result.ExitCode = exitErr.ExitCode()
		return result
	}
	result.ExitCode = -1
	result.Stderr = "ssh failed"
	return result
}

func readLimited(r io.Reader, max int) ([]byte, bool, error) {
	buf := make([]byte, 0, 4096)
	tmp := make([]byte, 32*1024)
	for {
		n, err := r.Read(tmp)
		if n > 0 {
			if len(buf)+n > max {
				return nil, true, nil
			}
			buf = append(buf, tmp[:n]...)
		}
		if err == io.EOF {
			return buf, false, nil
		}
		if err != nil {
			return nil, false, err
		}
	}
}

// sshCommand 组装系统 ssh 的参数数组。口令不进入 args，也不进入 extraEnv
// 的值；需要口令时只把封存文件路径交给 SSH_ASKPASS。
func sshCommand(req RunRequest, askpassExe string) (args []string, extraEnv []string, err error) {
	if strings.TrimSpace(req.Address) == "" || strings.TrimSpace(req.LoginUser) == "" || req.KeyPath == "" {
		return nil, nil, errors.New("ssh target incomplete")
	}
	nullFile := "/dev/null"
	if runtime.GOOS == "windows" {
		nullFile = "NUL"
	}
	connect := 30
	args = []string{
		"-F", nullFile,
		"-i", req.KeyPath,
		"-p", strconv.Itoa(req.Port),
		"-o", "IdentitiesOnly=yes",
		"-o", "IdentityAgent=none",
		"-o", "StrictHostKeyChecking=accept-new",
		"-o", "UserKnownHostsFile=" + req.KnownHostsPath,
		"-o", "GlobalKnownHostsFile=" + nullFile,
		"-o", "ConnectTimeout=" + strconv.Itoa(connect),
		"-o", "NumberOfPasswordPrompts=1",
	}
	if req.SecretPath != "" {
		args = append(args,
			"-o", "BatchMode=no",
			"-o", "PreferredAuthentications=publickey,keyboard-interactive,password",
		)
		extraEnv = []string{
			"SSH_ASKPASS=" + askpassExe,
			"SSH_ASKPASS_REQUIRE=force",
			"DISPLAY=dev-toolbox",
			"DEVTOOLBOX_SSH_ASKPASS=1",
			"DEVTOOLBOX_SSH_ASKPASS_FILE=" + req.SecretPath,
		}
	} else {
		args = append(args,
			"-o", "BatchMode=yes",
			"-o", "PreferredAuthentications=publickey",
			"-o", "PasswordAuthentication=no",
		)
	}
	args = append(args, destination(req.LoginUser, req.Address))
	switch req.Op {
	case OpProbe:
		args = append(args, "exit")
	case OpExec:
		args = append(args, req.Command)
	case OpUpload:
		quoted, qerr := shellSingleQuote(req.RemotePath)
		if qerr != nil {
			return nil, nil, qerr
		}
		args = append(args, "cat > "+quoted)
	case OpDownload:
		quoted, qerr := shellSingleQuote(req.RemotePath)
		if qerr != nil {
			return nil, nil, qerr
		}
		args = append(args, "cat "+quoted)
	default:
		return nil, nil, errors.New("unknown op")
	}
	return args, extraEnv, nil
}

func destination(user, address string) string {
	host := address
	if strings.Contains(address, ":") {
		host = "[" + address + "]"
	}
	return user + "@" + host
}

func shellSingleQuote(value string) (string, error) {
	if strings.ContainsAny(value, "\r\n") {
		return "", errors.New("path rejected")
	}
	return "'" + strings.ReplaceAll(value, "'", `'\''`) + "'", nil
}

// 编译期占位已移除。dropEnv 去掉父进程里可能残留的询问变量，避免沿用上一次的封存路径。
func dropEnv(env []string, keys ...string) []string {
	out := make([]string, 0, len(env))
	for _, entry := range env {
		skip := false
		for _, key := range keys {
			if strings.HasPrefix(entry, key+"=") {
				skip = true
				break
			}
		}
		if !skip {
			out = append(out, entry)
		}
	}
	return out
}
