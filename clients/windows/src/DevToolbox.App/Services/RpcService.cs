using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using DevToolbox.Client.Core.Theme;

namespace DevToolbox.App.Services;

/// <summary>
/// RPC 通道单例（F4 宿主）：持有 DevToolboxRpcClient，组织「先连既有管道、失败拉起服务再连」的
/// 接入握手（D1 P-02-01）；转发连接状态与事件通知给 UI。
/// </summary>
public sealed class RpcService : IAsyncDisposable
{
    private static readonly Lazy<RpcService> LazyInstance = new(() => new RpcService());
    public static RpcService Instance => LazyInstance.Value;

    public DevToolboxRpcClient Client { get; }

    private RpcService()
    {
        Client = new DevToolboxRpcClient(new RpcClientOptions(), _ => Task.Run(() => ServiceLauncher.LaunchServe(_)));
    }

    /// <summary>首次连接（壳层启动进度/重试组织）。</summary>
    public Task<HelloResult> ConnectAsync(CancellationToken cancellationToken = default)
        => Client.ConnectAsync(cancellationToken);

    public ValueTask DisposeAsync() => Client.DisposeAsync();
}
