//go:build windows

package sshaccess

import (
	"fmt"
	"os"
	"strings"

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
	sddl := sd.String()
	if !strings.Contains(sddl, sid) {
		return fmt.Errorf("dacl does not grant the current user")
	}
	for _, broad := range []string{";WD)", ";AU)", ";BU)", ";BA)", ";S-1-1-0)", ";S-1-5-11)"} {
		if strings.Contains(strings.ToUpper(sddl), strings.ToUpper(broad)) {
			return fmt.Errorf("dacl grants a broad trustee")
		}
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
