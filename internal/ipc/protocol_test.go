package ipc

import (
	"bufio"
	"bytes"
	"encoding/json"
	"errors"
	"strings"
	"testing"
)

func TestStableCodeFirstToken(t *testing.T) {
	// 机制沿承 desktop.go:1108-1114 failed()：code=Fields[0]，含尾随
	// 冒号——与旧桥接 fault.code 逐一等价（契约迁移基线），不擅自清洗。
	if got := stableCode(errors.New("PROJECT_SCAN_PARTIAL: some files skipped")); got != "PROJECT_SCAN_PARTIAL:" {
		t.Fatalf("stableCode = %q", got)
	}
	if got := stableCode(errors.New("OPERATION_FAILED")); got != "OPERATION_FAILED" {
		t.Fatalf("stableCode = %q", got)
	}
	if got := stableCode(errors.New("")); got != codeOperationFailed {
		t.Fatalf("empty message must fall back to OPERATION_FAILED, got %q", got)
	}
	if got := stableCode(nil); got != codeOperationFailed {
		t.Fatalf("nil error must fall back, got %q", got)
	}
}

func TestToRPCErrorMappings(t *testing.T) {
	// 业务错误：-32000 + data.code 稳定码（D-IPC-4，首 token 机制）。
	err := toRPCError(errors.New("CLIENT_SETTINGS_REVISION_CONFLICT"))
	if err.Code != codeBusinessError || err.Data == nil || err.Data.Code != "CLIENT_SETTINGS_REVISION_CONFLICT" {
		t.Fatalf("business mapping wrong: %+v", err)
	}
	// 未知方法/退役方法：-32601 语义 + OPERATION_NOT_ALLOWED（§3.4）。
	err = toRPCError(operationNotAllowed("app.pickFolder"))
	if err.Code != codeMethodNotFound || err.Data.Code != codeOperationNotAllowed {
		t.Fatalf("unknown method mapping wrong: %+v", err)
	}
	// 部分失败：error.data.partial 携带部分结果（D-IPC-4；码=首 token，
	// 沿承含冒号形态）。
	err = toRPCError(&PartialError{Partial: map[string]any{"localKeyCreated": true}, Err: errors.New(codeKeygenProfileWrite + ": profile save failed")})
	if err.Code != codeBusinessError || err.Data.Code != codeKeygenProfileWrite+":" || err.Data.Partial == nil {
		t.Fatalf("partial mapping wrong: %+v", err)
	}
	// 通道层已构造错误原样透传。
	passthrough := &RPCError{Code: codeInvalidParams, Message: "invalid params", Data: &errorData{Code: codeInvalidRequest}}
	if got := toRPCError(passthrough); got != passthrough {
		t.Fatalf("RPCError must pass through: %+v", got)
	}
}

func TestRequestIDValidation(t *testing.T) {
	valid := func(s string) bool { _, ok := requestID(json.RawMessage(s)); return ok }
	if !valid(`"a"`) {
		t.Fatal("1-char string id must be accepted")
	}
	long := `"` + strings.Repeat("x", 128) + `"`
	if !valid(long) {
		t.Fatal("128-char id must be accepted")
	}
	if valid(`"` + strings.Repeat("x", 129) + `"`) {
		t.Fatal("129-char id must be rejected")
	}
	if valid(`""`) {
		t.Fatal("empty id must be rejected")
	}
	if valid(`123`) {
		t.Fatal("numeric id must be rejected (D-IPC-3 string ids)")
	}
	if valid(`null`) || valid("") {
		t.Fatal("missing id must be rejected")
	}
}

func TestReadLineLimited(t *testing.T) {
	line := `{"jsonrpc":"2.0","id":"1","method":"service.ping"}` + "\n"
	got, err := readLineLimited(bufio.NewReader(bytes.NewReader([]byte(line))))
	if err != nil || !bytes.Equal(got, trimEOL([]byte(line))) {
		t.Fatalf("normal line failed: %q %v", got, err)
	}
	// 超限帧 → errFrameTooLarge（D-IPC-1）。
	big := bytes.Repeat([]byte("x"), MaxFrameBytes+2)
	big = append(big, '\n')
	if _, err := readLineLimited(bufio.NewReader(bytes.NewReader(big))); err != errFrameTooLarge {
		t.Fatalf("oversized line must return errFrameTooLarge, got %v", err)
	}
	// 空行跳过语义：返回空字节切片而非错误。
	if got, err := readLineLimited(bufio.NewReader(bytes.NewReader([]byte("\n")))); err != nil || len(trimEOL(got)) != 0 {
		t.Fatalf("empty line: %q %v", got, err)
	}
}
