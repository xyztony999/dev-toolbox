using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;

namespace DevToolbox.App.ViewModels;

/// <summary>远程访问页的展示文案。列表和确认窗不使用口令或私钥。</summary>
public static class SshText
{
    public const string TimeoutNotice = "确认超时，这次操作没有执行。";
    public const string ProbeFailedNotice = "没有连上。";

    public static string Purpose(string? code) => code switch
    {
        SshCode.PurposeHostLogin => "主机登录",
        SshCode.PurposeRepo => "仓库",
        _ => string.IsNullOrWhiteSpace(code) ? "—" : code,
    };

    public static string Algorithm(string? code) => code switch
    {
        SshCode.AlgorithmEd25519 => "Ed25519",
        SshCode.AlgorithmRsa => "RSA",
        _ => string.IsNullOrWhiteSpace(code) ? "—" : code,
    };

    public static string KeyStatus(string? code) => code switch
    {
        SshCode.KeyActive => "可用",
        SshCode.KeyRetired => "停用",
        _ => string.IsNullOrWhiteSpace(code) ? "—" : code,
    };

    public static string HostStatus(string? code) => code switch
    {
        SshCode.HostEnabled => "启用",
        SshCode.HostDisabled => "停用",
        _ => string.IsNullOrWhiteSpace(code) ? "—" : code,
    };

    public static string GrantStatus(string? code) => code switch
    {
        SshCode.GrantActive => "生效",
        SshCode.GrantRevoked => "撤销",
        _ => string.IsNullOrWhiteSpace(code) ? "—" : code,
    };

    public static string PasswordPresence(string? code)
        => code == SshCode.PasswordSet ? "已设置" : "未设置";

    public static string Connectivity(string? code) => code switch
    {
        SshCode.ConnectivityOk => "成功",
        SshCode.ConnectivityFailed => "失败",
        _ => "未知",
    };

    public static string Op(string? code) => code switch
    {
        SshCode.OpProbe => "测试连通",
        SshCode.OpExec => "执行命令",
        SshCode.OpUpload => "上传文件",
        SshCode.OpDownload => "下载文件",
        _ => string.IsNullOrWhiteSpace(code) ? "—" : code,
    };

    public static string Ops(IReadOnlyList<string>? ops)
    {
        if (ops is null || ops.Count == 0)
        {
            return "—";
        }
        var order = new[] { SshCode.OpProbe, SshCode.OpExec, SshCode.OpUpload, SshCode.OpDownload };
        var labels = order.Where(ops.Contains).Select(Op).ToList();
        foreach (var extra in ops)
        {
            if (!order.Contains(extra))
            {
                labels.Add(Op(extra));
            }
        }
        return labels.Count == 0 ? "—" : string.Join("、", labels);
    }

    /// <summary>公钥前 16 位；没有公钥时显示「未命名」。</summary>
    public static string KeyPrefix(string? publicKey)
    {
        if (string.IsNullOrWhiteSpace(publicKey))
        {
            return "未命名";
        }
        var text = publicKey.Trim();
        return text.Length <= 16 ? text : text[..16];
    }

    public static string TruncatePublic(string? publicKey)
    {
        if (string.IsNullOrWhiteSpace(publicKey))
        {
            return "—";
        }
        var text = publicKey.Replace("\r", " ").Replace("\n", " ").Trim();
        return text.Length <= 36 ? text : text[..36] + "…";
    }

    public static string Time(string? iso, bool withSeconds = false)
    {
        if (string.IsNullOrWhiteSpace(iso))
        {
            return "—";
        }
        if (DateTimeOffset.TryParse(iso, out var parsed))
        {
            var pattern = withSeconds ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd HH:mm";
            return parsed.ToLocalTime().ToString(pattern);
        }
        return iso;
    }

    public static DateTimeOffset ResolveDeadline(string? deadline, string? createdAt, int confirmTimeoutSec)
    {
        if (DateTimeOffset.TryParse(deadline, out var parsed))
        {
            return parsed;
        }
        var seconds = confirmTimeoutSec > 0 ? confirmTimeoutSec : 60;
        if (DateTimeOffset.TryParse(createdAt, out var created))
        {
            return created.AddSeconds(seconds);
        }
        return DateTimeOffset.Now.AddSeconds(seconds);
    }

    public static string DeadlineText(string? deadline, string? createdAt, int confirmTimeoutSec)
    {
        if (string.IsNullOrWhiteSpace(deadline) && string.IsNullOrWhiteSpace(createdAt))
        {
            return "—";
        }
        return Time(ResolveDeadline(deadline, createdAt, confirmTimeoutSec).ToString("O"), withSeconds: true);
    }

    /// <summary>命令或路径。不包含地址。</summary>
    public static string CommandOrPath(string? op, string? command, string? localPath, string? remotePath)
    {
        if (op == SshCode.OpExec)
        {
            return (command ?? string.Empty).Trim();
        }
        if (op == SshCode.OpUpload)
        {
            var local = (localPath ?? string.Empty).Trim();
            var remote = (remotePath ?? string.Empty).Trim();
            if (local.Length > 0 && remote.Length > 0)
            {
                return local + " → " + remote;
            }
            return local.Length > 0 ? local : remote;
        }
        if (op == SshCode.OpDownload)
        {
            return (remotePath ?? string.Empty).Trim();
        }
        return string.Empty;
    }

