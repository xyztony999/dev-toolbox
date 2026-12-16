using System.Text.Json.Serialization;

namespace DevToolbox.Client.Core.Models;

/// <summary>ssh-access 展示文案与字段裁剪。确认窗只用别名、操作名、命令或路径。</summary>
public static class SshText
{
    public const string PurposeHost = "host_login";
    public const string PurposeRepo = "repo";
    public const string KeyActive = "active";
    public const string KeyRetired = "retired";
    public const string HostEnabled = "enabled";
    public const string HostDisabled = "disabled";
    public const string GrantActive = "active";
    public const string GrantRevoked = "revoked";
    public const string PasswordSet = "set";
    public const string PasswordUnset = "unset";

    public static string Purpose(string? purpose) => purpose switch
    {
        PurposeHost => "主机登录",
        PurposeRepo => "仓库",
        _ => purpose ?? string.Empty,
    };

    public static string Algorithm(string? algorithm) => algorithm switch
    {
        "ed25519" => "Ed25519",
        "rsa" => "RSA",
        _ => algorithm ?? string.Empty,
    };

    public static string KeyStatus(string? status) => status switch
    {
        KeyActive => "可用",
        KeyRetired => "停用",
        _ => status ?? string.Empty,
    };

    public static string HostStatus(string? status) => status switch
    {
        HostEnabled => "启用",
        HostDisabled => "停用",
        _ => status ?? string.Empty,
    };

    public static string GrantStatus(string? status) => status switch
    {
        GrantActive => "生效",
        GrantRevoked => "撤销",
        _ => status ?? string.Empty,
    };

    public static string Password(string? presence) => presence switch
    {
        PasswordSet => "已设置",
        PasswordUnset => "未设置",
        _ => presence ?? string.Empty,
    };

    public static string Connectivity(string? connectivity) => connectivity switch
    {
        "unknown" => "未知",
        "ok" => "成功",
        "failed" => "失败",
        _ => string.IsNullOrWhiteSpace(connectivity) ? "未知" : connectivity,
    };

    public static string OpName(string? op) => op switch
    {
        "probe" => "测试连通",
        "exec" => "执行命令",
        "upload" => "上传文件",
        "download" => "下载文件",
        _ => op ?? string.Empty,
    };

    public static string Ops(IEnumerable<string>? ops)
    {
        if (ops is null)
        {
            return "—";
        }
        var names = ops.Select(OpName).Where(name => name.Length > 0).ToList();
        return names.Count == 0 ? "—" : string.Join("、", names);
    }

    /// <summary>主机/仓库列：公钥前 16 位，空则「未命名」。</summary>
    public static string KeyLabel(string? publicKey)
    {
        var text = (publicKey ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return "未命名";
        }
        return text.Length <= 16 ? text : text[..16];
    }

    public static string TruncatePublicKey(string? publicKey)
    {
        var text = (publicKey ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return "—";
        }
        return text.Length <= 36 ? text : text[..36] + "…";
    }

    /// <summary>待确认列与确认窗：只拼命令或路径，不带地址。</summary>
    public static string CommandOrPath(string? op, string? command, string? localPath, string? remotePath)
    {
        var text = op switch
        {
            "exec" => command,
            "upload" => JoinPath(localPath, remotePath),
            "download" => remotePath,
            "probe" => string.Empty,
            _ => command ?? remotePath ?? localPath,
        };
        return string.IsNullOrWhiteSpace(text) ? "—" : text.Trim();
    }

    public static bool TryGetDeadline(string? deadline, string? createdAt, int confirmTimeoutSec, out DateTimeOffset value)
    {
        if (DateTimeOffset.TryParse(deadline, out value))
        {
            return true;
        }
        if (DateTimeOffset.TryParse(createdAt, out var created))
        {
            var seconds = confirmTimeoutSec > 0 ? confirmTimeoutSec : 60;
            value = created.AddSeconds(seconds);
            return true;
        }
        value = default;
        return false;
    }

    public static string FormatDeadline(string? deadline, string? createdAt, int confirmTimeoutSec)
    {
        if (!TryGetDeadline(deadline, createdAt, confirmTimeoutSec, out var value))
        {
            return "—";
        }
        return value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
    }

    public static bool DeadlinePassed(string? deadline, string? createdAt, int confirmTimeoutSec)
        => TryGetDeadline(deadline, createdAt, confirmTimeoutSec, out var value) && DateTimeOffset.Now >= value;

    public static string LocalTime(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso))
        {
            return "—";
        }
        return DateTimeOffset.TryParse(iso, out var parsed)
            ? parsed.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
            : iso;
    }

    private static string? JoinPath(string? localPath, string? remotePath)
    {
        var local = (localPath ?? string.Empty).Trim();
        var remote = (remotePath ?? string.Empty).Trim();
        if (local.Length > 0 && remote.Length > 0)
        {
            return local + " → " + remote;
        }
        return local.Length > 0 ? local : remote;
    }
}

