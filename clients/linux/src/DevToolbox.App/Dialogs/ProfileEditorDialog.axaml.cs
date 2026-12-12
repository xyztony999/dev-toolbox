using DevToolbox.App.Views;
using DevToolbox.App.Controls;
using DevToolbox.Client.Core.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Dialogs;

/// <summary>
/// 档案编辑对话框（D4 §8）：草稿与客户端预检（id/email 规则与 Profile.Validate 同源）；
/// 保存由页面调用 git.saveProfile，服务端校验失败错误经 ShowError 回显在对话框内。
/// </summary>
public sealed partial class ProfileEditorDialog : Window
{
    private readonly GitProfile? _editing;

    /// <summary>用户点了主按钮（保存档案）后为 true；取消/关闭为 false。</summary>
    public bool Saved { get; private set; }

    public bool LockingId => _editing is not null;
    public bool NotLockingId => !LockingId;

    public string ProfileId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool GpgSign { get; set; }
    public string SigningKey { get; set; } = string.Empty;
    public string CustomKvText { get; set; } = string.Empty;
    public string InsteadOfText { get; set; } = string.Empty;
    public string AccountsText { get; set; } = string.Empty;
    public string GitdirsText { get; set; } = string.Empty;

    public ProfileEditorDialog(GitProfile? editing)
    {
        _editing = editing;
        InitializeComponent();
        Title = editing is null ? "新建档案" : "编辑档案";
        LoadDraft();
    }

    private void LoadDraft()
    {
        ProfileId = _editing?.Id ?? string.Empty;
        Name = _editing?.Name ?? string.Empty;
        Email = _editing?.Email ?? string.Empty;
        GpgSign = _editing?.GpgSign == true;
        SigningKey = _editing?.SigningKey ?? string.Empty;
        CustomKvText = _editing?.CustomKv is { Count: > 0 } kv
            ? string.Join("\n", kv.Select(kvp => $"{kvp.Key}={kvp.Value}"))
            : string.Empty;
        InsteadOfText = _editing?.InsteadOf is { Count: > 0 } insteadOf
            ? string.Join("\n", insteadOf.Select(i => $"{i.Original} → {i.Url}"))
            : string.Empty;
        AccountsText = _editing?.Accounts is { Count: > 0 } accounts
            ? string.Join("\n", accounts.Select(a => $"{a.Host}={a.Username}"))
            : string.Empty;
        GitdirsText = _editing?.Gitdirs is { Count: > 0 } dirs
            ? string.Join("\n", dirs)
            : string.Empty;

        var format = _editing?.GpgFormat;
        if (!string.IsNullOrEmpty(format))
        {
            foreach (var item in GpgFormatBox.Items.Cast<ComboBoxItem>())
            {
                if ((string?)item.Tag == format)
                {
                    GpgFormatBox.SelectedItem = item;
                    break;
                }
            }
        }
        // 草稿属性即绑定源（Avalonia 常规绑定，无需 x:Bind 的 Bindings.Update）
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        // 客户端预检（与 Profile.Validate 同源规则）：不通过不关闭，错误直显。
        var precheck = Validate();
        if (precheck is not null)
        {
            ShowError(precheck);
            return;
        }
        Saved = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Saved = false;
        Close();
    }

    private void OnGpgFormatChanged(object sender, SelectionChangedEventArgs e)
    {
        // gpgFormat 由 BuildProfile 从选中项读取
    }

    /// <summary>服务端错误回显在对话框内（抽屉遮住页面顶部错误条，沿承旧编辑器行为）。</summary>
    public void ShowError(string message)
    {
        // 经 FindControl 取通知条（不依赖 NameGenerator 对自定义控件的字段生成；
        // 实测 NameGenerator 不为自定义/未知类型元素生成 x:Name 字段）。
        if (this.FindControl<NoticeBar>("ErrorBar") is { } bar)
        {
            bar.Message = message;
            bar.IsOpen = true;
        }
    }

    /// <summary>组装 GitProfile（customKv/gitdirs 原样带回，避免保存时丢掉）。</summary>
    public GitProfile BuildProfile()
    {
        var customKv = ParsePairs(CustomKvText, '=').ToDictionary(p => p.Key, p => p.Value);
        var insteadOf = ParsePairs(InsteadOfText, '→')
            .Select(p => new GitInsteadOf { Original = p.Key, Url = p.Value })
            .ToList();
        var accounts = ParsePairs(AccountsText, '=')
            .Select(p => new GitAccount { Host = p.Key, Username = p.Value })
            .ToList();
        var gitdirs = GitdirsText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        return new GitProfile
        {
            Id = ProfileId.Trim(),
            Name = Name.Trim(),
            Email = Email.Trim(),
            GpgSign = GpgSign,
            SigningKey = string.IsNullOrWhiteSpace(SigningKey) ? null : SigningKey.Trim(),
            GpgFormat = GpgFormatBox.SelectedItem is ComboBoxItem item ? (string?)item.Tag : null,
            CustomKv = customKv.Count > 0 ? customKv : null,
            InsteadOf = insteadOf.Count > 0 ? insteadOf : null,
            Accounts = accounts.Count > 0 ? accounts : null,
            Gitdirs = gitdirs.Count > 0 ? gitdirs : null,
        };
    }

    /// <summary>保存前客户端预检（与服务端 Profile.Validate 同源规则；返回 null=通过，否则为错误文案）。</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(ProfileId))
        {
            return "档案需要一个 ID，例如 work、personal";
        }
        if (!System.Text.RegularExpressions.Regex.IsMatch(ProfileId.Trim(), "^[A-Za-z0-9][A-Za-z0-9._-]*$"))
        {
            return "ID 只能用字母、数字、点、下划线和短横线，并以字母或数字开头";
        }
        if (string.IsNullOrWhiteSpace(Name))
        {
            return "请填写提交时显示的姓名";
        }
        if (string.IsNullOrWhiteSpace(Email))
        {
            return "请填写提交时显示的邮箱";
        }
        if (!System.Text.RegularExpressions.Regex.IsMatch(Email.Trim(), "^[^\\s@]+@[^\\s@]+\\.[^\\s@]+$"))
        {
            return "这个邮箱格式看起来不对";
        }
        var halfFilledInsteadOf = InsteadOfText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(line => line.Contains('→') == false && line.Length > 0);
        var halfFilledAccounts = AccountsText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(line => line.Contains('=') == false && line.Length > 0);
        if (halfFilledInsteadOf || halfFilledAccounts)
        {
            return "URL 重写和账号选择器每一行都要填完整（用 → 或 = 分隔）；不需要的行请删除。";
        }
        return null;
    }

    private static (string Key, string Value)[] ParsePairs(string text, char separator)
        => text
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Contains(separator))
            .Select(line =>
            {
                var index = line.IndexOf(separator);
                var left = line[..index].Trim();
                var right = line[(index + 1)..].Trim();
                return (left, right);
            })
            .Where(pair => pair.left.Length > 0 || pair.right.Length > 0)
            .Select(pair => (pair.left, pair.right))
            .ToArray();
}
