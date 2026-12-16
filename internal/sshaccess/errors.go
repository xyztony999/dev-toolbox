package sshaccess

import "errors"

// 稳定业务码。错误文本的首个空白分隔 token 必须是码本身（通道层
// stableCode 取首 token），因此明细与码之间用空格，不用冒号粘连。
const (
	CodeInvalid         = "SSH_INVALID_REQUEST"
	CodeActor           = "SSH_ACTOR_FORBIDDEN"
	CodeKeyNotFound     = "SSH_KEY_NOT_FOUND"
	CodeKeyEncrypted    = "SSH_KEY_ENCRYPTED"
	CodeKeyPublicFile   = "SSH_KEY_PUBLIC_FILE"
	CodeKeyUnsupported  = "SSH_KEY_UNSUPPORTED"
	CodePurposeMismatch = "SSH_KEY_PURPOSE_MISMATCH"
	CodeKeyRetired      = "SSH_KEY_RETIRED"
	CodeHostNotFound    = "SSH_HOST_NOT_FOUND"
	CodeAliasTaken      = "SSH_HOST_ALIAS_TAKEN"
	CodeHostDisabled    = "SSH_HOST_DISABLED"
	CodeGrantNotFound   = "SSH_GRANT_NOT_FOUND"
	CodeGrantRevoked    = "SSH_GRANT_REVOKED"
	CodeOpNotAllowed    = "SSH_OP_NOT_ALLOWED"
	CodeExecNotFound    = "SSH_EXECUTION_NOT_FOUND"
	CodeExecDecided     = "SSH_EXECUTION_DECIDED"
	CodeExecTimeout     = "SSH_EXECUTION_TIMEOUT"
	CodeNoDesktop       = "SSH_NO_DESKTOP"
	CodeClientMissing   = "SSH_SSH_CLIENT_MISSING"
	CodeSSHFailed       = "SSH_SSH_FAILED"
	CodePayloadTooLarge = "SSH_PAYLOAD_TOO_LARGE"
	CodeCancelled       = "SSH_CANCELLED"
	CodeConfirmRequired = "CONFIRMATION_REQUIRED"
)

type codedError struct {
	code   string
	detail string
}

func (e *codedError) Error() string {
	if e.detail == "" {
		return e.code
	}
	return e.code + " " + e.detail
}

func codeErr(code, detail string) error {
	return &codedError{code: code, detail: detail}
}

func codeOf(err error) string {
	var coded *codedError
	if errors.As(err, &coded) {
		return coded.code
	}
	return ""
}

func errConfirm() error {
	return codeErr(CodeConfirmRequired, "")
}
