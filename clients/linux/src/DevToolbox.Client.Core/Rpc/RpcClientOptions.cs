using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevToolbox.Client.Core.Rpc;

/// <summary>RPC 客户端配置（D3 §3.4 常量）。</summary>
public sealed class RpcClientOptions
{
    /// <summary>端点路径。默认空 = 按 D-LNX-2 回退链解析（XDG_RUNTIME_DIR →
    /// XDG_STATE_HOME → HOME/.local/state + dev-toolbox/service.sock）；
    /// 测试可传显式绝对路径直接具现实例。</summary>
    public string PipeName { get; init; } = "";

    /// <summary>clientKind（service.hello 参数；遥测与未来托盘预留）。</summary>
    public string ClientKind { get; init; } = "client";

    /// <summary>客户端版本（service.hello 参数；版本配对校验）。</summary>
    public string ClientVersion { get; init; } = ClientDefaults.Version;

    /// <summary>保活间隔 ≤15s（D-IPC-6；服务端 45s 判死）。</summary>
    public TimeSpan KeepAliveInterval { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>单帧上限 8MB（D-IPC-1）。</summary>
    public long MaxFrameBytes { get; init; } = 8 * 1024 * 1024;

    /// <summary>连接既有管道的等待上限（服务就绪轮询）。</summary>
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>重连退避起点。</summary>
    public TimeSpan ReconnectBackoffInitial { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>重连退避上限。</summary>
    public TimeSpan ReconnectBackoffMax { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>JSON 序列化选项（camelCase 往返，与 Go 服务字段名对齐）。</summary>
    public JsonSerializerOptions Json { get; init; } = CreateJsonOptions();

    public static JsonSerializerOptions CreateJsonOptions() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

public static class ClientDefaults
{
    /// <summary>与 Go 侧 ServiceVersion 配对。发版前两处一起改（docs/RELEASING.md §五第 0 步）。</summary>
    public const string Version = "0.2.2";
}
