package main

import (
	"context"
	"fmt"
	"os"

	"dev-toolbox/internal/ipc"
	"dev-toolbox/internal/updatecheck"
)

// runUpdate 实现 `dev-toolbox update`（契约 §5.1）：进程内直调更新检查
// 引擎（GC-16：与服务共用同一实现，不复制规则，不要求服务在运行、不走
// 管道）。无子动作，多余参数=用法错误。stdout 只输出结果的纯 JSON，诊断
// 走 stderr；退出码 0=检查完成且得出结论（upToDate/updateAvailable/
// unknown）、2=用法错误、5=检查失败（failed，原因同时随 result.message
// 在 stdout JSON 中）。CLI 恒按 manual 语义实时请求并记录状态（不触发
// 自动检查窗口，D-IPC-13⑦）。
func runUpdate(ctx context.Context, args []string) int {
	return runUpdateWith(ctx, args, updatecheck.NewChecker())
}

// runUpdateWith 把引擎实例参数化（GC-04 注入点）：CLI 测试注入指向本地
// 测试服务器的 checker，不访问真实网络。
func runUpdateWith(ctx context.Context, args []string, checker *updatecheck.Checker) int {
	if len(args) != 0 {
		return usage("update")
	}
	result := checker.Check(ctx, updatecheck.TriggerManual, ipc.ServiceVersion)
	if code := output(result); code != 0 {
		return code
	}
	if result.Status == updatecheck.StatusFailed {
		// 失败诊断走 stderr；stdout JSON 里的 result.message 仍是唯一
		// 文案来源（ER-04），stderr 只做同文重复输出。
		if result.Message != nil {
			fmt.Fprintln(os.Stderr, *result.Message)
		}
		return 5
	}
	return 0
}
