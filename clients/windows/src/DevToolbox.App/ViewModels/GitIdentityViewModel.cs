using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevToolbox.App.Services;
using DevToolbox.App.Views;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// Git 身份页（D4 §7-§10）：档案 / 全局默认 / 写入仓库 / 查询生效身份 / 目录规则 / 扫描与体检 / 迁移 / 远程与凭据 / 密钥。
/// 首屏 git.bootstrap 一次拉齐；全量覆盖语义沿承（applyProfile dryRun 与实跑同结构）。
/// </summary>
public sealed partial class GitIdentityViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;

    public ObservableCollection<GitProfile> Profiles { get; } = new();
    public ObservableCollection<DirectoryRule> DirectoryRules { get; } = new();
    public ObservableCollection<GitCredentialEntry> Credentials { get; } = new();

    public Microsoft.UI.Xaml.Visibility NoItemsProfiles => Profiles.Count == 0 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    [ObservableProperty]
    private string _globalId = string.Empty;

    [ObservableProperty]
    private GitDoctorBindingStore _bindings = new();

    // —— 全局默认 ——
    [ObservableProperty]
    private string _globalPick = string.Empty;

    [ObservableProperty]
    private System.Collections.Generic.List<GitConfigChange>? _globalPreview;

    // —— 目录规则 ——
    [ObservableProperty]
    private string _newRuleDir = string.Empty;

    [ObservableProperty]
    private string _newRuleProfile = string.Empty;

    // —— 查询生效身份 ——
    [ObservableProperty]
    private string _queryPath = string.Empty;

    [ObservableProperty]
    private GitEffectiveIdentity? _effective;

    partial void OnEffectiveChanged(GitEffectiveIdentity? value)
    {
        OnPropertyChanged(nameof(EffectiveKeys));
        OnPropertyChanged(nameof(EffectiveTitle));
        OnPropertyChanged(nameof(EffectiveNote));
    }

    // —— 写入仓库 ——
    [ObservableProperty]
    private string _repoApplyId = string.Empty;

    [ObservableProperty]
    private string _repoPathsText = string.Empty;

    [ObservableProperty]
    private System.Collections.Generic.List<GitApplyTargetResult>? _repoPreview;

    [ObservableProperty]
    private bool _repoApplied;

    // —— 扫描与体检 ——
    [ObservableProperty]
    private string _scanRoot = string.Empty;

    [ObservableProperty]
    private int _scanDepth = 4;

    [ObservableProperty]
    private GitScanResult? _scan;

    [ObservableProperty]
    private string _auditRepo = string.Empty;

    [ObservableProperty]
    private string _auditExpect = string.Empty;

    [ObservableProperty]
    private bool _auditStrict;

    [ObservableProperty]
    private GitAuditReport? _audit;

    partial void OnAuditChanged(GitAuditReport? value)
    {
        OnPropertyChanged(nameof(AuditRepoPath));
        OnPropertyChanged(nameof(AuditAuthors));
        OnPropertyChanged(nameof(HasAudit));
        OnPropertyChanged(nameof(WhenHasAudit));
        OnPropertyChanged(nameof(AuditMailmapSuggestion));
    }

    [ObservableProperty]
    private GitDoctorReport? _doctor;

    // —— 迁移（gitid） ——
    [ObservableProperty]
    private GitLegacyPreview? _legacy;

    [ObservableProperty]
    private GitImportRecord? _legacyRecord;

    // —— 凭据（一次性通道纪律：token 不进状态） ——
    [ObservableProperty]
    private string _credHost = "github.com";

    [ObservableProperty]
    private string _credUsername = string.Empty;

    public GitProfile? GlobalProfile => Profiles.FirstOrDefault(p => p.Id == GlobalId);

    partial void OnGlobalIdChanged(string value)
    {
        OnPropertyChanged(nameof(GlobalProfile));
        OnPropertyChanged(nameof(GlobalProfileInitial));
        OnPropertyChanged(nameof(GlobalProfileText));
        OnPropertyChanged(nameof(GlobalProfileHint));
        OnPropertyChanged(nameof(ProfileChoices));
        OnPropertyChanged(nameof(ProfilesVis));
    }

    // —— 呈现派生（x:Bind 单向） ——

    public IReadOnlyList<string> ProfileChoices => Profiles.Select(p => p.Id).ToList();

    public string GlobalProfileInitial => Ui.ProfileInitial(GlobalProfile?.Name ?? string.Empty);

    public string GlobalProfileText
    {
        get
        {
            var profile = GlobalProfile;
            return profile is null ? "全局身份不在任何档案里" : profile.Id;
        }
    }

    public string GlobalProfileHint
    {
        get
        {
            var profile = GlobalProfile;
            return profile is null
                ? "现在 git 里的全局姓名和邮箱不匹配任何档案。到「档案」点「收编当前全局身份」可以把它存成档案。"
                : $"{profile.Name} <{profile.Email}>";
        }
    }

    [ObservableProperty]
    private bool _changingGlobal;

    partial void OnGlobalPickChanged(string value)
    {
        GlobalPreview = null;
        OnPropertyChanged(nameof(HasGlobalChanges));
    }

    partial void OnGlobalPreviewChanged(System.Collections.Generic.List<GitConfigChange>? value)
        => OnPropertyChanged(nameof(HasGlobalChanges));

    public bool HasGlobalChanges => GlobalPreview is { Count: > 0 };
    public Microsoft.UI.Xaml.Visibility WhenChangingGlobal => ChangingGlobal ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility WhenHasGlobalPreview => HasGlobalPreview ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility HasTextGlobalPreviewEmptyText => string.IsNullOrWhiteSpace(GlobalPreviewEmptyText) ? Visibility.Collapsed : Visibility.Visible;
    public Microsoft.UI.Xaml.Visibility WhenHasRepoPreview => HasRepoPreview ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility NotRepoApplied => RepoApplied ? Visibility.Collapsed : Visibility.Visible;
    public Microsoft.UI.Xaml.Visibility WhenHasEffective => HasEffective ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility WhenHasScan => HasScan ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility WhenHasAudit => HasAudit ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility WhenHasDoctor => HasDoctor ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility HasTextAuditMailmapSuggestion => string.IsNullOrWhiteSpace(AuditMailmapSuggestion) ? Visibility.Collapsed : Visibility.Visible;


    partial void OnChangingGlobalChanged(bool value)
    {
        OnPropertyChanged(nameof(WhenChangingGlobal));
    }

    public bool HasRepoPreview => RepoPreview is not null;

    public bool HasEffective => Effective is not null;

    public bool HasScan => Scan is not null;

    public bool HasAudit => Audit is not null;
    public Microsoft.UI.Xaml.Visibility ProfilesVis => Profiles.Count == 0 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public string AuditMailmapSuggestion => Audit?.MailmapSuggestion ?? string.Empty;
    public string AuditRepoPath => Audit?.Repo ?? string.Empty;
    public System.Collections.Generic.IReadOnlyList<GitAuditAuthor> AuditAuthors => Audit?.Authors ?? new List<GitAuditAuthor>();
    public System.Collections.Generic.IReadOnlyList<ScanRow> ScanRows => Scan?.Rows?.Select(r => new ScanRow(r)).ToList() ?? new List<ScanRow>();
    public int ScanTotal => Scan?.Summary.Total ?? 0;
    public int ScanWithLocal => Scan?.Summary.WithLocal ?? 0;
    public int ScanWithIncludeIf => Scan?.Summary.WithIncludeIf ?? 0;
    public int ScanMissing => Scan?.Summary.Missing ?? 0;
    public int ScanManual => Scan?.Summary.Manual ?? 0;
    public int ScanMirrored => Scan?.Summary.Mirrored ?? 0;
    public System.Collections.Generic.IReadOnlyList<GitDoctorFinding> DoctorFindings => Doctor?.Findings ?? new List<GitDoctorFinding>();
    public string DoctorHookText => Doctor is null ? string.Empty : $"include 钩子{Doctor.HookLabelText}";
    public System.Collections.Generic.IReadOnlyList<GitKeyOrigin> EffectiveKeys => Effective?.Keys ?? new List<GitKeyOrigin>();
    public string LegacySourcePath => Legacy?.SourcePath ?? string.Empty;
    public string LegacyBackupDirectory => Legacy?.BackupDirectory ?? string.Empty;
    public int LegacyProfilesCount => Legacy?.Profiles.Count ?? 0;
    public int LegacyIdConflictsCount => Legacy?.IdConflicts.Count ?? 0;
    public int LegacyDuplicateEmailsCount => Legacy?.DuplicateEmails.Count ?? 0;

    /// <summary>来源标识（D4 §7.7：sourceDigest 显示；为空不显示）。</summary>
    public string LegacyDigestText => string.IsNullOrWhiteSpace(Legacy?.SourceDigest)
        ? string.Empty
        : $"来源标识 {Legacy!.SourceDigest}";

    /// <summary>将收编的档案逐行（id：name <email>；D4 §7.7 预览区列出）。</summary>
    public System.Collections.Generic.IReadOnlyList<string> LegacyProfileLines
        => Legacy?.Profiles.Select(p => $"{p.Id}：{p.Name} <{p.Email}>").ToList() ?? new List<string>();

    public bool HasLegacyDigest => !string.IsNullOrWhiteSpace(Legacy?.SourceDigest);

    public Microsoft.UI.Xaml.Visibility LegacyDigestVis => HasLegacyDigest ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility WhenHasLegacy => Legacy is null ? Visibility.Collapsed : Visibility.Visible;
    public Microsoft.UI.Xaml.Visibility LegacyValidVis => LegacyFoundValid ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility WhenHasLegacyRecord => HasLegacyRecord ? Visibility.Visible : Visibility.Collapsed;

    partial void OnScanChanged(GitScanResult? value)
    {
        OnPropertyChanged(nameof(ScanRows));
        OnPropertyChanged(nameof(ScanTotal));
        OnPropertyChanged(nameof(ScanWithLocal));
        OnPropertyChanged(nameof(ScanWithIncludeIf));
        OnPropertyChanged(nameof(ScanMissing));
        OnPropertyChanged(nameof(ScanManual));
        OnPropertyChanged(nameof(ScanMirrored));
        OnPropertyChanged(nameof(HasScan));
        OnPropertyChanged(nameof(WhenHasScan));
    }

    partial void OnDoctorChanged(GitDoctorReport? value)
    {
        OnPropertyChanged(nameof(DoctorFindings));
        OnPropertyChanged(nameof(DoctorHookText));
        OnPropertyChanged(nameof(HasDoctor));
        OnPropertyChanged(nameof(WhenHasDoctor));
    }

    partial void OnLegacyChanged(GitLegacyPreview? value)
    {
        OnPropertyChanged(nameof(LegacySourcePath));
        OnPropertyChanged(nameof(LegacyBackupDirectory));
        OnPropertyChanged(nameof(LegacyProfilesCount));
        OnPropertyChanged(nameof(LegacyIdConflictsCount));
        OnPropertyChanged(nameof(LegacyDuplicateEmailsCount));
        OnPropertyChanged(nameof(LegacyFoundValid));
        OnPropertyChanged(nameof(LegacyMissing));
        OnPropertyChanged(nameof(LegacyInvalid));
        OnPropertyChanged(nameof(HasLegacyDigest));
        OnPropertyChanged(nameof(LegacyDigestText));
        OnPropertyChanged(nameof(LegacyDigestVis));
        OnPropertyChanged(nameof(LegacyProfileLines));
        OnPropertyChanged(nameof(WhenHasLegacy));
        OnPropertyChanged(nameof(LegacyValidVis));
    }

    public bool HasDoctor => Doctor is not null;

    public bool LegacyFoundValid => Legacy is { Found: true, Valid: true };

    public bool LegacyMissing => Legacy is not null && !Legacy.Found;

    public bool LegacyInvalid => Legacy is { Found: true, Valid: false };

    public bool HasLegacyRecord => LegacyRecord is not null;

    public string LegacyRecordText
    {
        get
        {
            var record = LegacyRecord;
            return record is null
                ? string.Empty
                : $"导入记录：新建 {record.Created}，跳过 {record.Skipped}，冲突 {record.Conflicts}，备份 {record.BackupPath}";
        }
    }

    partial void OnLegacyRecordChanged(GitImportRecord? value)
    {
        OnPropertyChanged(nameof(LegacyRecordText));
        OnPropertyChanged(nameof(WhenHasLegacyRecord));
    }

    /// <summary>首屏聚合（bootstrap：profiles/marks/credentials/settings 一次拉齐）。</summary>
    public Task LoadAsync() => RunExclusiveAsync(async () =>
    {
        var boot = await _rpc.InvokeAsync<GitBootstrapResult>(Op.GitBootstrap);
        if (boot is null)
        {
            return;
        }
        ReplaceProfiles(boot.Profiles);
        GlobalId = boot.Marks.GlobalId ?? string.Empty;
        Credentials.Clear();
        foreach (var credential in boot.Credentials)
        {
            Credentials.Add(credential);
        }
        if (!string.IsNullOrEmpty(boot.Settings.ScanRoot))
        {
            ScanRoot = boot.Settings.ScanRoot;
        }
        if (boot.Settings.ScanDepth > 0)
        {
            ScanDepth = boot.Settings.ScanDepth;
        }
        await LoadBindingHealthAsync();
    });

    private void ReplaceProfiles(System.Collections.Generic.List<GitProfile> profiles)
    {
        Profiles.Clear();
        foreach (var profile in profiles)
        {
            Profiles.Add(profile);
        }
        Ui.CurrentGlobalId = GlobalId; // 档案行「全局默认」徽标依据（行重建时重新求值）
        OnPropertyChanged(nameof(ProfileChoices));
        OnPropertyChanged(nameof(ProfilesVis));
        OnPropertyChanged(nameof(GlobalProfileInitial));
        OnPropertyChanged(nameof(GlobalProfileText));
        OnPropertyChanged(nameof(GlobalProfileHint));
        RebuildRules();
    }

    /// <summary>目录规则（profiles.gitdirs + 只读体检健康标记）。</summary>
    private void RebuildRules()
    {
        DirectoryRules.Clear();
        var rules = Profiles
            .SelectMany(p => (p.Gitdirs ?? new List<string>()).Select(dir => new DirectoryRule(p.Id, dir)))
            .OrderBy(r => r.Dir, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var rule in rules)
        {
            rule.Health = Bindings.Items.FirstOrDefault(b =>
                b.ProfileId == rule.ProfileId &&
                NormalizeDir(b.Dir) == NormalizeDir(rule.Dir));
            DirectoryRules.Add(rule);
        }
        OnPropertyChanged(nameof(RulesIntro));
    }

    public string RulesIntro => DirectoryRules.Count == 0
        ? "还没有目录规则。绑定一个目录后，它下面的所有仓库（包括以后克隆的）自动用指定身份。"
        : "绑定一个目录后，它下面的所有仓库（包括以后克隆的）自动用指定身份。";

    private static string NormalizeDir(string dir) => dir.TrimEnd('\\', '/').ToLowerInvariant();

    /// <summary>只读体检（规则表健康标记补充；失败不阻塞规则表）。</summary>
    public async Task LoadBindingHealthAsync()
    {
        try
        {
            var report = await _rpc.InvokeAsync<GitDoctorReport>(Op.GitGitDoctor);
            Bindings.Items.Clear();
            if (report is not null)
            {
                foreach (var binding in report.Bindings ?? new List<GitDoctorBinding>())
                {
                    Bindings.Items.Add(binding);
                }
            }
            RebuildRules();
        }
        catch
        {
            // 健康标记是补充信息，失败不阻塞
        }
    }

    // —— 档案（ProfileEditorDialog 保存；删除；收编全局） ——

    public Task SaveProfileAsync(GitProfile profile) => RunExclusiveAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.GitSaveProfile, new { profile, confirm = true });
        await LoadProfilesAsync();
        InfoMessage = "档案已保存";
    });

    [RelayCommand]
    private Task RefreshProfilesAsync() => LoadProfilesAsync();

    private async Task LoadProfilesAsync()
    {
        var result = await _rpc.InvokeAsync<GitProfilesResult>(Op.GitListProfiles);
        if (result is not null)
        {
            ReplaceProfiles(result.Profiles);
            GlobalId = result.Marks.GlobalId ?? string.Empty;
        }
    }

    /// <summary>删除档案（confirm；绑定目录一并移除提示沿承旧文案）。</summary>
    public async Task RemoveProfileAsync(GitProfile profile)
    {
        var ruleCount = profile.Gitdirs?.Count ?? 0;
        var confirm = await DialogService.ConfirmAsync(
            $"删除档案「{profile.Id}」？",
            ruleCount > 0
                ? $"它还绑定着 {ruleCount} 个目录，删除时这些目录规则和对应的配置片段会一并移除。已经写进 git 的其它配置不会被改动。"
                : "只删除档案本身；已经写进 git 的配置不会被改动。",
            "删除");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.GitRemoveProfile, new { id = profile.Id, confirm = true });
            InfoMessage = "档案已删除";
            await LoadProfilesAsync();
            await LoadBindingHealthAsync();
        });
    }

    /// <summary>收编当前全局身份（confirm）。</summary>
    [RelayCommand]
    private Task ImportGlobalAsync() => RunExclusiveAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.GitImportGlobalIdentity, new { asId = string.Empty, confirm = true });
        InfoMessage = "已收编当前全局身份";
        await LoadProfilesAsync();
    });

    // —— 全局默认（dryRun 预览 → confirm 应用） ——

    [RelayCommand]
    private Task PreviewGlobalAsync() => RunExclusiveAsync(async () =>
    {
        var result = await _rpc.InvokeAsync<GitGlobalApplyResult>(Op.GitApplyProfile, new
        {
            id = GlobalPick,
            scope = "global",
            repos = Array.Empty<string>(),
            dryRun = true,
        });
        GlobalPreview = result?.Changes ?? new List<GitConfigChange>();
        OnPropertyChanged(nameof(HasGlobalPreview));
        OnPropertyChanged(nameof(GlobalPreviewEmptyText));
    });

    public bool HasGlobalPreview => GlobalPreview is not null;

    public string GlobalPreviewEmptyText
        => GlobalPreview is { Count: 0 } ? $"全局配置已经和「{GlobalPick}」一致，不需要更换。" : string.Empty;

    /// <summary>确认更换全局默认（confirm；全量覆盖语义——档案里没有的签名/URL 重写/账号选择器会被清除）。</summary>
    [RelayCommand]
    private async Task ConfirmGlobalAsync()
    {
        var confirm = await DialogService.ConfirmAsync(
            $"把全局默认换成「{GlobalPick}」？",
            "这会改写全局 Git 配置。按预览显示的内容写入，档案里没有的签名、URL 重写和账号选择器会被清除。",
            "确认更换");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.GitApplyProfile, new
            {
                id = GlobalPick,
                scope = "global",
                repos = Array.Empty<string>(),
                dryRun = false,
                confirm = true,
            });
            InfoMessage = $"全局默认已更换为「{GlobalPick}」";
            GlobalPreview = null;
            OnPropertyChanged(nameof(HasGlobalPreview));
            await LoadProfilesAsync();
        });
    }

    // —— 目录规则绑定 / 解绑 / 清除 ——

    private bool CanBindCore => !string.IsNullOrWhiteSpace(NewRuleDir) && !string.IsNullOrEmpty(NewRuleProfile);
    public bool CanBind => CanBindCore && !Busy;

    partial void OnNewRuleDirChanged(string value) => OnPropertyChanged(nameof(CanBind));
    partial void OnNewRuleProfileChanged(string value) => OnPropertyChanged(nameof(CanBind));

    [RelayCommand]
    private async Task BrowseRuleDirAsync()
    {
        var path = await FilePickerService.PickFolderAsync();
        if (!string.IsNullOrWhiteSpace(path))
        {
            NewRuleDir = path;
        }
    }

    [RelayCommand]
    private Task BindAsync() => RunExclusiveAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.GitBindProfile, new { id = NewRuleProfile, dir = NewRuleDir.Trim(), confirm = true });
        InfoMessage = $"已绑定「{NewRuleDir.Trim()}」，它下面的仓库将使用「{NewRuleProfile}」";
        NewRuleDir = string.Empty;
        await LoadProfilesAsync();
        await LoadBindingHealthAsync();
    });

    /// <summary>解绑（drift 非正常时警示差异文案）。</summary>
    public async Task UnbindAsync(DirectoryRule rule)
    {
        var warning = rule.WarningLabel;
        var confirm = await DialogService.ConfirmAsync(
            $"解除「{rule.Dir}」的目录规则？",
            warning == "配置被手改"
                ? "这个目录的配置片段被手动改过，解绑会把它回收。之后它下面的仓库改用全局默认；仓库里已有的本地配置不受影响。"
                : $"解绑后，这个目录下的仓库不再自动使用「{rule.ProfileId}」，会回落到全局默认。仓库里已有的本地配置不受影响。",
            "解绑");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            var result = await _rpc.InvokeAsync<GitUnbindResult>(Op.GitUnbindProfile, new
            {
                id = rule.ProfileId,
                dir = rule.Dir,
                confirm = true,
            });
            if (result?.Drift is { Drift: true } drift)
            {
                InfoMessage = $"绑定文件和记录不一致（{(drift.Keys is { Count: > 0 } keys ? string.Join("、", keys) : "内容与档案不一致")}），已回收。";
            }
            else
            {
                InfoMessage = $"已解绑「{rule.Dir}」";
            }
            await LoadProfilesAsync();
            await LoadBindingHealthAsync();
        });
    }

    /// <summary>清除身份（D4 §7.5：scope+path，破坏性动作二次确认后 confirm:true；按受管键清理）。</summary>
    public async Task ClearIdentityAsync(string scope, string path)
    {
        var where = scope == "global"
            ? "全局配置"
            : string.IsNullOrWhiteSpace(path) ? "当前目录的仓库配置" : $"「{path}」的仓库配置";
        var confirm = await DialogService.ConfirmAsync(
            $"清除{where}里的身份配置？",
            "只移除这个范围里由本产品管理的身份键（姓名、邮箱、签名等）。档案和目录规则不受影响。",
            "清除");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.GitClearIdentity, new { scope, path, confirm = true });
            InfoMessage = "已清除身份配置";
            await LoadProfilesAsync();
        });
    }

    // —— 清除身份输入（D4 §7.5 清除身份区） ——
    [ObservableProperty]
    private string _clearScope = "local";

    [ObservableProperty]
    private string _clearPath = string.Empty;

    // —— 查询生效身份（prompt=true） ——

    [RelayCommand]
    private Task LookupAsync() => RunExclusiveAsync(async () =>
    {
        Effective = await _rpc.InvokeAsync<GitEffectiveIdentity>(Op.GitEffectiveIdentity, new
        {
            path = QueryPath.Trim(),
            prompt = true,
        });
        OnPropertyChanged(nameof(EffectiveTitle));
        OnPropertyChanged(nameof(EffectiveNote));
    });

    public string EffectiveTitle
    {
        get
        {
            var result = Effective;
            if (result is null)
            {
                return string.Empty;
            }
            if (result.Resolved == "none")
            {
                return "这个位置没有配置身份";
            }
            if (result.Resolved == "manual")
            {
                return "用的是仓库里手动配置的身份，不在任何档案里";
            }
            return $"用的是「{result.ProfileId ?? result.Resolved}」";
        }
    }

    public string EffectiveNote
    {
        get
        {
            var result = Effective;
            if (result is null)
            {
                return string.Empty;
            }
            if (result.Resolved == "none")
            {
                return "在这里提交之前，需要先给它配置一个身份。";
            }
            var name = result.Keys.FirstOrDefault(k => k.Key == "user.name")?.Value;
            var email = result.Keys.FirstOrDefault(k => k.Key == "user.email")?.Value;
            var who = string.Join(" ", new[] { name, email is null ? "" : $"<{email}>" }.Where(s => !string.IsNullOrEmpty(s)));
            var originKey = result.Keys.FirstOrDefault(k => k.Key == "user.name");
            var origin = originKey?.Source switch
            {
                "local" => "仓库设置",
                "includeIf" => "目录规则",
                "global" => "全局默认",
                _ => "未设置",
            };
            if (result.Resolved == "manual")
            {
                return who;
            }
            return string.Join("，", new[] { who, origin == "未设置" ? "" : $"来自{origin}" }.Where(s => !string.IsNullOrEmpty(s)));
        }
    }

    // —— 写入仓库（多行路径 → dryRun → confirm；同入口同结构） ——

    private string[] RepoPaths => RepoPathsText
        .Split(new[] { '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct()
        .ToArray();

    public bool CanPreviewRepo => !string.IsNullOrEmpty(RepoApplyId) && RepoPaths.Length > 0 && !Busy;
    public bool CanConfirmRepo => (RepoPreview?.Count ?? 0) > 0 && !RepoApplied && RepoPreview!.TrueForAll(r => r.Status != "failed") && !Busy;

    partial void OnRepoApplyIdChanged(string value) => OnPropertyChanged(nameof(CanPreviewRepo));
    partial void OnRepoPathsTextChanged(string value) => OnPropertyChanged(nameof(CanPreviewRepo));
    partial void OnRepoPreviewChanged(System.Collections.Generic.List<GitApplyTargetResult>? value)
    {
        OnPropertyChanged(nameof(CanConfirmRepo));
    }
    partial void OnRepoAppliedChanged(bool value) => OnPropertyChanged(nameof(CanConfirmRepo));

    [RelayCommand]
    private async Task BrowseRepoPathAsync()
    {
        var path = await FilePickerService.PickFolderAsync();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }
        var paths = RepoPaths.ToList();
        if (!paths.Contains(path))
        {
            paths.Add(path);
        }
        RepoPathsText = string.Join("\n", paths);
        RepoPreview = null;
    }

    [RelayCommand]
    private Task PreviewRepoAsync() => RunExclusiveAsync(async () =>
    {
        RepoApplied = false;
        RepoPreview = await _rpc.InvokeAsync<List<GitApplyTargetResult>>(Op.GitApplyProfile, new
        {
            id = RepoApplyId,
            scope = "local",
            repos = RepoPaths,
            dryRun = true,
        });
        OnPropertyChanged(nameof(CanConfirmRepo));
    });

    /// <summary>确认应用（confirm:true；预检 failed 的仓库不允许执行）。</summary>
    [RelayCommand]
    private async Task ConfirmRepoAsync()
    {
        var confirm = await DialogService.ConfirmAsync(
            $"把「{RepoApplyId}」写进这 {RepoPreview?.Count ?? 0} 个仓库的设置？",
            "按预览显示的内容写入每个仓库自己的配置，会覆盖它们已有的身份配置。全局默认和目录规则不变。",
            "确认应用");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            var results = await _rpc.InvokeAsync<List<GitApplyTargetResult>>(Op.GitApplyProfile, new
            {
                id = RepoApplyId,
                scope = "local",
                repos = RepoPaths,
                dryRun = false,
                confirm = true,
            });
            RepoPreview = results;
            RepoApplied = true;
            OnPropertyChanged(nameof(CanConfirmRepo));
            int failed = results?.Count(r => r.Status == "failed") ?? 0;
            InfoMessage = failed > 0
                ? $"已应用 {(results?.Count ?? 0) - failed} 个仓库，{failed} 个未能应用"
                : $"已应用到 {results?.Count ?? 0} 个仓库";
            await LoadProfilesAsync();
        });
    }

    [RelayCommand]
    private void ResetRepo()
    {
        RepoPreview = null;
        RepoApplied = false;
        OnPropertyChanged(nameof(CanConfirmRepo));
    }

    // —— 扫描与体检 ——

    [RelayCommand]
    private Task ScanAsync() => RunExclusiveAsync(ScanCoreAsync);

    /// <summary>扫描核心（互斥区外可复用：收编导入后刷新沿用，避免 G-2 型嵌套互斥短路）。</summary>
    private async Task ScanCoreAsync()
    {
        Scan = await _rpc.InvokeAsync<GitScanResult>(Op.GitScanRepos, new { root = ScanRoot, depth = ScanDepth });
    }

    /// <summary>
    /// 收编所选（D4 §7.6 两步流：git.importScanFindings 先 dryRun 预览 → ContentDialog 确认 → confirm 导入）。
    /// 预览与实跑同入口同结构；同名同邮箱的现有档案由服务端跳过，不回错误。
    /// </summary>
    public async Task AdoptSelectedAsync(IReadOnlyList<ScanRow> rows)
    {
        var paths = rows.Select(r => r.Path).ToList();
        if (paths.Count == 0)
        {
            return;
        }
        var root = Scan?.Root ?? string.Empty;
        List<GitProfile>? preview = null;
        await RunExclusiveAsync(async () =>
        {
            preview = await _rpc.InvokeAsync<List<GitProfile>>(Op.GitImportScanFindings, new
            {
                root,
                depth = ScanDepth,
                paths,
                dryRun = true,
            });
        });
        if (preview is null)
        {
            return; // 预览失败文案已在 ErrorText
        }
        if (preview.Count == 0)
        {
            InfoMessage = "所选仓库没有新的身份可收编：这些仓库的身份已经和现有档案一致，或还没配置身份。";
            return;
        }
        var detail = "将为以下手配身份建档：\n" + string.Join("\n", preview.Select(p => $"· {p.Name} <{p.Email}>")) +
            "\n\n收编后这些仓库仍保留自己的本地配置。";
        var confirm = await DialogService.ConfirmAsync(
            $"把所选 {paths.Count} 处手配身份收编为档案？",
            detail,
            "收编");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            var created = await _rpc.InvokeAsync<List<GitProfile>>(Op.GitImportScanFindings, new
            {
                root,
                depth = ScanDepth,
                paths,
                dryRun = false,
                confirm = true,
            });
            var createdCount = created?.Count ?? 0;
            InfoMessage = createdCount == paths.Count
                ? $"已收编 {createdCount} 个手配身份为档案"
                : $"已收编 {createdCount} 个手配身份为档案，其余没有新的身份可收编";
            await LoadProfilesAsync();
            await ScanCoreAsync();
        });
    }

    /// <summary>扫描根保存（git.saveScanRoot confirm，D4 §7.6）：持久化到档案 store，重启后 bootstrap 继续带回。</summary>
    [RelayCommand]
    private Task SaveScanRootAsync() => RunExclusiveAsync(async () =>
    {
        var saved = await _rpc.InvokeAsync<GitBootstrapSettings>(Op.GitSaveScanRoot, new
        {
            root = ScanRoot,
            depth = ScanDepth,
            confirm = true,
        });
        if (saved is not null)
        {
            ScanRoot = saved.ScanRoot;
            ScanDepth = saved.ScanDepth;
        }
        InfoMessage = "扫描根已保存，下次打开继续按这个范围扫描";
    });

    [RelayCommand]
    private Task AuditAsync() => RunExclusiveAsync(async () =>
    {
        Audit = await _rpc.InvokeAsync<GitAuditReport>(Op.GitAuditRepo, new
        {
            repo = string.IsNullOrWhiteSpace(AuditRepo) ? "." : AuditRepo,
            expectedProfileId = AuditExpect ?? string.Empty,
            strict = AuditStrict,
        });
    });

    [RelayCommand]
    private Task DoctorAsync() => RunExclusiveAsync(async () =>
    {
        Doctor = await _rpc.InvokeAsync<GitDoctorReport>(Op.GitGitDoctor);
    });

    [RelayCommand]
    private async Task BrowseScanRootAsync()
    {
        var path = await FilePickerService.PickFolderAsync();
        if (!string.IsNullOrWhiteSpace(path))
        {
            ScanRoot = path;
        }
    }

    [RelayCommand]
    private async Task BrowseAuditRepoAsync()
    {
        var path = await FilePickerService.PickFolderAsync();
        if (!string.IsNullOrWhiteSpace(path))
        {
            AuditRepo = path;
        }
    }

    // —— 迁移（gitid 档案；两步确认+备份） ——

    [RelayCommand]
    private Task PreviewLegacyAsync() => RunExclusiveAsync(async () =>
    {
        Legacy = await _rpc.InvokeAsync<GitLegacyPreview>(Op.GitLegacyPreview);
    });

    /// <summary>
    /// 确认导入（D4 §7.7 两步确认；备份为必须步骤——服务端继承门禁
    /// legacy.go:156-158 对 !confirmBackup 必拒且备份无条件执行，恒发 confirmBackup=true，
    /// 实现裁定见 D4 §7.7 偏差备案）。
    /// </summary>
    [RelayCommand]
    private async Task ImportLegacyAsync()
    {
        var snapshot = Legacy;
        if (snapshot?.SourceDigest is null)
        {
            return;
        }
        var detail = $"会先把旧档案备份到本机 {snapshot.BackupDirectory ?? "默认备份目录"}，再导入。" +
            "备份是必须步骤，无法跳过。旧配置保持只读，不会被改动。";
        var confirm = await DialogService.ConfirmAsync(
            "备份并导入 gitid 档案？",
            detail,
            "确认导入");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            LegacyRecord = await _rpc.InvokeAsync<GitImportRecord>(Op.GitLegacyImport, new
            {
                sourceDigest = snapshot.SourceDigest,
                profileIds = Array.Empty<string>(),
                confirmBackup = true,
                confirmImport = true,
            });
            InfoMessage = string.IsNullOrWhiteSpace(LegacyRecord?.BackupPath)
                ? "gitid 档案导入完成"
                : $"gitid 档案导入完成，备份在 {LegacyRecord!.BackupPath}";
            await LoadProfilesAsync();
        });
    }

    // —— 凭据 / 镜像（一次性通道；host/username 列表无密文） ——

    [RelayCommand]
    private Task RefreshCredentialsAsync() => RunExclusiveAsync(async () =>
    {
        var list = await _rpc.InvokeAsync<List<GitCredentialEntry>>(Op.GitCredentialList, new { host = string.Empty }) ?? new List<GitCredentialEntry>();
        Credentials.Clear();
        foreach (var entry in list)
        {
            Credentials.Add(entry);
        }
    });

    [RelayCommand]
    private Task CredentialLoginAsync(string host) => RunExclusiveAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.GitCredentialLogin, new { host, username = string.Empty });
        InfoMessage = $"helper 登录完成：{host}";
        await RefreshCredentialsAsync();
    });

    public async Task CredentialRemoveAsync(GitCredentialEntry entry)
    {
        var confirm = await DialogService.ConfirmAsync(
            $"擦除 {entry.Host} 的凭据？",
            "将请求系统 helper 擦除这条凭据记录。",
            "擦除");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.GitCredentialRemove, new
            {
                host = entry.Host,
                username = entry.Username,
                confirm = true,
            });
            InfoMessage = "凭据已请求 helper 擦除";
            await RefreshCredentialsAsync();
        });
    }

    // —— 镜像（RemoteManager 内嵌区也有入口） ——

    [ObservableProperty]
    private string _mirrorRepo = ".";

    [ObservableProperty]
    private string _mirrorRemote = "origin";

    [ObservableProperty]
    private string _mirrorUrl = string.Empty;

    [RelayCommand]
    private Task MirrorSetAsync() => RunExclusiveAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.GitMirrorSet, new
        {
            repo = MirrorRepo,
            remote = MirrorRemote,
            mirrorUrl = MirrorUrl,
            confirm = true,
        });
        InfoMessage = "镜像推送已配置";
    });

    [RelayCommand]
    private Task MirrorUnsetAsync() => RunExclusiveAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.GitMirrorUnset, new
        {
            repo = MirrorRepo,
            remote = MirrorRemote,
            confirm = true,
        });
        InfoMessage = "镜像推送已取消";
    });

    [ObservableProperty]
    private string _infoMessage = string.Empty;

    public bool HasInfoMessage => !string.IsNullOrWhiteSpace(InfoMessage);
}

