using System.Text.Json.Serialization;

namespace DevToolbox.Client.Core.Models;

/// <summary>git 域 DTO（对照 types.ts 与 internal/gitidentity 视图字段）。</summary>
public sealed class GitInsteadOf
{
    [JsonPropertyName("original")]
    public string Original { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;
}

public sealed class GitAccount
{
    [JsonPropertyName("host")]
    public string Host { get; set; } = string.Empty;

    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;
}

/// <summary>Git 档案（id/name/email/signingKey?/gpgSign?/gpgFormat?/customKv?/insteadOf?/accounts?/gitdirs?）。</summary>
public sealed class GitProfile
{

    public override string ToString() => Name;
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("signingKey")]
    public string? SigningKey { get; set; }

    [JsonPropertyName("gpgSign")]
    public bool? GpgSign { get; set; }

    [JsonPropertyName("gpgFormat")]
    public string? GpgFormat { get; set; }

    [JsonPropertyName("customKv")]
    public Dictionary<string, string>? CustomKv { get; set; }

    [JsonPropertyName("insteadOf")]
    public List<GitInsteadOf>? InsteadOf { get; set; }

    [JsonPropertyName("accounts")]
    public List<GitAccount>? Accounts { get; set; }

    [JsonPropertyName("gitdirs")]
    public List<string>? Gitdirs { get; set; }

    /// <summary>展示辅助：档案行首字母。</summary>
    [JsonIgnore]
    public string InitialText => string.IsNullOrWhiteSpace(Name) ? "?" : Name.Trim().Substring(0, 1).ToUpperInvariant();

    /// <summary>展示辅助：签名/重写/账号摘要（档案行元信息）。</summary>
    [JsonIgnore]
    public string MetaText
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(SigningKey))
                parts.Add(GpgSign == true ? "提交签名" : "签名密钥（未启用）");
            if (InsteadOf is { Count: > 0 }) parts.Add($"URL 重写 {InsteadOf.Count} 条");
            if (Accounts is { Count: > 0 }) parts.Add($"账号 {string.Join("、", Accounts.Select(a => a.Host))}");
            return string.Join(" · ", parts);
        }
    }

    /// <summary>展示辅助：生效范围（目录规则列表）。</summary>
    [JsonIgnore]
    public string ScopeText
    {
        get
        {
            if (Gitdirs is not { Count: > 0 })
                return "还没用在任何地方。可以设为全局默认，或绑定一个目录。";
            return string.Join("；", Gitdirs.Select(dir => $"{dir} 及其子目录"));
        }
    }
}

/// <summary>ProfileMarks{globalId?, localIds?, boundDirs}（legacy.go）。</summary>
public sealed class GitProfileMarks
{
    [JsonPropertyName("globalId")]
    public string? GlobalId { get; set; }

    [JsonPropertyName("localIds")]
    public List<string>? LocalIds { get; set; }

    [JsonPropertyName("boundDirs")]
    public int BoundDirs { get; set; }
}

public sealed class GitBootstrapSettings
{
    [JsonPropertyName("scanRoot")]
    public string ScanRoot { get; set; } = string.Empty;

    [JsonPropertyName("scanDepth")]
    public int ScanDepth { get; set; }
}

/// <summary>git.bootstrap 返回（首屏一次拉齐）。</summary>
public sealed class GitBootstrapResult
{
    [JsonPropertyName("profiles")]
    public List<GitProfile> Profiles { get; set; } = new();

    [JsonPropertyName("marks")]
    public GitProfileMarks Marks { get; set; } = new();

    [JsonPropertyName("credentials")]
    public List<GitCredentialEntry> Credentials { get; set; } = new();

    [JsonPropertyName("settings")]
    public GitBootstrapSettings Settings { get; set; } = new();
}

/// <summary>git.listProfiles 返回。</summary>
public sealed class GitProfilesResult
{
    [JsonPropertyName("profiles")]
    public List<GitProfile> Profiles { get; set; } = new();

    [JsonPropertyName("marks")]
    public GitProfileMarks Marks { get; set; } = new();
}