public sealed class SshKeyChoice
{
    public SshKeyChoice(string id, string label)
    {
        Id = id;
        Label = label;
    }

    public string Id { get; }
    public string Label { get; }
    public override string ToString() => Label;
}

public sealed class SshListResult<T> where T : class
{
    [JsonPropertyName("items")]
    public List<T> Items { get; set; } = new();
}

public sealed class SshSettings
{
    [JsonPropertyName("confirmTimeoutSec")]
    public int ConfirmTimeoutSec { get; set; } = 60;

    [JsonPropertyName("commandTimeoutSec")]
    public int CommandTimeoutSec { get; set; } = 120;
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
    public string CreatedAt { get; set; } = string.Empty;

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = string.Empty;

    [JsonIgnore]
    public string PurposeText => SshText.Purpose(Purpose);

    [JsonIgnore]
    public string AlgorithmText => SshText.Algorithm(Algorithm);

    [JsonIgnore]
    public string StatusText => SshText.KeyStatus(Status);

    [JsonIgnore]
    public string PublicKeyShort => SshText.TruncatePublicKey(PublicKey);

    [JsonIgnore]
    public string CreatedAtText => SshText.LocalTime(CreatedAt);

    [JsonIgnore]
    public string StatusActionText => Status == SshText.KeyRetired ? "重新启用" : "停用";

    public string Mark => SshMark.Of(PurposeText);

    public string DetailText => AlgorithmText + " · " + StatusText;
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

    [JsonPropertyName("passwordPresence")]
    public string PasswordPresence { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("connectivity")]
    public string Connectivity { get; set; } = string.Empty;

    [JsonPropertyName("connectivityCheckedAt")]
    public string? ConnectivityCheckedAt { get; set; }

    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = string.Empty;

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = string.Empty;

    [JsonIgnore]
    public string KeyLabel { get; set; } = "未命名";

    [JsonIgnore]
    public string PasswordText => SshText.Password(PasswordPresence);

    [JsonIgnore]
    public string StatusText => SshText.HostStatus(Status);

    [JsonIgnore]
    public string ConnectivityText => SshText.Connectivity(Connectivity);

    [JsonIgnore]
    public string StatusActionText => Status == SshText.HostDisabled ? "重新启用" : "停用";

    [JsonIgnore]
    public bool CanClearPassword => PasswordPresence == SshText.PasswordSet;

    public string Mark => SshMark.Of(Alias);

    public string EndpointText => string.IsNullOrEmpty(LoginUser) ? Address + ":" + Port : LoginUser + "@" + Address + ":" + Port;

    public string MetaText => "密钥 " + KeyLabel + " · 口令" + PasswordText;

    public string StateText => StatusText + " · 连通 " + ConnectivityText;
}

public sealed class SshProbeResult
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("connectivity")]
    public string Connectivity { get; set; } = string.Empty;
}

public sealed class SshRepo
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
    public string CreatedAt { get; set; } = string.Empty;

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = string.Empty;

    [JsonIgnore]
    public string KeyLabel { get; set; } = "未命名";

    public string Mark => SshMark.Of(Platform);

    public string MetaText => "密钥 " + KeyLabel;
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
    public string CreatedAt { get; set; } = string.Empty;

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = string.Empty;

    [JsonIgnore]
    public string OpsText => SshText.Ops(Ops);

    [JsonIgnore]
    public string StatusText => SshText.GrantStatus(Status);

    [JsonIgnore]
    public string StatusActionText => Status == SshText.GrantRevoked ? "重新启用" : "撤销";

    [JsonIgnore]
    public bool CanEditOps => Status == SshText.GrantActive;

    public string Mark => SshMark.Of(HostAlias);
}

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

    [JsonPropertyName("deadline")]
    public string? Deadline { get; set; }

    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = string.Empty;

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = string.Empty;

    [JsonIgnore]
    public string OpText => SshText.OpName(Op);

    [JsonIgnore]
    public string CommandOrPathText => SshText.CommandOrPath(Op, Command, LocalPath, RemotePath);

    [JsonIgnore]
    public string DeadlineText { get; set; } = "—";

    public string Mark => SshMark.Of(HostAlias);
}

internal static class SshMark
{
    public static string Of(string? text) => string.IsNullOrEmpty(text) ? "·" : text.Substring(0, 1);
}

/// <summary>event.sshConfirm。无地址、无口令、无私钥字段。</summary>
public sealed class SshConfirmNotice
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