    /// <summary>确认窗正文：只有别名、操作、命令或路径。</summary>
    public static string ConfirmBody(string? hostAlias, string? op, string? command, string? localPath, string? remotePath)
    {
        var lines = new List<string>
        {
            "别名：" + (string.IsNullOrWhiteSpace(hostAlias) ? "—" : hostAlias.Trim()),
            "操作：" + Op(op),
        };
        var detail = CommandOrPath(op, command, localPath, remotePath);
        if (detail.Length > 0)
        {
            lines.Add((op == SshCode.OpExec ? "命令：" : "路径：") + detail);
        }
        return string.Join(Environment.NewLine, lines);
    }
}

/// <summary>ssh-access 稳定码 → 人话。只给远程页用，不改 Git 页已有的确认文案。</summary>
public static class SshErrorTexts
{
    public static string Friendly(RpcException ex)
    {
        var text = Map(ex.Code, ex.Message);
        if (ex.Partial is not null)
        {
            text += "已完成的部分还在，失败的部分需要再处理。";
        }
        return text;
    }

    private static string Map(string? code, string? message)
    {
        switch (code)
        {
            case "CONFIRMATION_REQUIRED":
                return "这次还没有确认，什么都没改。";
            case "SSH_NO_DESKTOP":
                return "没有打开的桌面，这次操作已拒绝。";
            case "SSH_EXECUTION_TIMEOUT":
                return SshText.TimeoutNotice;
            case "SSH_HOST_ALIAS_TAKEN":
                return "这个别名已经用过了，换一个。";
            case "SSH_KEY_RETIRED":
                return "这把密钥已停用。先启用，或改选另一把。";
            case "SSH_SSH_CLIENT_MISSING":
                return "本机没有可用的 SSH 客户端。";
            case "SSH_PAYLOAD_TOO_LARGE":
                return "这次下载超过 4MB，没有传回。";
            case "SSH_INVALID_REQUEST":
                return "认不出这把私钥。请选 OpenSSH 或 PEM 私钥，或把文本粘贴进来。";
            case "SSH_ACTOR_FORBIDDEN":
                return "这个客户端不能做这件事。";
            case "SSH_KEY_NOT_FOUND":
                return "找不到这把密钥。刷新后再试。";
            case "SSH_KEY_ENCRYPTED":
                return "这把私钥有口令，这里不能导入。先去掉口令，再选文件或粘贴。";
            case "SSH_KEY_PUBLIC_FILE":
                return "选到的是公钥。请改选私钥文件，通常没有 .pub。";
            case "SSH_KEY_UNSUPPORTED":
                return "这是 PuTTY 的 ppk 文件。请先转成 OpenSSH 私钥再导入。";
            case "SSH_KEY_PURPOSE_MISMATCH":
                return "密钥用途对不上。换一把再试。";
            case "SSH_HOST_NOT_FOUND":
                return "找不到这台主机。刷新后再试。";
            case "SSH_HOST_DISABLED":
                return "这台主机已停用。先启用再操作。";
            case "SSH_GRANT_NOT_FOUND":
                return "没有覆盖这台主机和这项操作的生效授权。";
            case "SSH_GRANT_REVOKED":
                return "这条授权已经撤销。先重新启用，再改范围。";
            case "SSH_OP_NOT_ALLOWED":
                return "这项操作不在授权里。";
            case "SSH_EXECUTION_NOT_FOUND":
                return "找不到这次操作。列表会在刷新后更新。";
            case "SSH_EXECUTION_DECIDED":
                return "这次操作已经有结果了，不能再确认。";
            case "SSH_SSH_FAILED":
                return "没有连上，或远程命令没有成功。";
            case "SSH_CANCELLED":
                return "这次操作已取消。";
            case "VERSION_MISMATCH":
                return "版本不配对，无法接入服务。";
            case "IPC_SERVICE_UNAVAILABLE":
                return "与服务的连接断了。点重试再连一次。";
            case "ACCESS_DENIED":
                return "没有权限连这台服务。";
            case "HELLO_REQUIRED":
                return "还没完成握手。点重试再连一次。";
            default:
                return DetailOr(message, "没有完成。看说明后重试。");
        }
    }

    /// <summary>越界等说明用服务原文；原文像私钥或口令时不展示。</summary>
    private static string DetailOr(string? message, string fallback)
    {
        var text = (message ?? string.Empty).Trim();
        if (text.Length == 0 || LooksSensitive(text))
        {
            return fallback;
        }
        var space = text.IndexOf(' ');
        if (space > 0 && text[..space].Contains('_', StringComparison.Ordinal))
        {
            var rest = text[(space + 1)..].Trim().TrimStart(':', '-', ' ');
            if (rest.Length > 0 && !LooksSensitive(rest))
            {
                return rest;
            }
            return fallback;
        }
        return text;
    }

    private static bool LooksSensitive(string text)
        => text.Contains("PRIVATE KEY", StringComparison.OrdinalIgnoreCase)
           || text.Contains("-----BEGIN", StringComparison.OrdinalIgnoreCase)
           || text.Contains("password=", StringComparison.OrdinalIgnoreCase);
}