/// <summary>ConfigChange{action,key,scope,target?,from?,to?}（apply.go）。</summary>
public sealed class GitConfigChange
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = string.Empty;

    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    [JsonPropertyName("scope")]
    public string Scope { get; set; } = string.Empty;

    [JsonPropertyName("target")]
    public string? Target { get; set; }

    /// <summary>后端为 *string：未设置 null，键存在但为空为空串。</summary>
    [JsonPropertyName("from")]
    public string? From { get; set; }

    [JsonPropertyName("to")]
    public string? To { get; set; }

    /// <summary>展示辅助：当前值（ChangeTable 当前值列）。</summary>
    [JsonIgnore]
    public string FromText
    {
        get
        {
            var text = (From ?? string.Empty).Trim();
            return string.IsNullOrEmpty(text) ? "未设置" : text;
        }
    }

    /// <summary>展示辅助：应用后（unset → 清除）。</summary>
    [JsonIgnore]
    public string ToText
    {
        get
        {
            if (string.Equals(Action, "unset", StringComparison.OrdinalIgnoreCase))
                return "清除";
            var text = (To ?? string.Empty).Trim();
            return string.IsNullOrEmpty(text) ? "空" : text;
        }
    }
}

/// <summary>git.applyProfile scope=repos 的逐仓库结果。</summary>
public sealed class GitApplyTargetResult
{
    [JsonPropertyName("target")]
    public string Target { get; set; } = string.Empty;

    /// <summary>success | failed | skipped（skipped=dryRun 未写入）。</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("changes")]
    public List<GitConfigChange>? Changes { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }

    /// <summary>展示辅助：状态行（failed 时附原因，替代行内 error 列）。</summary>
    [JsonIgnore]
    public bool HasError => !string.IsNullOrEmpty(Error);

    /// <summary>展示辅助：状态行文本。</summary>
    [JsonIgnore]
    public string StatusLine => HasError ? $"{Status}：{Error}" : Status;
}

/// <summary>git.applyProfile scope=global 的返回（预览与应用同构）。</summary>
public sealed class GitGlobalApplyResult
{
    [JsonPropertyName("scope")]
    public string Scope { get; set; } = "global";

    [JsonPropertyName("changes")]
    public List<GitConfigChange>? Changes { get; set; }
}

public sealed class GitKeyOrigin
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public string? Value { get; set; }

    /// <summary>local | includeIf | global | none</summary>
    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;
}

/// <summary>git.effectiveIdentity 返回（Git 为事实源）。</summary>
public sealed class GitEffectiveIdentity
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("repoRoot")]
    public string? RepoRoot { get; set; }

    /// <summary>none | manual | profileId</summary>
    [JsonPropertyName("resolved")]
    public string Resolved { get; set; } = string.Empty;

    [JsonPropertyName("profileId")]
    public string? ProfileId { get; set; }

    [JsonPropertyName("keys")]
    public List<GitKeyOrigin> Keys { get; set; } = new();

    [JsonPropertyName("insteadOf")]
    public List<GitInsteadOf>? InsteadOf { get; set; }

    [JsonPropertyName("accounts")]
    public List<GitAccount>? Accounts { get; set; }

    [JsonPropertyName("promptLine")]
    public string? PromptLine { get; set; }
}

/// <summary>git.unbindProfile 的漂移报告 SnippetDrift{id,drift,missing,unknown,keys?}。</summary>
public sealed class GitSnippetDrift
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("drift")]
    public bool Drift { get; set; }

    [JsonPropertyName("missing")]
    public bool Missing { get; set; }

    [JsonPropertyName("unknown")]
    public bool Unknown { get; set; }

    [JsonPropertyName("keys")]
    public List<string>? Keys { get; set; }
}

public sealed class GitUnbindResult
{
    [JsonPropertyName("profile")]
    public GitProfile Profile { get; set; } = new();

    [JsonPropertyName("drift")]
    public GitSnippetDrift? Drift { get; set; }
}

public sealed class GitDoctorFinding
{
    [JsonPropertyName("check")]
    public string Check { get; set; } = string.Empty;

    /// <summary>info | warn | error</summary>
    [JsonPropertyName("level")]
    public string Level { get; set; } = string.Empty;

    [JsonPropertyName("detail")]
    public string Detail { get; set; } = string.Empty;
}

public sealed class GitDoctorBinding
{
    [JsonPropertyName("profileId")]
    public string ProfileId { get; set; } = string.Empty;

    [JsonPropertyName("dir")]
    public string Dir { get; set; } = string.Empty;

    [JsonPropertyName("dirExists")]
    public bool DirExists { get; set; }

    [JsonPropertyName("snippetOk")]
    public bool SnippetOk { get; set; }

    [JsonPropertyName("snippetMissing")]
    public bool? SnippetMissing { get; set; }

