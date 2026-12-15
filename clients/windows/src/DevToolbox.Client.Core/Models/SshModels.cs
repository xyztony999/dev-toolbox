using System.Text.Json.Serialization;

namespace DevToolbox.Client.Core.Models;

/// <summary>
/// ssh-access DTO（api-ssh-access.md）。
/// 私钥和口令正文不进入这些类型：它们只出现在 import / password.set 的当次请求参数里。
/// </summary>
public static class SshCode
{
    public const string PurposeHostLogin = "host_login";
    public const string PurposeRepo = "repo";

    public const string KeyActive = "active";
    public const string KeyRetired = "retired";

    public const string HostEnabled = "enabled";
    public const string HostDisabled = "disabled";

    public const string PasswordSet = "set";
    public const string PasswordUnset = "unset";

    public const string ConnectivityUnknown = "unknown";
    public const string ConnectivityOk = "ok";
    public const string ConnectivityFailed = "failed";

    public const string OpProbe = "probe";
    public const string OpExec = "exec";
    public const string OpUpload = "upload";
    public const string OpDownload = "download";

    public const string GrantActive = "active";
    public const string GrantRevoked = "revoked";

    public const string AlgorithmEd25519 = "ed25519";
    public const string AlgorithmRsa = "rsa";
}

public sealed class SshSettings
{
    [JsonPropertyName("confirmTimeoutSec")]
    public int ConfirmTimeoutSec { get; set; }

    [JsonPropertyName("commandTimeoutSec")]
    public int CommandTimeoutSec { get; set; }
}

public sealed class SshKey
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("purpose")]
    public string Purpose { get; set; } = string.Empty;

    [JsonPropertyName("publicKey")]
    public string PublicKey { get; set; } = string.Empty;

    [JsonPropertyName("algorithm")]
    public string Algorithm { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("createdAt")]
    public string? CreatedAt { get; set; }

    [JsonPropertyName("updatedAt")]
    public string? UpdatedAt { get; set; }
}

public sealed class SshPublicKeyResult
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("publicKey")]
    public string PublicKey { get; set; } = string.Empty;
}

public sealed class SshHost
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("alias")]
    public string Alias { get; set; } = string.Empty;

    [JsonPropertyName("address")]
    public string Address { get; set; } = string.Empty;

    [JsonPropertyName("port")]
    public int Port { get; set; } = 22;

    [JsonPropertyName("loginUser")]
    public string LoginUser { get; set; } = string.Empty;

    [JsonPropertyName("keyId")]
    public string KeyId { get; set; } = string.Empty;

    /// <summary>set / unset。不是口令正文。</summary>
    [JsonPropertyName("passwordPresence")]
    public string PasswordPresence { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("connectivity")]
    public string Connectivity { get; set; } = string.Empty;

    [JsonPropertyName("connectivityCheckedAt")]
    public string? ConnectivityCheckedAt { get; set; }

    [JsonPropertyName("createdAt")]
    public string? CreatedAt { get; set; }

    [JsonPropertyName("updatedAt")]
    public string? UpdatedAt { get; set; }
}

public sealed class SshProbeResult
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("connectivity")]
    public string Connectivity { get; set; } = string.Empty;
}

public sealed class SshRepoTarget
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("platform")]
    public string Platform { get; set; } = string.Empty;

    [JsonPropertyName("accountOrRepo")]
    public string AccountOrRepo { get; set; } = string.Empty;

    [JsonPropertyName("keyId")]
    public string KeyId { get; set; } = string.Empty;

    [JsonPropertyName("createdAt")]
    public string? CreatedAt { get; set; }

    [JsonPropertyName("updatedAt")]
    public string? UpdatedAt { get; set; }
}

public sealed class SshGrant
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("hostAlias")]
    public string HostAlias { get; set; } = string.Empty;

    [JsonPropertyName("ops")]
    public List<string> Ops { get; set; } = new();

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("createdAt")]
    public string? CreatedAt { get; set; }

    [JsonPropertyName("updatedAt")]
    public string? UpdatedAt { get; set; }
}

/// <summary>代执行摘要。无地址、无口令、无私钥。download 的文件字节不在此类型里。</summary>
public sealed class SshExecutionSummary
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("hostAlias")]
    public string HostAlias { get; set; } = string.Empty;

    [JsonPropertyName("op")]
    public string Op { get; set; } = string.Empty;

    [JsonPropertyName("command")]
    public string? Command { get; set; }

    [JsonPropertyName("localPath")]
    public string? LocalPath { get; set; }

    [JsonPropertyName("remotePath")]
    public string? RemotePath { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("resultSummary")]
    public string? ResultSummary { get; set; }

    [JsonPropertyName("exitCode")]
    public int? ExitCode { get; set; }

    [JsonPropertyName("createdAt")]
    public string? CreatedAt { get; set; }

    [JsonPropertyName("updatedAt")]
    public string? UpdatedAt { get; set; }

    /// <summary>确认截止时间。事件载荷必有；listPending 摘要若带回则用于补开确认窗。</summary>
    [JsonPropertyName("deadline")]
    public string? Deadline { get; set; }
}

/// <summary>event.sshConfirm 的 params。字段与契约一致，不接收地址、口令、私钥。</summary>
public sealed class SshConfirmParams
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("hostAlias")]
    public string HostAlias { get; set; } = string.Empty;

    [JsonPropertyName("op")]
    public string Op { get; set; } = string.Empty;

    [JsonPropertyName("command")]
    public string? Command { get; set; }

    [JsonPropertyName("localPath")]
    public string? LocalPath { get; set; }

    [JsonPropertyName("remotePath")]
    public string? RemotePath { get; set; }

    [JsonPropertyName("deadline")]
    public string? Deadline { get; set; }
}

public sealed class SshItemList<T>
{
    [JsonPropertyName("items")]
    public List<T> Items { get; set; } = new();
}
