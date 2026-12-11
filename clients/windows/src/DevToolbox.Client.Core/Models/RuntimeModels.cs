using System.Text.Json.Serialization;

namespace DevToolbox.Client.Core.Models;

/// <summary>runtime 域 + legacy 域 DTO（对照 RuntimeSettings.vue/RuntimeInstall.vue 本地接口与 types.ts）。</summary>
public sealed class GlobalSelection
{
    [JsonPropertyName("installationId")]
    public string? InstallationId { get; set; }

    [JsonPropertyName("unresolvedHome")]
    public string? UnresolvedHome { get; set; }

    /// <summary>active | unresolved | empty</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = "empty";

    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;
}

public sealed class Installation
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("runtime")]
    public string Runtime { get; set; } = string.Empty;

    /// <summary>版本未知沿承纪律显示 unknown，不用 latest 顶替。</summary>
    [JsonPropertyName("version")]
    public string? Version { get; set; }

    [JsonPropertyName("major")]
    public string? Major { get; set; }

    [JsonPropertyName("localHome")]
    public string LocalHome { get; set; } = string.Empty;

    /// <summary>downloaded | discovered | manual（来源标签：已下载/已登记）。</summary>
    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string? Label { get; set; }

    [JsonPropertyName("vendor")]
    public string? Vendor { get; set; }

    [JsonPropertyName("available")]
    public bool Available { get; set; }

    /// <summary>展示辅助：运行时 + 版本（安装行标题）。</summary>
    [JsonIgnore]
    public string VersionLine => Runtime + " " + (string.IsNullOrWhiteSpace(Version) ? (Label ?? "版本未知") : Version);
}

public sealed class LegacyImportRecord
{
    [JsonPropertyName("sourceDigest")]
    public string SourceDigest { get; set; } = string.Empty;

    [JsonPropertyName("importedAt")]
    public string ImportedAt { get; set; } = string.Empty;

    [JsonPropertyName("backupPath")]
    public string BackupPath { get; set; } = string.Empty;

    [JsonPropertyName("created")]
    public int Created { get; set; }

    [JsonPropertyName("linked")]
    public int Linked { get; set; }

    [JsonPropertyName("unresolved")]
    public int Unresolved { get; set; }

    [JsonPropertyName("conflicts")]
    public int Conflicts { get; set; }
}

/// <summary>runtime.getUserState 返回（State：清单+全局选择+导入记录）。</summary>
public sealed class UserState
{
    [JsonPropertyName("schema")]
    public int Schema { get; set; }

    [JsonPropertyName("revision")]
    public ulong Revision { get; set; }

    [JsonPropertyName("globalSelections")]
    public Dictionary<string, GlobalSelection> GlobalSelections { get; set; } = new();

    [JsonPropertyName("installations")]
    public List<Installation> Installations { get; set; } = new();

    [JsonPropertyName("legacyImports")]
    public List<LegacyImportRecord> LegacyImports { get; set; } = new();
}

/// <summary>legacy.inspectDevSwitch 返回。</summary>
public sealed class LegacyInspection
{
    [JsonPropertyName("found")]
    public bool Found { get; set; }

    [JsonPropertyName("sourcePath")]
    public string SourcePath { get; set; } = string.Empty;

    [JsonPropertyName("readable")]
    public bool Readable { get; set; }

    [JsonPropertyName("valid")]
    public bool? Valid { get; set; }

    [JsonPropertyName("schema")]
    public int? Schema { get; set; }

    [JsonPropertyName("sourceDigest")]
    public string? SourceDigest { get; set; }
}

/// <summary>legacy.previewDevSwitchImport 返回（预览列表=旧状态摘要+差异逐项）。</summary>
public sealed class LegacyPreview
{
    [JsonPropertyName("sourceId")]
    public string SourceId { get; set; } = string.Empty;

    [JsonPropertyName("sourcePath")]
    public string SourcePath { get; set; } = string.Empty;

    [JsonPropertyName("sourceSchema")]
    public int SourceSchema { get; set; }

    [JsonPropertyName("sourceDigest")]
    public string SourceDigest { get; set; } = string.Empty;

    [JsonPropertyName("selections")]
    public Dictionary<string, GlobalSelection>? Selections { get; set; }

    [JsonPropertyName("installations")]
    public List<Installation> Installations { get; set; } = new();

    [JsonPropertyName("unresolved")]
    public List<string> Unresolved { get; set; } = new();

    [JsonPropertyName("unsupported")]
    public List<string> Unsupported { get; set; } = new();

    [JsonPropertyName("duplicateCount")]
    public int DuplicateCount { get; set; }

    [JsonPropertyName("backupDirectory")]
    public string BackupDirectory { get; set; } = string.Empty;
}

public sealed class RuntimeCandidate
{
    [JsonPropertyName("candidateId")]
    public string CandidateId { get; set; } = string.Empty;