/// <summary>目录规则行（profileId+dir+只读健康标记）。</summary>
public sealed partial class DirectoryRule : ObservableObject
{
    public string ProfileId { get; }
    public string Dir { get; }

    public GitDoctorBinding? Health
    {
        get => _health;
        set
        {
            _health = value;
            OnPropertyChanged(nameof(WarningLabel));
            OnPropertyChanged(nameof(WarningDetail));
            OnPropertyChanged(nameof(HasWarning));
        }
    }

    private GitDoctorBinding? _health;

    public DirectoryRule(string profileId, string dir)
    {
        ProfileId = profileId;
        Dir = dir;
    }

    public bool HasWarning => WarningLabel.Length > 0;

    public Microsoft.UI.Xaml.Visibility WarningVis => HasWarning ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public string WarningLabel
    {
        get
        {
            var health = Health;
            if (health is null)
            {
                return string.Empty;
            }
            if (!health.DirExists)
            {
                return "目录不存在";
            }
            if (health.Drift?.Drift == true)
            {
                return "配置被手改";
            }
            if (!health.SnippetOk)
            {
                return "配置片段缺失";
            }
            return string.Empty;
        }
    }

    public string WarningDetail
    {
        get
        {
            var health = Health;
            if (health is null)
            {
                return string.Empty;
            }
            if (!health.DirExists)
            {
                return "这个目录现在不在磁盘上。规则会保留，目录重新出现后继续生效。";
            }
            if (health.Drift?.Drift == true)
            {
                var keys = health.Drift.Keys is { Count: > 0 } k ? string.Join("、", k) : "内容与档案不一致";
                return $"这个目录的身份配置片段被手动改过（{keys}），实际生效的可能不是「{ProfileId}」。";
            }
            if (!health.SnippetOk)
            {
                return "全局配置里指向这个目录的片段丢了，规则目前不生效。可以解绑后重新绑定。";
            }
            return string.Empty;
        }
    }
}

/// <summary>绑定健康集合（触发规则表重算）。</summary>
public sealed class GitDoctorBindingStore : ObservableObject
{
    public System.Collections.ObjectModel.ObservableCollection<GitDoctorBinding> Items { get; } = new();
}

/// <summary>扫描行（D4 §7.6；沿承 RemoteRow/DirectoryRule：Vis 派生在 VM 层，规避 XamlCompiler codegen 缺陷）。</summary>
public sealed partial class ScanRow : ObservableObject
{
    public GitScanRow Model { get; }

    public ScanRow(GitScanRow model) => Model = model;

    public string Path => Model.Path;
    public string Relative => string.IsNullOrWhiteSpace(Model.Relative) ? Model.Path : Model.Relative;

    /// <summary>状态中文标签（ok=一致 / missing=缺失身份 / manual=手配身份，沿承旧视图）。</summary>
    public string StatusText => Model.Status switch
    {
        "ok" => "一致",
        "missing" => "缺失身份",
        "manual" => "手配身份",
        _ => Model.Status,
    };

    public string ExtraText => Model.ExtraText;
}
