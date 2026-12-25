using System.Text.Json.Serialization;

namespace DevToolbox.Client.Core.Models;

/// <summary>app.checkUpdate 的 trigger 取值（app.updateCheckTrigger）。</summary>
public static class UpdateCheckTrigger
{
    /// <summary>手动：恒实时请求（设置页/关于页按钮）。</summary>
    public const string Manual = "manual";

    /// <summary>自动：握手完成后延迟数秒触发，按 24h 窗口判定（窗口与开关门禁在服务端）。</summary>
    public const string Auto = "auto";
}

/// <summary>app.checkUpdate 结果的 status 取值（app.updateCheckStatus）。</summary>
public static class UpdateCheckStatus
{
    public const string UpToDate = "upToDate";
    public const string UpdateAvailable = "updateAvailable";
    public const string Unknown = "unknown";
    public const string Failed = "failed";
}

/// <summary>
/// app.checkUpdate 结果（D3 §4.4.2b v1.2 增量，camelCase 对齐 Go 视图字段）。
/// 检查失败是业务结果（status=failed + message），不走错误帧、无新增稳定码（GC-15）。
/// </summary>
public sealed class CheckUpdateResult
{
    /// <summary>upToDate | updateAvailable | unknown | failed（app.updateCheckStatus）。</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    /// <summary>当下服务版本（与 service.hello 的 serviceVersion 同源）。</summary>
    [JsonPropertyName("currentVersion")]
    public string CurrentVersion { get; set; } = string.Empty;

    /// <summary>最新正式版版本号（tag 去 v 前缀）；failed 时为 null。</summary>
    [JsonPropertyName("latestVersion")]
    public string? LatestVersion { get; set; }

    /// <summary>具体版本发布页（…/releases/tag/vX.Y.Z）；仅 updateAvailable 保证有值，failed 时为 null。</summary>
    [JsonPropertyName("releaseUrl")]
    public string? ReleaseUrl { get; set; }

    /// <summary>发布时间（RFC3339）；failed 时为 null。</summary>
    [JsonPropertyName("publishedAt")]
    public string? PublishedAt { get; set; }

    /// <summary>本次结果产生时间（窗口命中时为上次检查时间，RFC3339）。</summary>
    [JsonPropertyName("checkedAt")]
    public string CheckedAt { get; set; } = string.Empty;

    /// <summary>true=24h 窗口内返回的上次结果，本次未联网；手动检查恒 false。</summary>
    [JsonPropertyName("fromCache")]
    public bool FromCache { get; set; }

    /// <summary>人话原因与下一步（failed/unknown 时必有值，其余状态为 null）；界面直显的唯一文案来源（ER-04）。</summary>
    [JsonPropertyName("message")]
    public string? Message { get; set; }
}
