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
	raw := []byte(material)
	parsed, perr := ssh.ParseRawPrivateKey(raw)
	if perr != nil {
		var missing *ssh.PassphraseMissingError
		if errors.As(perr, &missing) {
			return nil, "", "", codeErr(CodeInvalid, "encrypted private keys are not supported")
		}
		return nil, "", "", codeErr(CodeInvalid, "private key rejected")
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
