using System.Net.Sockets;
using System.Runtime.Versioning;

namespace DevToolbox.Client.Core.Rpc;

/// <summary>
/// Unix domain socket 传输具现（D-LNX-1~6）。与 Windows 侧命名管道客户端
/// （NamedPipeClientStream）在 D3 契约层逐条平行，差异只在拨号与端点路径：
///   - 端点路径：D-LNX-2 回退链（XDG_RUNTIME_DIR → XDG_STATE_HOME → HOME/.local/state）；
///   - 单实例语义由服务端掌握（D-LNX-4），客户端只按地址拨号；
///   - 权限由服务端设置（0600/0700，D-LNX-3），客户端连接被权限拒绝时得到
///     SocketException(PermissionDenied)——映射为 RpcException(AccessDenied)。
/// </summary>
[SupportedOSPlatform("linux")]
public static class UnixTransport
{
    /// <summary>默认端点文件名（与服务端 sock_unix.go 的 service.sock 对齐）。</summary>
    public const string SocketFileName = "service.sock";

    /// <summary>本产品端点目录名（与服务端 dev-toolbox 对齐）。</summary>
    public const string AppDirName = "dev-toolbox";

    /// <summary>回退链解析端点绝对路径（D-LNX-2）。测试可传入显式路径。</summary>
    public static string ResolveEndpointPath(string? pipeName)
    {
        // 显式路径（测试注入）判定用 Path.IsPathRooted 而非 StartsWith('/')：
        // Windows 形态的 "C:\..." 同样是根路径，用 '/' 前缀判定会漏判并落到
        // XDG 分支解析到不存在的端点（Windows 上跑本测试套件的真实踩坑）。
        if (!string.IsNullOrEmpty(pipeName) && Path.IsPathRooted(pipeName))
        {
            return pipeName;
        }
        string? baseDir =
            Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (string.IsNullOrEmpty(baseDir))
        {
            baseDir = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        }
        if (string.IsNullOrEmpty(baseDir))
        {
            var home = Environment.GetEnvironmentVariable("HOME");
            if (string.IsNullOrEmpty(home))
            {
                throw new RpcException(
                    RpcErrorCodes.ServiceUnavailable,
                    "无法确定服务端点目录：XDG_RUNTIME_DIR / XDG_STATE_HOME / HOME 均为空。");
            }
            baseDir = Path.Combine(home, ".local", "state");
        }
        return Path.Combine(baseDir, AppDirName, SocketFileName);
    }

    /// <summary>
    /// 拨号并返回可读写的 NetworkStream（FrameReader/FrameWriter 以此构造，
    /// 因此帧协议实现与 Windows 侧共用同一份代码）。ownsSocket=true 保证流关闭即关闭 socket。
    /// </summary>
    public static async Task<NetworkStream> ConnectAsync(string endpointPath, TimeSpan timeout, CancellationToken ct)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(endpointPath), cts.Token).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            socket.Dispose();
            throw new TimeoutException();
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AccessDenied)
        {
            socket.Dispose();
            throw new RpcException(RpcErrorCodes.AccessDenied, "没有权限连接 DevToolbox 服务端点（仅限本机当前用户）。");
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>同步拨号（mock 服务与部分内部路径使用；保持与 Windows 侧同构的调用形状）。</summary>
    public static NetworkStream Connect(string endpointPath)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Connect(new UnixDomainSocketEndPoint(endpointPath));
        return new NetworkStream(socket, ownsSocket: true);
    }
}
