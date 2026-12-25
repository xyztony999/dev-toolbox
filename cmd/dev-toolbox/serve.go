package main

import (
	"context"
	"errors"
	"fmt"
	"os"

	"dev-toolbox/internal/ipc"
)

// runServe 实现 `dev-toolbox serve`：服务进程入口（契约 §5.1 对外服务
// 清单 / ADR-010）。创建管道、分发 75 个方法（含 v1.2 检查更新增量）、
// 推送 2 个通知、管理生命周期（单实例互斥/握手/保活/空闲退出/会话子
// 进程脱离）。
//
// 退出码（D-IPC-10）：管道已存在（已有服务运行）→ 0 正常退出；空闲
// 宽限计满或 ctx 取消 → 0；其余错误 → 5。
func runServe(ctx context.Context, args []string) int {
	if len(args) != 0 {
		return usage("serve")
	}
	svc, err := ipc.NewService(ctx, ipc.Options{})
	if err != nil {
		fmt.Fprintln(os.Stderr, err)
		return 5
	}
	if err := svc.Serve(ctx); err != nil {
		if errors.Is(err, ipc.ErrAlreadyRunning) {
			// 单实例语义：已有服务在运行，本进程按正常退出（拉起方守护）。
			fmt.Fprintln(os.Stderr, err)
			return 0
		}
		fmt.Fprintln(os.Stderr, err)
		return 5
	}
	return 0
}
