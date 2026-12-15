# Gate 2：ssh-access（2026-12-15）

**总体判定**：PASS

自动化检查通过。没有连真实主机，也没有在窗口里点过页面。这两项如实记为未覆盖，不把它们写成已联测。

## 主会话复核

| 检查 | 结果 |
|------|------|
| `go test ./internal/sshaccess/ ./internal/ipc/ ./cmd/dev-toolbox/` | 通过（缓存命中） |
| `dotnet build clients/windows/DevToolbox.slnx -c Release` | 0 错误，189 个既有风格警告 |
| `dotnet build clients/linux/DevToolbox.slnx -c Release` | 0 错误，0 警告 |
| 方法名 | 两侧客户端追加 26 个 `ssh.*`，不调用 `start`/`wait`。服务注册了这些方法 |
| 确认事件 | 通知名 `event.sshConfirm`。载荷无地址、口令、私钥 |
| 机密 | 导入私钥和设置口令的参数不进日志。测试断言响应不含私钥 |
| 产品纪律 | 规则在 Go 服务。测试隔离用户配置目录。未改 Git 签名密钥 |

## 未覆盖

- 桌面没有对正在运行的 `dev-toolbox serve` 做往返。
- 没有对真实 SSH 主机执行命令。默认实现会调用本机 `ssh`，测试用的是假运行器。
- 没有做窗口三档尺寸实测。
