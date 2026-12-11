using Microsoft.UI.Xaml;

namespace DevToolbox.App.Views;

/// <summary>x:Bind 静态转换函数（bool → Visibility 等）。</summary>
public static class Ui
{
    public static Visibility When(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static bool NotB(bool value) => !value;

    public static bool HasTextB(string? value) => !string.IsNullOrWhiteSpace(value);

    public static Visibility Not(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility HasText(string value) =>
        string.IsNullOrWhiteSpace(value) ? Visibility.Collapsed : Visibility.Visible;

    public static bool Running(bool value) => value;

    public static string Fallback(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "继承父环境" : value;

    public static string OrNothing(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "（无）" : value;

    public static string Bytes(long? value)
        => value is null or <= 0 ? string.Empty : $"{value.Value / 1048576.0:0.0} MB";

    public static string Percent(long? received, long? total)
        => received is null or <= 0 || total is null or <= 0 ? "0" : Math.Min(100, received.Value * 100 / total.Value).ToString("0");

    /// <summary>ChangeTable 当前值列（unset/空 → 「未设置」）。</summary>
    public static string ChangeFrom(string? from, string? action)
    {
        var text = (from ?? string.Empty).Trim();
        return string.IsNullOrEmpty(text) ? "未设置" : text;
    }

    /// <summary>ChangeTable 应用后列（unset → 「清除」；空 → 「空」）。</summary>
    public static string ChangeTo(string? to, string? action)
    {
        if (string.Equals(action, "unset", StringComparison.OrdinalIgnoreCase))
        {
            return "清除";
        }
        var text = (to ?? string.Empty).Trim();
        return string.IsNullOrEmpty(text) ? "空" : text;
    }

    /// <summary>时间显示（ISO → 本地化短格式；解析失败原样返回）。</summary>
    public static string LocalTime(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso))
        {
            return "—";
        }
        if (DateTimeOffset.TryParse(iso, out var parsed))
        {
            return parsed.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        }
        return iso;
    }

    // ---- 列表/徽标文本与颜色（ProjectsPage 等使用） ----

    public static string ModuleSummary(IReadOnlyList<DevToolbox.Client.Core.Models.Module> modules)
        => $"{modules.Count} 个模块";

    public static string RepoIdentity(string? userName, string? userEmail)
        => string.IsNullOrWhiteSpace(userName) ? string.Empty : $" · {userName}<{userEmail}>（项目级）";

    public static string ConstraintOrUndeclared(string? rawConstraint)
        => string.IsNullOrWhiteSpace(rawConstraint) ? "未声明" : rawConstraint;

    public static string RequirementStatus(string status) => status switch
    {
        "resolved" => "已声明",
        "unknown" => "未声明",
        "conflict" => "冲突",
        "unsupported" => "不支持",
        _ => status,
    };

    public static Windows.UI.Color StatusColor(string status) => status switch
    {
        "complete" => Windows.UI.Color.FromArgb(255, 0x5F, 0xA0, 0x4E),
        "partial" => Windows.UI.Color.FromArgb(255, 0xE6, 0xA2, 0x3C),
        _ => Windows.UI.Color.FromArgb(255, 0x8A, 0x8A, 0x8A),
    };

    public static Microsoft.UI.Xaml.Media.SolidColorBrush StatusBrush(string status)
        => new(StatusColor(status));

    // ---- RuntimeInstallPage 辅助 ----

    public static bool Indeterminate(bool hasDeterminiteProgress) => !hasDeterminiteProgress;

    public static string PlanTitle(DevToolbox.Client.Core.Models.InstallPlan? plan)
        => plan is null ? string.Empty : $"{plan.Tool} {plan.ResolvedVersion}";

    public static string TaskTitle(DevToolbox.Client.Core.Models.InstallTask? task)
        => task is null ? string.Empty : $"安装任务 {task.TaskId}";

    public static string PackageChecksumInfo(string algorithm, long? estimatedBytes)
    {
        var size = estimatedBytes is > 0 ? $" · 约 {estimatedBytes.Value / 1048576.0:0.0} MB" : string.Empty;
        return $"{algorithm} 校验{size}";
    }

    public static string PackageState(string state) => state switch
    {
        "done" => "完成",
        "reused" => "已存在，复用",
        "failed" => "失败",
        _ => "等待",
    };

    public static Windows.UI.Color PackageStateColor(string state) => state switch
    {
        "done" => Windows.UI.Color.FromArgb(255, 0x5F, 0xA0, 0x4E),
        "reused" => Windows.UI.Color.FromArgb(255, 0x2B, 0x6C, 0xB0),
        "failed" => Windows.UI.Color.FromArgb(255, 0xC4, 0x2B, 0x1C),
        _ => Windows.UI.Color.FromArgb(255, 0x8A, 0x8A, 0x8A),
    };

    public static Microsoft.UI.Xaml.Media.SolidColorBrush PackageStateBrush(string state)
        => new(PackageStateColor(state));

    // ---- SessionManagerPage / RuntimeSettingsPage 辅助 ----

    public static string SessionToolStatus(string status, string? reason)
        => status == "injected" ? "注入" : (string.IsNullOrWhiteSpace(reason) ? "未注入" : reason);

    public static string VersionOrUnknown(string? version, string? label)
        => string.IsNullOrWhiteSpace(version) ? (string.IsNullOrWhiteSpace(label) ? "版本未知" : label) : version;

    public static string SourceLabel(string source) => source == "downloaded" ? "已下载" : "已登记";

    public static string RemoveLabel(string source) => source == "downloaded" ? "卸载" : "注销";

    public static bool CanSetDefault(bool isDefault, bool available) => !isDefault && available;

    public static bool NoItems(System.Collections.ICollection collection) => collection.Count == 0;

    public static bool HasItems(System.Collections.ICollection collection) => collection.Count > 0;

    public static bool HasAny(int count) => count > 0;

    public static string ValueOrUnset(string value) => string.IsNullOrWhiteSpace(value) ? "未设置" : value;

    public static bool HasValue(string value) => !string.IsNullOrWhiteSpace(value);

    public static string AvailabilityText(bool available) => available ? "路径可用" : "路径不可用";

    public static string Digest12(string digest) => digest.Length <= 12 ? digest : digest[..12];

    public static IReadOnlyList<string> ToolNames() => new[]
    {
        "node", "java", "maven", "gradle", "androidsdk", "golang", "python", "rust",
    };

    // ---- SettingsPage 辅助 ----

    public static string BindingLabel(string binding) => binding == "shared" ? "共享" : "本机";

    public static string OptionalNote(string? label) => string.IsNullOrWhiteSpace(label) ? string.Empty : $" · {label}";

    public static string ToolAvailableText(bool available) => available ? "可用" : "未探测到";

    public static Windows.UI.Color ToolAvailableColor(bool available)
        => available ? Windows.UI.Color.FromArgb(255, 0x5F, 0xA0, 0x4E) : Windows.UI.Color.FromArgb(255, 0x8A, 0x8A, 0x8A);

    public static Microsoft.UI.Xaml.Media.SolidColorBrush ToolAvailableBrush(bool available)
        => new(ToolAvailableColor(available));

    public static string ToolVersion(string? version, bool available)
        => available ? (string.IsNullOrWhiteSpace(version) ? "unknown" : version) : "unknown";

    public static string ToolConfigText(bool configurable, string? note)
        => configurable ? "可写入工具原生配置" : (string.IsNullOrWhiteSpace(note) ? "只读" : note);

    // ---- 可见性直出（x:Bind 不支持嵌套函数调用，单函数返回 Visibility） ----

    public static Microsoft.UI.Xaml.Visibility GlobalDefaultVis(string id)
        => IsGlobalDefault(id) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public static Microsoft.UI.Xaml.Visibility NoErrorVis(string? error)
        => string.IsNullOrWhiteSpace(error) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public static Microsoft.UI.Xaml.Visibility ManualRowVis(string status)
        => status == "manual" ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    // ---- RemoteManager 辅助 ----

    public static string RemoteDialogTitle(DevToolbox.App.ViewModels.RemoteDialogMode mode, string from) => mode switch
    {
        DevToolbox.App.ViewModels.RemoteDialogMode.Add => "新增 Remote",
        DevToolbox.App.ViewModels.RemoteDialogMode.SetUrl => $"修改「{from}」的 fetch 地址",
        DevToolbox.App.ViewModels.RemoteDialogMode.Rename => $"重命名「{from}」",
        DevToolbox.App.ViewModels.RemoteDialogMode.Mirror => $"为「{from}」设置镜像推送",
        _ => string.Empty,
    };

    public static string RemoteDialogAction(DevToolbox.App.ViewModels.RemoteDialogMode mode) => mode switch
    {
        DevToolbox.App.ViewModels.RemoteDialogMode.Add => "新增",
        DevToolbox.App.ViewModels.RemoteDialogMode.SetUrl => "保存",
        DevToolbox.App.ViewModels.RemoteDialogMode.Rename => "保存",
        DevToolbox.App.ViewModels.RemoteDialogMode.Mirror => "开启镜像",
        _ => "确定",
    };

    public static Microsoft.UI.Xaml.Visibility DialogFieldVis(DevToolbox.App.ViewModels.RemoteDialogMode mode, int field)
        => DialogField(mode, field) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public static Microsoft.UI.Xaml.Visibility DialogCardVis(DevToolbox.App.ViewModels.RemoteDialogMode mode)
        => mode == DevToolbox.App.ViewModels.RemoteDialogMode.None ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    public static bool DialogField(DevToolbox.App.ViewModels.RemoteDialogMode mode, int field) => mode switch
    {
        DevToolbox.App.ViewModels.RemoteDialogMode.Add => field == 1 || field == 2,   // Add: 名字 + 地址
        DevToolbox.App.ViewModels.RemoteDialogMode.SetUrl => field == 2,              // SetUrl: 地址
        DevToolbox.App.ViewModels.RemoteDialogMode.Rename => field == 3,              // Rename: 新名字
        DevToolbox.App.ViewModels.RemoteDialogMode.Mirror => field == 2,              // Mirror: 镜像地址
        _ => false,
    };

    // ---- GitIdentityPage 辅助 ----

    public static string ProfileInitial(string name)
        => string.IsNullOrWhiteSpace(name) ? "?" : name.Trim()[..1].ToUpperInvariant();

    /// <summary>当前全局默认档案 ID（GitIdentityViewModel 在 GlobalId 变化时写入；档案行徽标用）。</summary>
    public static string CurrentGlobalId { get; set; } = string.Empty;

    public static bool IsGlobalDefault(string id) => !string.IsNullOrEmpty(id) && id == CurrentGlobalId;

    public static string ProfileMeta(string? signingKey, bool? gpgSign, List<DevToolbox.Client.Core.Models.GitInsteadOf>? insteadOf, List<DevToolbox.Client.Core.Models.GitAccount>? accounts)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(signingKey))
        {
            parts.Add(gpgSign == true ? "提交签名" : "签名密钥（未启用）");
        }
        if (insteadOf is { Count: > 0 })
        {
            parts.Add($"URL 重写 {insteadOf.Count} 条");
        }
        if (accounts is { Count: > 0 })
        {
            parts.Add($"账号 {string.Join("、", accounts.Select(a => a.Host))}");
        }
        return string.Join(" · ", parts);
    }