    [JsonPropertyName("digest")]
    public string Digest { get; set; } = string.Empty;

    [JsonPropertyName("tool")]
    public string Tool { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("major")]
    public string Major { get; set; } = string.Empty;

    [JsonPropertyName("home")]
    public string Home { get; set; } = string.Empty;

    [JsonPropertyName("binary")]
    public string? Binary { get; set; }

    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    [JsonPropertyName("evidence")]
    public List<string> Evidence { get; set; } = new();

    [JsonPropertyName("availability")]
    public string Availability { get; set; } = string.Empty;

    [JsonPropertyName("confidence")]
    public string Confidence { get; set; } = string.Empty;

    [JsonPropertyName("vendor")]
    public string? Vendor { get; set; }
}

public sealed class DiscoveryIssue
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

public sealed class DiscoveryResult
{
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("candidates")]
    public List<RuntimeCandidate> Candidates { get; set; } = new();

    [JsonPropertyName("issues")]
    public List<DiscoveryIssue> Issues { get; set; } = new();
}

public sealed class RegistrationCounts
{
    [JsonPropertyName("created")]
    public int Created { get; set; }

    [JsonPropertyName("linked")]
    public int Linked { get; set; }

    [JsonPropertyName("skipped")]
    public int Skipped { get; set; }
}

public sealed class RegistrationResult
{
    [JsonPropertyName("state")]
    public UserState State { get; set; } = new();

    [JsonPropertyName("counts")]
    public RegistrationCounts Counts { get; set; } = new();
}

/// <summary>runtime.register 的候选引用（CandidateRef[]）。</summary>
public sealed class CandidateRef
{
    [JsonPropertyName("candidateId")]
    public string CandidateId { get; set; } = string.Empty;

    [JsonPropertyName("digest")]
    public string Digest { get; set; } = string.Empty;

    [JsonPropertyName("tool")]
    public string Tool { get; set; } = string.Empty;

    [JsonPropertyName("home")]
    public string Home { get; set; } = string.Empty;

    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;
}

public sealed class GoEnvChange
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    [JsonPropertyName("from")]
    public string? From { get; set; }

    [JsonPropertyName("to")]
    public string? To { get; set; }

    /// <summary>set | unset</summary>
    [JsonPropertyName("action")]
    public string Action { get; set; } = string.Empty;
}

public sealed class ToolConfigPreset
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;
}

public sealed class ToolConfigItem
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;

    [JsonPropertyName("editable")]
    public bool Editable { get; set; }

    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    [JsonPropertyName("presets")]
    public List<ToolConfigPreset>? Presets { get; set; }

    [JsonPropertyName("note")]
    public string? Note { get; set; }
}

public sealed class ToolConfigReport
{
    [JsonPropertyName("tool")]
    public string Tool { get; set; } = string.Empty;

    [JsonPropertyName("binary")]
    public string? Binary { get; set; }

    [JsonPropertyName("items")]
    public List<ToolConfigItem> Items { get; set; } = new();

    [JsonPropertyName("note")]
    public string? Note { get; set; }
}

public sealed class ToolConfigSetResult
{
    [JsonPropertyName("change")]
    public GoEnvChange Change { get; set; } = new();

    [JsonPropertyName("report")]
    public ToolConfigReport Report { get; set; } = new();
}

public sealed class RemovePreview
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("runtime")]
    public string Runtime { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    [JsonPropertyName("localHome")]
    public string LocalHome { get; set; } = string.Empty;

    [JsonPropertyName("ownedByProduct")]
    public bool OwnedByProduct { get; set; }

    [JsonPropertyName("willDeleteDir")]
    public bool WillDeleteDir { get; set; }

    [JsonPropertyName("isDefault")]
    public bool IsDefault { get; set; }
}

public sealed class RemoveResult
{
    [JsonPropertyName("preview")]
    public RemovePreview Preview { get; set; } = new();

    [JsonPropertyName("state")]
    public UserState State { get; set; } = new();

    [JsonPropertyName("removed")]
    public bool Removed { get; set; }

    [JsonPropertyName("dirDeleted")]
    public bool DirDeleted { get; set; }

    [JsonPropertyName("wasDefault")]
    public bool WasDefault { get; set; }
}

// ---- 运行时安装（长时操作，事件经 event.install 推送） ----

public sealed class InstallMirror
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;
}

public sealed class InstallOption
{
    [JsonPropertyName("tool")]
    public string Tool { get; set; } = string.Empty;

    [JsonPropertyName("providerId")]
    public string ProviderId { get; set; } = string.Empty;

    [JsonPropertyName("mirrors")]
    public List<InstallMirror> Mirrors { get; set; } = new();

    [JsonPropertyName("versionSelectors")]
    public List<string> VersionSelectors { get; set; } = new();