    [JsonPropertyName("drift")]
    public GitSnippetDrift? Drift { get; set; }
}

public sealed class GitDoctorReport
{
    [JsonPropertyName("findings")]
    public List<GitDoctorFinding> Findings { get; set; } = new();

    [JsonPropertyName("bindings")]
    public List<GitDoctorBinding> Bindings { get; set; } = new();

    [JsonPropertyName("orphanSnippets")]
    public List<string> OrphanSnippets { get; set; } = new();

    [JsonPropertyName("hookPresent")]
    public bool HookPresent { get; set; }

    /// <summary>展示辅助：include 钩子状态文案。</summary>
    [JsonIgnore]
    public string HookLabelText => HookPresent ? "就位" : "缺失";
}

public sealed class GitRemoteInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("pushUrls")]
    public List<string>? PushUrls { get; set; }

    [JsonPropertyName("mirror")]
    public bool Mirror { get; set; }

    [JsonPropertyName("account")]
    public string? Account { get; set; }

    /// <summary>展示辅助：fetch 地址（无地址时显示「（无）」）。</summary>
    [JsonIgnore]
    public string UrlText => string.IsNullOrWhiteSpace(Url) ? "（无）" : Url;
}

public sealed class GitScanSummary
{
    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("withLocal")]
    public int WithLocal { get; set; }

    [JsonPropertyName("withIncludeIf")]
    public int WithIncludeIf { get; set; }

    [JsonPropertyName("missing")]
    public int Missing { get; set; }

    [JsonPropertyName("manual")]
    public int Manual { get; set; }

    [JsonPropertyName("mirrored")]
    public int Mirrored { get; set; }
}

public sealed class GitScanRow
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("relative")]
    public string Relative { get; set; } = string.Empty;

    [JsonPropertyName("identityId")]
    public string? IdentityId { get; set; }

    /// <summary>ok | missing | manual</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("hasLocal")]
    public bool HasLocal { get; set; }

    [JsonPropertyName("localName")]
    public string? LocalName { get; set; }

    [JsonPropertyName("localEmail")]
    public string? LocalEmail { get; set; }

    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    [JsonPropertyName("remotes")]
    public List<GitRemoteInfo> Remotes { get; set; } = new();

    /// <summary>展示辅助：身份与镜像附加信息（扫描行）。</summary>
    [JsonIgnore]
    public string ExtraText
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(IdentityId)) parts.Add(IdentityId);
            if (Remotes.Any(r => r.Mirror)) parts.Add("镜像推送");
            return parts.Count == 0 ? string.Empty : "，" + string.Join("，", parts);
        }
    }
}

public sealed class GitScanResult
{
    [JsonPropertyName("root")]
    public string Root { get; set; } = string.Empty;

    [JsonPropertyName("rows")]
    public List<GitScanRow> Rows { get; set; } = new();

    [JsonPropertyName("summary")]
    public GitScanSummary Summary { get; set; } = new();
}

public sealed class GitAuditAuthor
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("count")]
    public int Count { get; set; }

    [JsonPropertyName("profileId")]
    public string? ProfileId { get; set; }

    [JsonPropertyName("polluted")]
    public bool? Polluted { get; set; }

    /// <summary>展示辅助：提交计数 + 污染标注（审计作者行）。</summary>
    [JsonIgnore]
    public string AuthorLine => $"{Count} 次提交" + (Polluted is null ? string.Empty : Polluted == true ? "，污染" : "，一致");
}

public sealed class GitAuditReport
{
    [JsonPropertyName("repo")]
    public string Repo { get; set; } = string.Empty;

    [JsonPropertyName("expectedProfileId")]
    public string? ExpectedProfileId { get; set; }

    [JsonPropertyName("authors")]
    public List<GitAuditAuthor> Authors { get; set; } = new();

    [JsonPropertyName("mailmapSuggestion")]
    public string? MailmapSuggestion { get; set; }

    [JsonPropertyName("strictPassed")]
    public bool? StrictPassed { get; set; }

    [JsonPropertyName("empty")]
    public bool Empty { get; set; }

    /// <summary>展示辅助：仓库 + strict 结论（审计头部）。</summary>
    [JsonIgnore]
    public string AuditHeadline => Repo + (StrictPassed is null ? string.Empty : StrictPassed == true ? "（strict 通过）" : "（strict 未通过）");
}

/// <summary>git.legacyPreview 返回（gitid 迁移预览）。</summary>
public sealed class GitLegacyPreview
{
    [JsonPropertyName("found")]
    public bool Found { get; set; }