    public static string ProfileScope(string id, List<string>? gitdirs)
    {
        var scopes = new List<string>();
        if (!string.IsNullOrEmpty(id))
        {
            // gitdirs 由 DataTemplate 提供；全局默认标记在页签内呈现
        }
        if (gitdirs is { Count: > 0 })
        {
            foreach (var dir in gitdirs)
            {
                scopes.Add($"{dir} 及其子目录");
            }
        }
        return scopes.Count == 0 ? "还没用在任何地方。可以设为全局默认，或绑定一个目录。" : string.Join("；", scopes);
    }

    public static string ApplyStatusLabel(string status) => status switch
    {
        "skipped" => "可以应用",
        "failed" => "无法应用",
        "success" => "已应用",
        _ => status,
    };

    public static Windows.UI.Color ApplyStatusColor(string status) => status switch
    {
        "failed" => Windows.UI.Color.FromArgb(255, 0xC4, 0x2B, 0x1C),
        "success" => Windows.UI.Color.FromArgb(255, 0x5F, 0xA0, 0x4E),
        _ => Windows.UI.Color.FromArgb(255, 0x8A, 0x8A, 0x8A),
    };

    public static Microsoft.UI.Xaml.Media.SolidColorBrush ApplyStatusBrush(string status)
        => new(ApplyStatusColor(status));

