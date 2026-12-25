using System.Text.Json.Serialization;

namespace DevToolbox.Client.Core.Models;

/// <summary>设置域 DTO（视图结构=desktop.go settingsView：schema/revision/theme/customAccent/sourceProjects[]/snapshots[]）。</summary>
public sealed class ClientSettingsView
{
    [JsonPropertyName("schema")]
    public int Schema { get; set; }

    /// <summary>乐观锁基线（settings.setTheme 等写操作的 expectedRevision）。</summary>
    [JsonPropertyName("revision")]
    public ulong Revision { get; set; }

    /// <summary>system | light | dark | custom（client.themeMode）。</summary>
    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "system";

    [JsonPropertyName("customAccent")]
    public string? CustomAccent { get; set; }

    [JsonPropertyName("sourceProjects")]
    public List<SourceProject> SourceProjects { get; set; } = new();

    [JsonPropertyName("snapshots")]
    public List<SnapshotRecord> Snapshots { get; set; } = new();

    /// <summary>启动后自动检查更新（D3 §4.4.2b v1.2 增量；既有设置文件无该键时服务端按开下发，缺省按开处理）。</summary>
    [JsonPropertyName("autoCheckUpdates")]
    public bool AutoCheckUpdates { get; set; } = true;
}

public sealed class SourceProject
{

    public override string ToString() => Path;
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string? Label { get; set; }

    /// <summary>local | shared</summary>
    [JsonPropertyName("binding")]
    public string Binding { get; set; } = "local";

    [JsonPropertyName("note")]
    public string? Note { get; set; }
}

public sealed class SnapshotRecord
{

    public override string ToString() => SourceDigest;
    [JsonPropertyName("sourceDigest")]
    public string SourceDigest { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string? Label { get; set; }

    [JsonPropertyName("backupPath")]
    public string? BackupPath { get; set; }

    [JsonPropertyName("importedAt")]
    public string ImportedAt { get; set; } = string.Empty;

    [JsonPropertyName("applied")]
    public int Applied { get; set; }

    [JsonPropertyName("skipped")]
    public int Skipped { get; set; }

    /// <summary>展示辅助：标签 + 摘要前缀（快照行）。</summary>
    [JsonIgnore]
    public string DisplayLabel
    {
        get
        {
            var prefix = string.IsNullOrWhiteSpace(Label) ? string.Empty : Label + " · ";
            return prefix + (SourceDigest.Length <= 12 ? SourceDigest : SourceDigest.Substring(0, 12));
        }
    }
}

/// <summary>settings.removeSourceProject / importSnapshot 等返回（{settings, removed?/record?/backedUp?}）。</summary>
public sealed class SettingsResult
{
    [JsonPropertyName("settings")]
    public ClientSettingsView Settings { get; set; } = new();

    [JsonPropertyName("removed")]
    public bool? Removed { get; set; }

    [JsonPropertyName("record")]
    public SnapshotRecord? Record { get; set; }

    [JsonPropertyName("backedUp")]
    public bool? BackedUp { get; set; }
}

/// <summary>settings.exportSnapshot 返回（{snapshot:{digest,label}, payload}）。</summary>
public sealed class SnapshotPayload
{
    [JsonPropertyName("snapshot")]
    public SnapshotHeader Snapshot { get; set; } = new();

    [JsonPropertyName("payload")]
    public string Payload { get; set; } = string.Empty;
}

public sealed class SnapshotHeader
{
    [JsonPropertyName("digest")]
    public string Digest { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string? Label { get; set; }
}

/// <summary>settings.toolStatuses 条目（只读探测，AllowPathLookup 语义沿承）。</summary>
public sealed class ToolStatus
{

    public override string ToString() => Tool;
    [JsonPropertyName("tool")]
    public string Tool { get; set; } = string.Empty;

    [JsonPropertyName("available")]
    public bool Available { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }

    [JsonPropertyName("home")]
    public string? Home { get; set; }

    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    [JsonPropertyName("configurable")]
    public bool Configurable { get; set; }

    [JsonPropertyName("configNote")]
    public string? ConfigNote { get; set; }
}

/// <summary>app.info 结果（desktop.go clientInfo）。</summary>
public sealed class ClientInfo
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("scanToolVersion")]
    public string ScanToolVersion { get; set; } = string.Empty;

    [JsonPropertyName("configDir")]
    public string ConfigDir { get; set; } = string.Empty;

    [JsonPropertyName("projectStore")]
    public string ProjectStore { get; set; } = string.Empty;

    [JsonPropertyName("runtimeState")]
    public string RuntimeState { get; set; } = string.Empty;

    [JsonPropertyName("gitIdentity")]
    public string GitIdentity { get; set; } = string.Empty;

    [JsonPropertyName("os")]
    public string Os { get; set; } = string.Empty;

    [JsonPropertyName("arch")]
    public string Arch { get; set; } = string.Empty;
}
