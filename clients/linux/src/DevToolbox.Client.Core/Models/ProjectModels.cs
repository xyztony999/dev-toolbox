using System.Text.Json.Serialization;

namespace DevToolbox.Client.Core.Models;

/// <summary>项目域 DTO（对照 frontend/src/types.ts 与 internal/project/model.go 的视图字段）。</summary>
public sealed class Evidence
{
    [JsonPropertyName("sourcePath")]
    public string SourcePath { get; set; } = string.Empty;

    [JsonPropertyName("locator")]
    public string Locator { get; set; } = string.Empty;

    [JsonPropertyName("rawValue")]
    public string RawValue { get; set; } = string.Empty;

    [JsonPropertyName("parserId")]
    public string ParserId { get; set; } = string.Empty;

    [JsonPropertyName("observedAt")]
    public string? ObservedAt { get; set; }
}

public sealed class RuntimeRequirement
{
    [JsonPropertyName("runtime")]
    public string Runtime { get; set; } = string.Empty;

    [JsonPropertyName("rawConstraint")]
    public string? RawConstraint { get; set; }

    [JsonPropertyName("normalizedConstraint")]
    public string? NormalizedConstraint { get; set; }

    [JsonPropertyName("sourcePath")]
    public string? SourcePath { get; set; }

    [JsonPropertyName("confidence")]
    public string Confidence { get; set; } = string.Empty;

    /// <summary>resolved | unknown | conflict | unsupported</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("evidence")]
    public List<Evidence>? Evidence { get; set; }

    /// <summary>展示辅助：约束 + 来源路径（需求行）。</summary>
    [JsonIgnore]
    public string ConstraintLine
    {
        get
        {
            var constraint = string.IsNullOrWhiteSpace(RawConstraint) ? "未声明" : RawConstraint;
            var source = string.IsNullOrWhiteSpace(SourcePath) ? string.Empty : "  · " + SourcePath;
            return constraint + source;
        }
    }
}

public sealed class Repository
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    /// <summary>normal | worktree | nested | unknown</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = string.Empty;

    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    [JsonPropertyName("branch")]
    public string? Branch { get; set; }

    [JsonPropertyName("remoteName")]
    public string? RemoteName { get; set; }

    [JsonPropertyName("remoteUrl")]
    public string? RemoteUrl { get; set; }

    [JsonPropertyName("userName")]
    public string? UserName { get; set; }

    [JsonPropertyName("userEmail")]
    public string? UserEmail { get; set; }

    /// <summary>展示辅助：来源 + 项目级身份（仓库行）。</summary>
    [JsonIgnore]
    public string SourceLine => Source + (string.IsNullOrWhiteSpace(UserName) ? string.Empty : $" · {UserName}<{UserEmail}>（项目级）");
}

public sealed class Module
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("relativePath")]
    public string RelativePath { get; set; } = string.Empty;

    [JsonPropertyName("buildSystems")]
    public List<string> BuildSystems { get; set; } = new();

    [JsonPropertyName("requirements")]
    public List<RuntimeRequirement> Requirements { get; set; } = new();

    /// <summary>展示辅助：构建系统标签行（模块卡）。</summary>
    [JsonIgnore]
    public string BuildSystemsText => BuildSystems.Count == 0 ? string.Empty : string.Join("  ", BuildSystems);
}

public sealed class ScanIssue
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("severity")]
    public string Severity { get; set; } = string.Empty;

    [JsonPropertyName("relativePath")]
    public string? RelativePath { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    [JsonPropertyName("recoverable")]
    public bool Recoverable { get; set; }
}

/// <summary>project.scanPreview 候选（含 id/evidenceDigest/status）。</summary>
public sealed class Candidate
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("rootPath")]
    public string RootPath { get; set; } = string.Empty;

    [JsonPropertyName("evidenceDigest")]
    public string EvidenceDigest { get; set; } = string.Empty;

    [JsonPropertyName("repositories")]
    public List<Repository> Repositories { get; set; } = new();

    [JsonPropertyName("modules")]
    public List<Module> Modules { get; set; } = new();

    [JsonPropertyName("issues")]
    public List<ScanIssue> Issues { get; set; } = new();

    /// <summary>complete | partial | cancelled</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("scannedAt")]
    public string ScannedAt { get; set; } = string.Empty;
}

public sealed class Project
{

    // UIA 行名沿承显示名（ListViewItem 自动化名兜底走 ToString）
    public override string ToString() => DisplayName;
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("rootPath")]
    public string RootPath { get; set; } = string.Empty;

    [JsonPropertyName("repositories")]
    public List<Repository> Repositories { get; set; } = new();

    [JsonPropertyName("modules")]
    public List<Module> Modules { get; set; } = new();

    [JsonPropertyName("issues")]
    public List<ScanIssue>? Issues { get; set; }

    /// <summary>complete | partial | cancelled</summary>
    [JsonPropertyName("scanStatus")]
    public string ScanStatus { get; set; } = string.Empty;

    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = string.Empty;

    [JsonPropertyName("lastScanAt")]
    public string LastScanAt { get; set; } = string.Empty;

    /// <summary>旧快照无此字段（视为过期，界面提示重扫）。</summary>
    [JsonPropertyName("scanToolVersion")]
    public string? ScanToolVersion { get; set; }

    /// <summary>展示辅助：模块计数（项目行）。</summary>
    [JsonIgnore]
    public string ModuleSummaryText => $"{Modules.Count} 个模块";

    [JsonPropertyName("revision")]
    public ulong Revision { get; set; }
}