    public static string RepoResetLabel(bool applied) => applied ? "关闭" : "取消";

    public static string KeyOriginLabel(string source) => source switch
    {
        "local" => "仓库设置",
        "includeIf" => "目录规则",
        "global" => "全局默认",
        _ => "—",
    };

    public static string ScanRowStatus(string status) => status switch
    {
        "ok" => "一致",
        "missing" => "缺失身份",
        "manual" => "手配身份",
        _ => status,
    };

    public static Windows.UI.Color ScanStatusColor(string status) => status switch
    {
        "ok" => Windows.UI.Color.FromArgb(255, 0x5F, 0xA0, 0x4E),
        "missing" => Windows.UI.Color.FromArgb(255, 0xC4, 0x2B, 0x1C),
        _ => Windows.UI.Color.FromArgb(255, 0xE6, 0xA2, 0x3C),
    };

    public static Microsoft.UI.Xaml.Media.SolidColorBrush ScanStatusBrush(string status)
        => new(ScanStatusColor(status));

    public static bool IsManual(string status) => status == "manual";

    public static string ScanRowExtra(string? identityId, IReadOnlyList<DevToolbox.Client.Core.Models.GitRemoteInfo> remotes)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(identityId))
        {
            parts.Add(identityId);
        }
        if (remotes.Any(r => r.Mirror))
        {
            parts.Add("镜像推送");
        }
        return parts.Count == 0 ? string.Empty : "，" + string.Join("，", parts);
    }

    public static string StrictLabel(bool? strictPassed)
        => strictPassed == null ? string.Empty : strictPassed == true ? "（strict 通过）" : "（strict 未通过）";

    public static string PollutedLabel(bool? polluted)
        => polluted == null ? string.Empty : polluted == true ? "，污染" : "，一致";

    public static string HookLabel(bool hookPresent) => hookPresent ? "就位" : "缺失";

    public static Windows.UI.Color FindingColor(string level) => level switch
    {
        "error" => Windows.UI.Color.FromArgb(255, 0xC4, 0x2B, 0x1C),
        "warn" => Windows.UI.Color.FromArgb(255, 0xE6, 0xA2, 0x3C),
        _ => Windows.UI.Color.FromArgb(255, 0x2B, 0x6C, 0xB0),
    };

    public static Microsoft.UI.Xaml.Media.SolidColorBrush FindingBrush(string level)
        => new(FindingColor(level));

    // 设置页辅助：强调色预览与工具可用性（x:Bind 函数绑定用）
    public static Microsoft.UI.Xaml.Media.SolidColorBrush AccentBrush(string hex)
    {
        var normalized = hex?.Trim().TrimStart('#');
        if (normalized is { Length: 6 })
        {
            try
            {
                return new(Windows.UI.Color.FromArgb(
                    255,
                    System.Convert.ToByte(normalized[..2], 16),
                    System.Convert.ToByte(normalized.Substring(2, 2), 16),
                    System.Convert.ToByte(normalized.Substring(4, 2), 16)));
            }
            catch (System.FormatException)
            {
            }
        }
        return new(Windows.UI.Color.FromArgb(255, 0x3d, 0x8f, 0x7c));
    }
}