    [JsonPropertyName("sourcePath")]
    public string? SourcePath { get; set; }

    [JsonPropertyName("readable")]
    public bool Readable { get; set; }

    [JsonPropertyName("valid")]
    public bool Valid { get; set; }

    [JsonPropertyName("sourceDigest")]
    public string? SourceDigest { get; set; }

    [JsonPropertyName("profiles")]
    public List<GitProfile> Profiles { get; set; } = new();

    [JsonPropertyName("idConflicts")]
    public List<string> IdConflicts { get; set; } = new();

    [JsonPropertyName("duplicateEmails")]
    public List<string> DuplicateEmails { get; set; } = new();

    [JsonPropertyName("backupDirectory")]
    public string? BackupDirectory { get; set; }
}

/// <summary>git.legacyImport / legacy.importDevSwitch 的导入记录形态。</summary>
public sealed class GitImportRecord
{
    [JsonPropertyName("sourceKind")]
    public string SourceKind { get; set; } = string.Empty;

    [JsonPropertyName("sourceDigest")]
    public string SourceDigest { get; set; } = string.Empty;

    [JsonPropertyName("backupPath")]
    public string BackupPath { get; set; } = string.Empty;

    [JsonPropertyName("importedAt")]
    public string ImportedAt { get; set; } = string.Empty;

    [JsonPropertyName("created")]
    public int Created { get; set; }

    [JsonPropertyName("skipped")]
    public int Skipped { get; set; }

    [JsonPropertyName("conflicts")]
    public int Conflicts { get; set; }
}

/// <summary>凭据清单条目（无密文，产品纪律 3）。</summary>
public sealed class GitCredentialEntry
{
    [JsonPropertyName("host")]
    public string Host { get; set; } = string.Empty;

    [JsonPropertyName("username")]
    public string? Username { get; set; }
}

// ---- 密钥（git-gpg-keygen） ----

public sealed class KeygenToolStatus
{
    /// <summary>openpgp | ssh</summary>
    [JsonPropertyName("keyType")]
    public string KeyType { get; set; } = string.Empty;

    [JsonPropertyName("available")]
    public bool Available { get; set; }

    [JsonPropertyName("executablePath")]
    public string? ExecutablePath { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }
}

public sealed class KeygenAlgorithmOption
{
    [JsonPropertyName("keyType")]
    public string KeyType { get; set; } = string.Empty;

    [JsonPropertyName("values")]
    public List<string> Values { get; set; } = new();
}

public sealed class KeygenExpiryOption
{
    [JsonPropertyName("keyType")]
    public string KeyType { get; set; } = string.Empty;

    [JsonPropertyName("values")]
    public List<string> Values { get; set; } = new();

    [JsonPropertyName("default")]
    public string Default { get; set; } = "never";
}

public sealed class KeygenDefaults
{
    [JsonPropertyName("openpgp")]
    public KeygenDefaultValues? OpenPgp { get; set; }

    [JsonPropertyName("ssh")]
    public KeygenDefaultValues? Ssh { get; set; }
}

public sealed class KeygenDefaultValues
{
    [JsonPropertyName("algorithm")]
    public string Algorithm { get; set; } = string.Empty;

    [JsonPropertyName("expiry")]
    public string Expiry { get; set; } = string.Empty;
}

/// <summary>git.keygenOptions 能力探测（KeygenOptionsProbe）。</summary>
public sealed class KeygenOptions
{
    [JsonPropertyName("tools")]
    public List<KeygenToolStatus> Tools { get; set; } = new();

    [JsonPropertyName("algorithms")]
    public List<KeygenAlgorithmOption> Algorithms { get; set; } = new();

    [JsonPropertyName("expiries")]
    public List<KeygenExpiryOption> Expiries { get; set; } = new();

    [JsonPropertyName("defaults")]
    public KeygenDefaults Defaults { get; set; } = new();

    [JsonPropertyName("sshDefaultPathHint")]
    public string? SshDefaultPathHint { get; set; }
}

/// <summary>git.keygenPreview/keygenCreate/keySelect 请求体（KeygenCreateRequest）。</summary>
public sealed class KeygenCreateRequest
{
    [JsonPropertyName("profileId")]
    public string ProfileId { get; set; } = string.Empty;

    [JsonPropertyName("keyType")]
    public string KeyType { get; set; } = string.Empty;

