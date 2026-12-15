package sshaccess

import "regexp"

const (
	PurposeHostLogin = "host_login"
	PurposeRepo      = "repo"

	KeyActive  = "active"
	KeyRetired = "retired"

	HostEnabled  = "enabled"
	HostDisabled = "disabled"

	PasswordSet   = "set"
	PasswordUnset = "unset"

	ConnectivityUnknown = "unknown"
	ConnectivityOK      = "ok"
	ConnectivityFailed  = "failed"

	OpProbe    = "probe"
	OpExec     = "exec"
	OpUpload   = "upload"
	OpDownload = "download"

	GrantActive  = "active"
	GrantRevoked = "revoked"

	StatusPending   = "pending_confirm"
	StatusRejected  = "rejected"
	StatusTimedOut  = "timed_out"
	StatusRunning   = "running"
	StatusCompleted = "completed"
	StatusFailed    = "failed"

	AlgoED25519 = "ed25519"
	AlgoRSA     = "rsa"

	defaultConfirmTimeout = 60
	defaultCommandTimeout = 120
	maxPayloadBytes       = 4 << 20
)

var aliasPattern = regexp.MustCompile(`^[A-Za-z0-9][A-Za-z0-9_-]*$`)

// Key 是档案中的密钥。没有私钥字段。
type Key struct {
	ID        string `json:"id"`
	Purpose   string `json:"purpose"`
	PublicKey string `json:"publicKey"`
	Algorithm string `json:"algorithm"`
	Status    string `json:"status"`
	CreatedAt string `json:"createdAt"`
	UpdatedAt string `json:"updatedAt"`
}

// Host 是主机档案。地址只出现在开发者的 list/get 结果里。
type Host struct {
	ID                    string `json:"id"`
	Alias                 string `json:"alias"`
	Address               string `json:"address"`
	Port                  int    `json:"port"`
	LoginUser             string `json:"loginUser"`
	KeyID                 string `json:"keyId"`
	PasswordPresence      string `json:"passwordPresence"`
	Status                string `json:"status"`
	Connectivity          string `json:"connectivity"`
	ConnectivityCheckedAt string `json:"connectivityCheckedAt,omitempty"`
	CreatedAt             string `json:"createdAt"`
	UpdatedAt             string `json:"updatedAt"`
}

// Repo 是仓库目标。服务不访问平台网络。
type Repo struct {
	ID            string `json:"id"`
	Platform      string `json:"platform"`
	AccountOrRepo string `json:"accountOrRepo"`
	KeyID         string `json:"keyId"`
	CreatedAt     string `json:"createdAt"`
	UpdatedAt     string `json:"updatedAt"`
}

// Grant 只有别名和操作，没有地址。
type Grant struct {
	ID        string   `json:"id"`
	HostAlias string   `json:"hostAlias"`
	Ops       []string `json:"ops"`
	Status    string   `json:"status"`
	CreatedAt string   `json:"createdAt"`
	UpdatedAt string   `json:"updatedAt"`
}

// Execution 是代执行摘要。下载字节不在这里。
type Execution struct {
	ID            string `json:"id"`
	HostAlias     string `json:"hostAlias"`
	Op            string `json:"op"`
	Command       string `json:"command,omitempty"`
	LocalPath     string `json:"localPath,omitempty"`
	RemotePath    string `json:"remotePath,omitempty"`
	Status        string `json:"status"`
	ResultSummary string `json:"resultSummary,omitempty"`
	ExitCode      *int   `json:"exitCode,omitempty"`
	CreatedAt     string `json:"createdAt"`
	UpdatedAt     string `json:"updatedAt"`
}

// ConfirmEvent 是 event.sshConfirm 的载荷。没有地址、口令和私钥。
type ConfirmEvent struct {
	ID         string `json:"id"`
	HostAlias  string `json:"hostAlias"`
	Op         string `json:"op"`
	Command    string `json:"command,omitempty"`
	LocalPath  string `json:"localPath,omitempty"`
	RemotePath string `json:"remotePath,omitempty"`
	Deadline   string `json:"deadline"`
}

// Settings 是两个超时，单位秒。
type Settings struct {
	ConfirmTimeoutSec int `json:"confirmTimeoutSec"`
	CommandTimeoutSec int `json:"commandTimeoutSec"`
}

// PublicKeyResult 只有公钥。
type PublicKeyResult struct {
	ID        string `json:"id"`
	PublicKey string `json:"publicKey"`
}

// ProbeResult 是开发者当场检查的结果。
type ProbeResult struct {
	ID           string `json:"id"`
	Connectivity string `json:"connectivity"`
}

// HostInput 是 ssh.host.save 的可写字段。
type HostInput struct {
	ID        string
	Alias     string
	Address   string
	Port      int
	LoginUser string
	KeyID     string
}

// RepoInput 是 ssh.repo.save 的可写字段。
type RepoInput struct {
	ID            string
	Platform      string
	AccountOrRepo string
	KeyID         string
}

// StartInput 是代理发起代执行时带来的字段。没有地址和机密。
type StartInput struct {
	HostAlias  string
	Op         string
	Command    string
	LocalPath  string
	RemotePath string
}

// WaitResult 是 ssh.execution.wait 的结果。Content 仅下载成功时有值。
type WaitResult struct {
	ID             string
	Status         string
	ResultSummary  string
	ExitCode       *int
	ContentBase64  string
	IncludeContent bool
}

func validAlias(alias string) bool {
	return len(alias) >= 1 && len(alias) <= 64 && aliasPattern.MatchString(alias)
}

func validPurpose(purpose string) bool {
	return purpose == PurposeHostLogin || purpose == PurposeRepo
}

func validKeyStatus(status string) bool {
	return status == KeyActive || status == KeyRetired
}

func validHostStatus(status string) bool {
	return status == HostEnabled || status == HostDisabled
}

func validGrantStatus(status string) bool {
	return status == GrantActive || status == GrantRevoked
}

func validOp(op string) bool {
	switch op {
	case OpProbe, OpExec, OpUpload, OpDownload:
		return true
	default:
		return false
	}
}

func validAlgorithm(algorithm string) bool {
	return algorithm == "" || algorithm == AlgoED25519 || algorithm == AlgoRSA
}

func validConfirmTimeout(sec int) bool { return sec >= 10 && sec <= 600 }

func validCommandTimeout(sec int) bool { return sec >= 10 && sec <= 3600 }

func terminalStatus(status string) bool {
	switch status {
	case StatusRejected, StatusTimedOut, StatusCompleted, StatusFailed:
		return true
	default:
		return false
	}
}

func normalizeOps(ops []string) ([]string, error) {
	if len(ops) == 0 {
		return nil, codeErr(CodeInvalid, "ops required")
	}
	seen := make(map[string]bool, len(ops))
	out := make([]string, 0, len(ops))
	for _, op := range ops {
		if !validOp(op) || seen[op] {
			return nil, codeErr(CodeInvalid, "ops invalid")
		}
		seen[op] = true
		out = append(out, op)
	}
	return out, nil
}

func normalizePort(port int) (int, error) {
	if port == 0 {
		return 22, nil
	}
	if port < 1 || port > 65535 {
		return 0, codeErr(CodeInvalid, "port out of range")
	}
	return port, nil
}
