//go:build windows

package sshaccess

import (
	"fmt"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"unsafe"

	"golang.org/x/sys/windows"
)

// permissionsAreCurrentUser 断言 path 的 DACL 给当前用户授权且不含宽泛主体（测试专用）。
func permissionsAreCurrentUser(path string) error {
	sid, err := currentUserSID()
	if err != nil {
		return err
	}
	sd, err := windows.GetNamedSecurityInfo(path, windows.SE_FILE_OBJECT, windows.DACL_SECURITY_INFORMATION)
	if err != nil {
		return err
	}
	dacl, _, err := sd.DACL()
	if err != nil {
		return err
	}
	return daclAllowsOnlyUser(dacl, sid)
}

// broadTrustees 是不该出现在机密文件 DACL 里的宽泛主体：
// Everyone、Authenticated Users、Builtin Users、Builtin Administrators。
var broadTrustees = map[string]bool{
	"S-1-1-0":      true,
	"S-1-5-11":     true,
	"S-1-5-32-545": true,
	"S-1-5-32-544": true,
}

// daclAllowsOnlyUser 按 trustee SID 判定：DACL 要给 user 授权，且不含宽泛主体。
// 不拿 SDDL 文本比对——知名 SID 在 SDDL 里是缩写（内置 Administrator 的 RID 500
// 写作 LA），文本比对会把已授权误判成未授权。
func daclAllowsOnlyUser(dacl *windows.ACL, user string) error {
	if dacl == nil {
		return fmt.Errorf("dacl missing")
	}
	granted := false
	for i := uint32(0); i < uint32(dacl.AceCount); i++ {
		var ace *windows.ACCESS_ALLOWED_ACE
		if err := windows.GetAce(dacl, i, &ace); err != nil {
			return err
		}
		// 对象/回调 ACE 的 trustee 不在 SidStart，不是本产品写入的形态，不参与判定。
		if ace.Header.AceType != windows.ACCESS_ALLOWED_ACE_TYPE && ace.Header.AceType != windows.ACCESS_DENIED_ACE_TYPE {
			continue
		}
		trustee := (*windows.SID)(unsafe.Pointer(&ace.SidStart)).String()
		if broadTrustees[trustee] {
			return fmt.Errorf("dacl grants a broad trustee %s", trustee)
		}
		if ace.Header.AceType == windows.ACCESS_ALLOWED_ACE_TYPE && trustee == user {
			granted = true
		}
	}
	if !granted {
		return fmt.Errorf("dacl does not grant the current user")
	}
	return nil
}

// daclFromSDDL 解析 SDDL 取其 DACL（测试用）。
func daclFromSDDL(t *testing.T, sddl string) (*windows.ACL, string) {
	t.Helper()
	sd, err := windows.SecurityDescriptorFromString(sddl)
	if err != nil {
		t.Fatalf("parse %q: %v", sddl, err)
	}
	dacl, _, err := sd.DACL()
	if err != nil {
		t.Fatalf("dacl of %q: %v", sddl, err)
	}
	return dacl, sd.String()
}

// trusteeOf 返回 DACL 第 index 条 ACE 的 trustee SID 文本（测试用）。
func trusteeOf(t *testing.T, dacl *windows.ACL, index uint32) string {
	t.Helper()
	var ace *windows.ACCESS_ALLOWED_ACE
	if err := windows.GetAce(dacl, index, &ace); err != nil {
		t.Fatal(err)
	}
	return (*windows.SID)(unsafe.Pointer(&ace.SidStart)).String()
}

// CI runner 以内置 Administrator（RID 500）运行，SDDL 把这个 trustee 缩写成 LA。
// 断言必须按 trustee SID 判定：按 SDDL 文本比对会把已授权判成未授权。
func TestDACLCheckComparesTrusteeSIDNotSDDLText(t *testing.T) {
	dacl, text := daclFromSDDL(t, "D:PAI(A;;FA;;;LA)")
	builtinAdmin := trusteeOf(t, dacl, 0)
	if strings.Contains(text, builtinAdmin) {
		t.Fatalf("precondition: %q should abbreviate %s", text, builtinAdmin)
	}
	if err := daclAllowsOnlyUser(dacl, builtinAdmin); err != nil {
		t.Fatalf("abbreviated trustee %s rejected: %v", builtinAdmin, err)
	}
}

func TestDACLAllowsOnlyUser(t *testing.T) {
	user := "S-1-5-21-1-2-3-4-5-6"
	cases := []struct {
		name, sddl, user, want string
	}{
		{"plain user granted", "D:PAI(A;;FA;;;" + user + ")", user, ""},
		{"another user only", "D:PAI(A;;FA;;;S-1-5-21-1-2-3-4-5-7)", user, "dacl does not grant the current user"},
		{"user denied only", "D:P(D;;FA;;;" + user + ")", user, "dacl does not grant the current user"},
		{"empty dacl", "D:P", user, "dacl does not grant the current user"},
	}
	for _, trustee := range []string{"WD", "AU", "BU", "BA", "S-1-1-0", "S-1-5-11", "S-1-5-32-545", "S-1-5-32-544"} {
		cases = append(cases, struct{ name, sddl, user, want string }{
			"broad trustee " + trustee, "D:P(A;;FA;;;" + user + ")(A;;FA;;;" + trustee + ")", user, "broad trustee",
		})
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			dacl, _ := daclFromSDDL(t, tc.sddl)
			err := daclAllowsOnlyUser(dacl, tc.user)
			switch {
			case tc.want == "" && err != nil:
				t.Fatalf("rejected: %v", err)
			case tc.want != "" && (err == nil || !strings.Contains(err.Error(), tc.want)):
				t.Fatalf("want error containing %q, got %v", tc.want, err)
			}
		})
	}
	if err := daclAllowsOnlyUser(nil, user); err == nil {
		t.Fatal("nil dacl accepted")
	}
}

// restrictPath 写入的权限要能被同一次校验确认（任何账户下都成立）。
func TestRestrictedFilePassesPermissionCheck(t *testing.T) {
	file, err := os.CreateTemp(t.TempDir(), "key-*")
	if err != nil {
		t.Fatal(err)
	}
	path := file.Name()
	if _, err := file.WriteString("x"); err != nil {
		t.Fatal(err)
	}
	if err := file.Close(); err != nil {
		t.Fatal(err)
	}
	if err := restrictPath(path, 0o600); err != nil {
		t.Fatal(err)
	}
	if err := permissionsAreCurrentUser(path); err != nil {
		t.Fatalf("%v%s", err, permissionDiagnostics(filepath.Dir(path), path))
	}
}
