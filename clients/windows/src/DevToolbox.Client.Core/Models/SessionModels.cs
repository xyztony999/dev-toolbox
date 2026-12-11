using System.Text.Json.Serialization;

namespace DevToolbox.Client.Core.Models;

/// <summary>session 域 DTO（Preview{cwd,tools[],javaHome?,pathPrepends[],gitIdentity,terminals[]} session.go）。</summary>
public sealed class SessionToolState
{
    [JsonPropertyName("tool")]
    public string Tool { get; set; } = string.Empty;

    /// <summary>injected | skipped | …（reason 直出）。</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string? Version { get; set; }

    [JsonPropertyName("reason")]
    public string? Reason { get; set; }

    [JsonPropertyName("binDir")]
    public string? BinDir { get; set; }
}

public sealed class TerminalInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;
}

public sealed class SessionGitIdentity
{
    /// <summary>none | manual | profileId</summary>
    [JsonPropertyName("resolved")]
    public string Resolved { get; set; } = string.Empty;

    [JsonPropertyName("profileId")]
    public string? ProfileId { get; set; }
}

public sealed class SessionPreview
{
    [JsonPropertyName("cwd")]
    public string Cwd { get; set; } = string.Empty;

    [JsonPropertyName("tools")]
    public List<SessionToolState> Tools { get; set; } = new();

    [JsonPropertyName("javaHome")]
    public string? JavaHome { get; set; }

    [JsonPropertyName("pathPrepends")]
    public List<string> PathPrepends { get; set; } = new();

    [JsonPropertyName("gitIdentity")]
    public SessionGitIdentity? GitIdentity { get; set; }

    [JsonPropertyName("terminals")]
    public List<TerminalInfo> Terminals { get; set; } = new();

    /// <summary>展示辅助：JAVA_HOME 行文本（未注入时显示「继承父环境」）。</summary>
    [JsonIgnore]
    public string JavaHomeText => string.IsNullOrWhiteSpace(JavaHome) ? "继承父环境" : JavaHome;
}

/// <summary>session.open 返回（OpenResult{terminalId,pid}）。</summary>
public sealed class SessionOpenResult
{
    [JsonPropertyName("terminalId")]
    public string TerminalId { get; set; } = string.Empty;

    [JsonPropertyName("pid")]
    public int Pid { get; set; }
}
