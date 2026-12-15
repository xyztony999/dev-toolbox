package main

import (
	"context"
	"encoding/json"
	"errors"
	"os"
	"os/exec"
	"time"

	"dev-toolbox/internal/ipc"
)

type rpcCall func(ctx context.Context, method string, params any) (json.RawMessage, error)

// connectCaller 先连接已有服务，连不上再拉起 dev-toolbox serve。
func connectCaller(ctx context.Context, kind string) (rpcCall, func(), error) {
	client, err := dialOrStart(ctx, kind)
	if err != nil {
		return nil, nil, err
	}
	return client.Call, func() { _ = client.Close() }, nil
}

func dialOrStart(ctx context.Context, kind string) (*ipc.Client, error) {
	client, _, err := ipc.Dial(ctx, ipc.PipeName, 400*time.Millisecond, kind, ipc.ServiceVersion)
	if err == nil {
		return client, nil
	}
	var rpcErr *ipc.RPCError
	if errors.As(err, &rpcErr) {
		return nil, err
	}
	if err := startServe(); err != nil {
		return nil, err
	}
	deadline := time.Now().Add(5 * time.Second)
	var last error
	for time.Now().Before(deadline) {
		client, _, err = ipc.Dial(ctx, ipc.PipeName, 400*time.Millisecond, kind, ipc.ServiceVersion)
		if err == nil {
			return client, nil
		}
		if errors.As(err, &rpcErr) {
			return nil, err
		}
		last = err
		select {
		case <-ctx.Done():
			return nil, ctx.Err()
		case <-time.After(150 * time.Millisecond):
		}
	}
	if last == nil {
		last = errors.New("service unreachable")
	}
	return nil, last
}

func startServe() error {
	exe, err := os.Executable()
	if err != nil {
		return err
	}
	cmd := exec.Command(exe, "serve")
	cmd.SysProcAttr = detachProcAttr()
	null, err := os.Open(os.DevNull)
	if err != nil {
		return err
	}
	cmd.Stdin = null
	cmd.Stdout = null
	cmd.Stderr = null
	if err := cmd.Start(); err != nil {
		_ = null.Close()
		return err
	}
	go func() {
		_ = cmd.Wait()
		_ = null.Close()
	}()
	return nil
}
