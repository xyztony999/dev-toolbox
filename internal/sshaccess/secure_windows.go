//go:build windows

package sshaccess

import (
	"fmt"
	"os"
	"unsafe"

	"golang.org/x/sys/windows"
)

func restrictPath(path string, _ os.FileMode) error {
	sid, err := currentUserSID()
	if err != nil {
		return err
	}
	// 受保护 DACL：仅当前用户完全控制，阻断继承。口令、私钥和档案都走这里。
	sd, err := windows.SecurityDescriptorFromString("D:P(A;;FA;;;" + sid + ")")
	if err != nil {
		return err
	}
	dacl, _, err := sd.DACL()
	if err != nil {
		return err
	}
	if err := windows.SetNamedSecurityInfo(
		path,
		windows.SE_FILE_OBJECT,
		windows.DACL_SECURITY_INFORMATION|windows.PROTECTED_DACL_SECURITY_INFORMATION,
		nil, nil, dacl, nil,
	); err != nil {
		return err
	}
	return nil
}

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

func currentUserSID() (string, error) {
	token, err := windows.OpenCurrentProcessToken()
	if err != nil {
		return "", err
	}
	defer token.Close()
	user, err := token.GetTokenUser()
	if err != nil {
		return "", err
	}
	return user.User.Sid.String(), nil
}