    [JsonPropertyName("supportedPlatforms")]
    public List<string> SupportedPlatforms { get; set; } = new();

    [JsonPropertyName("supportedArchs")]
    public List<string> SupportedArchs { get; set; } = new();

    [JsonPropertyName("unsupported")]
    public string? Unsupported { get; set; }
}

public sealed class InstallPackageInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = string.Empty;

    [JsonPropertyName("checksumAlgorithm")]
    public string ChecksumAlgorithm { get; set; } = string.Empty;

    [JsonPropertyName("checksum")]
    public string Checksum { get; set; } = string.Empty;

    [JsonPropertyName("estimatedBytes")]
    public long? EstimatedBytes { get; set; }
}

/// <summary>安装计划（含 planId/planDigest，start 时防漂移）。</summary>
public sealed class InstallPlan
{
    [JsonPropertyName("planId")]
    public string PlanId { get; set; } = string.Empty;

    [JsonPropertyName("planDigest")]
    public string PlanDigest { get; set; } = string.Empty;

    [JsonPropertyName("tool")]
    public string Tool { get; set; } = string.Empty;

    [JsonPropertyName("providerId")]
    public string ProviderId { get; set; } = string.Empty;

    [JsonPropertyName("mirror")]
    public string Mirror { get; set; } = string.Empty;

    [JsonPropertyName("requestedSelector")]
    public string RequestedSelector { get; set; } = string.Empty;

    [JsonPropertyName("resolvedVersion")]
    public string ResolvedVersion { get; set; } = string.Empty;

    [JsonPropertyName("os")]
    public string Os { get; set; } = string.Empty;

    [JsonPropertyName("arch")]
    public string Arch { get; set; } = string.Empty;

    [JsonPropertyName("packages")]
    public List<InstallPackageInfo> Packages { get; set; } = new();

    [JsonPropertyName("targetHome")]
    public string TargetHome { get; set; } = string.Empty;

    [JsonPropertyName("estimatedBytes")]
    public long? EstimatedBytes { get; set; }

    [JsonPropertyName("targetExists")]
    public bool TargetExists { get; set; }

    [JsonPropertyName("expiresAt")]
    public string ExpiresAt { get; set; } = string.Empty;
}

public sealed class InstallTaskError
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

public sealed class InstallProgress
{
    /// <summary>phase 值沿承运行时上下文，直出不翻译改义。</summary>
    [JsonPropertyName("phase")]
    public string Phase { get; set; } = string.Empty;

    [JsonPropertyName("package")]
    public string? Package { get; set; }

    [JsonPropertyName("receivedBytes")]
    public long? ReceivedBytes { get; set; }

    [JsonPropertyName("totalBytes")]
    public long? TotalBytes { get; set; }
}

public sealed class InstallPackageResult
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = string.Empty;

    /// <summary>pending | done | reused | failed（install.packageState）。</summary>
    [JsonPropertyName("state")]
    public string State { get; set; } = "pending";

    [JsonPropertyName("error")]
    public InstallTaskError? Error { get; set; }

    /// <summary>展示辅助：分包错误码（无错误时空串）。</summary>
    [JsonIgnore]
    public string ErrorText => Error?.Code ?? string.Empty;
}

/// <summary>安装任务（InstallTask；state 值沿用运行时上下文，契约不新增状态值）。</summary>
public sealed class InstallTask
{
    [JsonPropertyName("taskId")]
    public string TaskId { get; set; } = string.Empty;

    [JsonPropertyName("planId")]
    public string PlanId { get; set; } = string.Empty;

    [JsonPropertyName("planDigest")]
    public string PlanDigest { get; set; } = string.Empty;

    /// <summary>confirmed|downloading|verifying|extracting|registering|complete|failed|cancelled|partial</summary>
    [JsonPropertyName("state")]
    public string State { get; set; } = string.Empty;

    [JsonPropertyName("progress")]
    public InstallProgress Progress { get; set; } = new();

    [JsonPropertyName("packages")]
    public List<InstallPackageResult> Packages { get; set; } = new();

    [JsonPropertyName("installationId")]
    public string? InstallationId { get; set; }

    [JsonPropertyName("error")]
    public InstallTaskError? Error { get; set; }

    public bool IsActive =>
        State is "confirmed" or "downloading" or "verifying" or "extracting" or "registering";
}

/// <summary>event.install 通知帧 params（{sequence, taskId, task}，与 runtimeinstall.Event 逐一等价）。</summary>
public sealed class InstallEventEnvelope
{
    [JsonPropertyName("sequence")]
    public ulong Sequence { get; set; }

    [JsonPropertyName("taskId")]
    public string TaskId { get; set; } = string.Empty;

    [JsonPropertyName("task")]
    public InstallTask? Task { get; set; }
}
