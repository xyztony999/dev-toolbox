using System.Diagnostics;

namespace DevToolbox.Client.Core.Rpc;

/// <summary>
/// Go 服务进程拉起（D1 P-02-01 接入握手：先连既有管道，失败拉起 dev-toolbox serve 再轮询就绪）。
/// 服务进程退出码体系与 CLI 无关（D-IPC-10）；会话子进程归服务进程树，拉起方不守护会话。
/// </summary>
public sealed class ServiceLauncher
{
    /// <summary>探测 dev-toolbox.exe 的候选位置（客户端 exe 同目录优先，其后 PATH）。</summary>
    private static IEnumerable<string> CandidateExePaths()
    {
        var appDir = AppContext.BaseDirectory;
        yield return Path.Combine(appDir, "dev-toolbox.exe");
        yield return Path.Combine(appDir, "bin", "dev-toolbox.exe");
        // 相对安装布局：<install>\client\DevToolbox.Client.exe 与 <install>\bin\dev-toolbox.exe
        var installRoot = Path.GetFullPath(Path.Combine(appDir, "..", ".."));
        if (!string.IsNullOrEmpty(installRoot))
        {
            yield return Path.Combine(installRoot, "bin", "dev-toolbox.exe");
        }
    }

    /// <summary>定位服务 exe；找不到返回 null（调用方给出可操作错误）。</summary>
    public static string? FindServiceExe()
    {
        foreach (var path in CandidateExePaths())
        {
            if (File.Exists(path))
            {
                return path;
            }
        }
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var candidate = Path.Combine(dir, "dev-toolbox.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch
            {
                // PATH 中可能存在非法目录项，跳过
            }
        }
        return null;
    }

    /// <summary>以 `dev-toolbox serve` 启动服务进程（无窗口；进程自管生命周期，空闲退出由服务裁决）。</summary>
    public static void LaunchServe(CancellationToken cancellationToken = default)
    {
        var exe = FindServiceExe()
            ?? throw new RpcException(
                RpcErrorCodes.ServiceUnavailable,
                "没有找到 dev-toolbox 服务程序。请重新安装 DevToolbox（安装包内含服务），或手动运行 dev-toolbox serve 后再点重试。");
        var startInfo = new ProcessStartInfo
        {
            FileName = exe,
            Arguments = "serve",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        Process.Start(startInfo)?.Dispose();
    }
}
