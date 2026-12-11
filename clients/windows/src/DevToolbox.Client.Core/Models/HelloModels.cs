using System.Text.Json.Serialization;

namespace DevToolbox.Client.Core.Models;

/// <summary>service.hello 结果（D3 §4.4.2）。</summary>
public sealed class HelloResult
{
    [JsonPropertyName("serviceVersion")]
    public string ServiceVersion { get; set; } = string.Empty;

    [JsonPropertyName("frameProtocol")]
    public int FrameProtocol { get; set; }

    /// <summary>compatible | mismatch（ipc.compatResult）。</summary>
    [JsonPropertyName("compat")]
    public string Compat { get; set; } = string.Empty;

    [JsonPropertyName("instance")]
    public HelloInstance? Instance { get; set; }
}

public sealed class HelloInstance
{
    [JsonPropertyName("startedAt")]
    public string? StartedAt { get; set; }

    [JsonPropertyName("pid")]
    public int Pid { get; set; }
}

/// <summary>channel.subscribe 结果。</summary>
public sealed class SubscribeResult
{
    [JsonPropertyName("subscriptionId")]
    public string SubscriptionId { get; set; } = string.Empty;
}