    [JsonPropertyName("algorithm")]
    public string? Algorithm { get; set; }

    [JsonPropertyName("expiry")]
    public string? Expiry { get; set; }

    /// <summary>凭据纪律：口令仅在请求帧内有效，客户端不缓存。</summary>
    [JsonPropertyName("passphrase")]
    public string? Passphrase { get; set; }

    [JsonPropertyName("enableGpgSign")]
    public bool? EnableGpgSign { get; set; }

    [JsonPropertyName("comment")]
    public string? Comment { get; set; }

    [JsonPropertyName("outputPath")]
    public string? OutputPath { get; set; }

    [JsonPropertyName("dryRun")]
    public bool? DryRun { get; set; }

    [JsonPropertyName("confirm")]
    public bool? Confirm { get; set; }
}

/// <summary>git.keygenPreview 预览。</summary>
public sealed class KeygenPlan
{
    [JsonPropertyName("profileId")]
    public string ProfileId { get; set; } = string.Empty;

    [JsonPropertyName("keyType")]
    public string KeyType { get; set; } = string.Empty;

    [JsonPropertyName("toolPath")]
    public string ToolPath { get; set; } = string.Empty;

    [JsonPropertyName("commandSummary")]
    public List<string> CommandSummary { get; set; } = new();

    [JsonPropertyName("profilePatch")]
    public KeygenProfilePatch? ProfilePatch { get; set; }

    [JsonPropertyName("warnings")]
    public List<string> Warnings { get; set; } = new();

    [JsonPropertyName("wouldFail")]
    public string? WouldFail { get; set; }
}

public sealed class KeygenProfilePatch
{
    [JsonPropertyName("signingKey")]
    public string SigningKey { get; set; } = string.Empty;

    [JsonPropertyName("gpgFormat")]
    public string GpgFormat { get; set; } = string.Empty;

    [JsonPropertyName("gpgSign")]
    public bool GpgSign { get; set; }
}

/// <summary>git.keygenCreate/keySelect 结果（部分失败时亦在 error.data.partial 携带）。</summary>
public sealed class KeygenResult
{
    [JsonPropertyName("profile")]
    public GitProfile? Profile { get; set; }

    [JsonPropertyName("keyType")]
    public string KeyType { get; set; } = string.Empty;

    [JsonPropertyName("signingKey")]
    public string SigningKey { get; set; } = string.Empty;

    [JsonPropertyName("fingerprint")]
    public string? Fingerprint { get; set; }

    [JsonPropertyName("publicKeyPath")]
    public string? PublicKeyPath { get; set; }

    [JsonPropertyName("publicKeyPreview")]
    public string? PublicKeyPreview { get; set; }

    [JsonPropertyName("localKeyCreated")]
    public bool LocalKeyCreated { get; set; }

    [JsonPropertyName("profileUpdated")]
    public bool ProfileUpdated { get; set; }

    [JsonPropertyName("warning")]
    public string? Warning { get; set; }
}

/// <summary>git.keyList 条目（LocalKeySummary）。</summary>
public sealed class LocalKeySummary
{
    [JsonPropertyName("keyType")]
    public string KeyType { get; set; } = string.Empty;

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("fingerprint")]
    public string Fingerprint { get; set; } = string.Empty;

    [JsonPropertyName("uidOrComment")]
    public string UidOrComment { get; set; } = string.Empty;

    [JsonPropertyName("publicKeyPath")]
    public string? PublicKeyPath { get; set; }

    [JsonPropertyName("createdAt")]
    public string? CreatedAt { get; set; }

    /// <summary>展示辅助：uid/注释 + 公钥路径（密钥行元信息）。</summary>
    [JsonIgnore]
    public string MetaLine => UidOrComment + (string.IsNullOrWhiteSpace(PublicKeyPath) ? string.Empty : " · " + PublicKeyPath);
}

/// <summary>git.keyExport 请求（KeyExportRequest）。</summary>
public sealed class KeyExportRequest
{
    [JsonPropertyName("keyType")]
    public string KeyType { get; set; } = string.Empty;

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("writePath")]
    public string? WritePath { get; set; }

    [JsonPropertyName("overwrite")]
    public bool? Overwrite { get; set; }

    [JsonPropertyName("confirm")]
    public bool? Confirm { get; set; }
}

/// <summary>git.keyExport 返回。</summary>
public sealed class PublicKeyExport
{
    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("writtenPath")]
    public string? WrittenPath { get; set; }
}
