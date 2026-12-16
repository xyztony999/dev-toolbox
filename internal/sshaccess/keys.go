package sshaccess

import (
	"crypto"
	"crypto/ed25519"
	"crypto/rand"
	"crypto/rsa"
	"encoding/pem"
	"errors"
	"strings"

	"golang.org/x/crypto/ssh"
)

// parsePrivateKey 校验 PEM 或 OpenSSH 私钥。失败不回显材料。
// 加密私钥拒绝：服务不收集私钥口令。
func parsePrivateKey(material string) (pemBytes []byte, algorithm, publicKey string, err error) {
	material = normalizeKeyMaterial(material)
	if material == "" {
		return nil, "", "", codeErr(CodeInvalid, "key empty")
	}
	if looksLikePublicKey(material) {
		return nil, "", "", codeErr(CodeKeyPublicFile, "public key file")
	}
	if strings.HasPrefix(material, "PuTTY-User-Key-File-") {
		return nil, "", "", codeErr(CodeKeyUnsupported, "putty ppk")
	}
	raw := []byte(material)
	parsed, perr := ssh.ParseRawPrivateKey(raw)
	if perr != nil {
		var missing *ssh.PassphraseMissingError
		if errors.As(perr, &missing) {
			return nil, "", "", codeErr(CodeKeyEncrypted, "passphrase protected")
		}
		return nil, "", "", codeErr(CodeInvalid, "key unreadable")
	}
	algorithm, publicKey, err = describePrivateKey(parsed)
	if err != nil {
		return nil, "", "", err
	}
	block, err := ssh.MarshalPrivateKey(parsed, "dev-toolbox")
	if err != nil {
		return nil, "", "", codeErr(CodeInvalid, "private key rejected")
	}
	return pem.EncodeToMemory(block), algorithm, publicKey, nil
}

// normalizeKeyMaterial 去掉 BOM，并把文本框里的单独回车还原成换行。
// WinUI 文本框读出来的换行只有 \r，PEM 认不出。
func normalizeKeyMaterial(material string) string {
	material = strings.TrimPrefix(material, "\uFEFF")
	material = strings.ReplaceAll(material, "\r\n", "\n")
	material = strings.ReplaceAll(material, "\r", "\n")
	return strings.TrimSpace(material)
}

func looksLikePublicKey(material string) bool {
	line := material
	if i := strings.IndexByte(material, '\n'); i >= 0 {
		line = material[:i]
	}
	line = strings.TrimSpace(line)
	switch {
	case strings.HasPrefix(line, "ssh-ed25519 "),
		strings.HasPrefix(line, "ssh-rsa "),
		strings.HasPrefix(line, "ssh-dss "),
		strings.HasPrefix(line, "ecdsa-sha2-"),
		strings.HasPrefix(line, "sk-ssh-"),
		strings.HasPrefix(line, "sk-ecdsa-"):
		return true
	default:
		return false
	}
}

func generatePrivateKey(algorithm string) (pemBytes []byte, publicKey string, err error) {
	if algorithm == "" {
		algorithm = AlgoED25519
	}
	var key crypto.PrivateKey
	switch algorithm {
	case AlgoED25519:
		_, priv, genErr := ed25519.GenerateKey(rand.Reader)
		if genErr != nil {
			return nil, "", genErr
		}
		key = priv
	case AlgoRSA:
		priv, genErr := rsa.GenerateKey(rand.Reader, 2048)
		if genErr != nil {
			return nil, "", genErr
		}
		key = priv
	default:
		return nil, "", codeErr(CodeInvalid, "algorithm not supported")
	}
	gotAlgo, publicKey, err := describePrivateKey(key)
	if err != nil {
		return nil, "", err
	}
	if gotAlgo != algorithm {
		return nil, "", codeErr(CodeInvalid, "algorithm mismatch")
	}
	block, err := ssh.MarshalPrivateKey(key, "dev-toolbox")
	if err != nil {
		return nil, "", codeErr(CodeInvalid, "private key rejected")
	}
	return pem.EncodeToMemory(block), publicKey, nil
}

func describePrivateKey(key any) (algorithm, publicKey string, err error) {
	var pub crypto.PublicKey
	switch k := key.(type) {
	case ed25519.PrivateKey:
		algorithm = AlgoED25519
		pub = k.Public()
	case *ed25519.PrivateKey:
		algorithm = AlgoED25519
		pub = k.Public()
	case *rsa.PrivateKey:
		algorithm = AlgoRSA
		pub = &k.PublicKey
	default:
		return "", "", codeErr(CodeInvalid, "algorithm not supported")
	}
	sshPub, err := ssh.NewPublicKey(pub)
	if err != nil {
		return "", "", codeErr(CodeInvalid, "algorithm not supported")
	}
	return algorithm, strings.TrimSpace(string(ssh.MarshalAuthorizedKey(sshPub))), nil
}
