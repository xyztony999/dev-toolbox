using Microsoft.UI.Xaml;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevToolbox.App.Services;
using DevToolbox.App.Views;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 运行时页（D4 §5）：每工具 Expander（实例管理/环境配置/全局默认）+ 发现与登记 + DevSwitch 迁移区块。
/// </summary>
public sealed partial class RuntimeSettingsViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;

    /// <summary>工具行复用同一通道（ToolRow.LoadConfigAsync 等使用）。</summary>
    public DevToolboxRpcClient Rpc => _rpc;

    public static IReadOnlyList<string> KnownTools { get; } = new[]
    {
        "node", "java", "maven", "gradle", "androidsdk", "golang", "python", "rust",
    };

    public ObservableCollection<ToolRow> Tools { get; } = new();
    public ObservableCollection<CandidateRow> Candidates { get; } = new();

    public Microsoft.UI.Xaml.Visibility WhenLegacyMissing => LegacyMissing ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility WhenLegacyFound => LegacyFound ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility WhenHasLegacyPreview => HasLegacyPreview ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility WhenHasLegacyImportRecords => HasLegacyImportRecords ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility NoItemsCandidates => Candidates.Count == 0 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    [ObservableProperty]
    private UserState? _state;

    [ObservableProperty]
    private LegacyInspection? _legacyInspection;

    [ObservableProperty]
    private LegacyPreview? _legacyPreview;

    [ObservableProperty]
    private string _legacyImportResultText = string.Empty;

    [ObservableProperty]
    private string _discoveryRoot = string.Empty;

    [ObservableProperty]
    private string _inspectTool = "node";

    [ObservableProperty]
    private string _discoveryStatusText = string.Empty;

    [ObservableProperty]
    private int _selectedCandidateCount;

    /// <summary>候选勾选行（checkbox 组）。</summary>
    public ObservableCollection<CandidateRow> SelectedCandidates { get; } = new();

    public RuntimeSettingsViewModel()
    {
        foreach (var tool in KnownTools)
        {
            Tools.Add(new ToolRow(tool, this));
        }
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync();

    // DevSwitch 迁移区块派生（x:Bind）
    public bool LegacyFound => LegacyInspection is { Found: true };
    public bool LegacyValid => LegacyInspection?.Valid == true;
    public bool LegacyMissing => LegacyInspection is not null && !LegacyInspection.Found;
    public bool LegacyInvalid => LegacyInspection is { Found: true, Valid: false };
    public bool HasLegacyPreview => LegacyPreview is not null;
    public string LegacySourcePath => LegacyInspection?.SourcePath ?? string.Empty;
    public int LegacyInstallationsCount => LegacyPreview?.Installations.Count ?? 0;
    public int LegacyUnresolvedCount => LegacyPreview?.Unresolved.Count ?? 0;
    public int LegacyDuplicateCount => LegacyPreview?.DuplicateCount ?? 0;
    public int LegacyUnsupportedCount => LegacyPreview?.Unsupported.Count ?? 0;
    public System.Collections.Generic.IReadOnlyList<Installation> LegacyInstallations => LegacyPreview?.Installations ?? new List<Installation>();

    public bool HasLegacyImportResult => !string.IsNullOrWhiteSpace(LegacyImportResultText);

    partial void OnSelectedCandidateCountChanged(int value) => OnPropertyChanged(nameof(CandidatesVis));

    public bool HasScanStatus => !string.IsNullOrWhiteSpace(ScanStatusLabel);
    public Microsoft.UI.Xaml.Visibility CandidatesVis => Candidates.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility HasLegacyPreviewVis => HasLegacyPreview ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility HasLegacyImportRecordsVis => HasLegacyImportRecords ? Visibility.Visible : Visibility.Collapsed;

    public string LegacyBackupText => $"导入前备份目录：{LegacyPreview?.BackupDirectory ?? string.Empty}";
    public IReadOnlyList<LegacyImportRecord> LegacyImportRecords => State?.LegacyImports ?? new List<LegacyImportRecord>();
    public bool HasLegacyImportRecords => LegacyImportRecords.Count > 0;

    partial void OnLegacyInspectionChanged(LegacyInspection? value)
    {
        OnPropertyChanged(nameof(LegacyFound));
        OnPropertyChanged(nameof(LegacyValid));
        OnPropertyChanged(nameof(LegacyInvalid));
        OnPropertyChanged(nameof(LegacyMissing));
        OnPropertyChanged(nameof(LegacySourcePath));
        OnPropertyChanged(nameof(LegacySourceTag));
    }

    partial void OnLegacyPreviewChanged(LegacyPreview? value)
    {
        OnPropertyChanged(nameof(HasLegacyPreview));
        OnPropertyChanged(nameof(HasLegacyPreviewVis));
        OnPropertyChanged(nameof(HasLegacyImportRecordsVis));
        OnPropertyChanged(nameof(LegacyInstallationsCount));
        OnPropertyChanged(nameof(LegacyUnresolvedCount));
        OnPropertyChanged(nameof(LegacyDuplicateCount));
        OnPropertyChanged(nameof(LegacyUnsupportedCount));
        OnPropertyChanged(nameof(LegacyInstallations));
        OnPropertyChanged(nameof(LegacyBackupText));
    }

    partial void OnStateChanged(UserState? value)
    {
        OnPropertyChanged(nameof(LegacyImportRecords));
        OnPropertyChanged(nameof(HasLegacyImportRecords));
        OnPropertyChanged(nameof(HasLegacyImportRecordsVis));
    }

    public GitScanResult? Scan { get; private set; }
    public GitAuditReport? Audit { get; private set; }
    public GitDoctorReport? Doctor { get; private set; }

    public bool HasScan => Scan is not null;
    public bool HasAudit => Audit is not null;
    public bool HasDoctor => Doctor is not null;

    private void SetScan(GitScanResult? value)
    {
        Scan = value;
        OnPropertyChanged(nameof(Scan));
        OnPropertyChanged(nameof(HasScan));
        OnPropertyChanged(nameof(ScanTotal));
        OnPropertyChanged(nameof(ScanWithLocal));
        OnPropertyChanged(nameof(ScanWithIncludeIf));
        OnPropertyChanged(nameof(ScanMissing));
        OnPropertyChanged(nameof(ScanManual));
        OnPropertyChanged(nameof(ScanMirrored));
        OnPropertyChanged(nameof(ScanRows));
    }

    private void SetAudit(GitAuditReport? value)
    {
        Audit = value;
        OnPropertyChanged(nameof(Audit));
        OnPropertyChanged(nameof(HasAudit));
        OnPropertyChanged(nameof(AuditRepoPath));
        OnPropertyChanged(nameof(AuditAuthors));
    }

    private void SetDoctor(GitDoctorReport? value)
    {
        Doctor = value;
        OnPropertyChanged(nameof(Doctor));
        OnPropertyChanged(nameof(HasDoctor));
        OnPropertyChanged(nameof(DoctorFindings));
    }

    public int ScanTotal => Scan?.Summary.Total ?? 0;
    public int ScanWithLocal => Scan?.Summary.WithLocal ?? 0;
    public int ScanWithIncludeIf => Scan?.Summary.WithIncludeIf ?? 0;
    public int ScanMissing => Scan?.Summary.Missing ?? 0;
    public int ScanManual => Scan?.Summary.Manual ?? 0;
    public int ScanMirrored => Scan?.Summary.Mirrored ?? 0;
    public System.Collections.Generic.IReadOnlyList<GitScanRow> ScanRows => Scan?.Rows ?? new List<GitScanRow>();
    public System.Collections.Generic.IReadOnlyList<GitAuditAuthor> AuditAuthors => Audit?.Authors ?? new List<GitAuditAuthor>();
    public System.Collections.Generic.IReadOnlyList<GitDoctorFinding> DoctorFindings => Doctor?.Findings ?? new List<GitDoctorFinding>();
    public string AuditRepoPath => Audit?.Repo ?? string.Empty;

    public string ScanStatusLabel => DiscoveryStatusText switch
    {
        "complete" => "扫描完成",
        "partial" => "部分完成：部分目录未能读取",
        "cancelled" => "已取消",
        "" => string.Empty,
        var s => s,
    };

    /// <summary>首屏：getUserState + inspectDevSwitch（并行）。</summary>
    public Task LoadAsync() => RunExclusiveAsync(async () =>
    {
        var stateTask = _rpc.InvokeAsync<UserState>(Op.RuntimeGetUserState);
        var inspectionTask = _rpc.InvokeAsync<LegacyInspection>(Op.LegacyInspectDevSwitch);
        State = await stateTask;
        LegacyInspection = await inspectionTask;
        LegacyPreview = null;
        LegacyImportResultText = string.Empty;
        foreach (var row in Tools)
        {
            row.Refresh();
        }
    });

    /// <summary>设为全局默认（confirm:true，ADR-009 保护）。</summary>
    public Task SetDefaultForAsync(InstallationRow row)
        => SetDefaultAsync(FindToolRow(row.Model.Runtime), row.Model);

    /// <summary>移除安装（dryRun 预览 → ContentDialog 确认）。</summary>
    public Task RemoveInstallationRowAsync(InstallationRow row)
        => RemoveInstallationAsync(FindToolRow(row.Model.Runtime), row.Model);

    private ToolRow FindToolRow(string tool) => Tools.First(t => t.Name == tool);

    /// <summary>设为全局默认（confirm:true，ADR-009 保护）。</summary>
    public Task SetDefaultAsync(ToolRow row, Installation installation) => RunExclusiveAsync(async () =>
    {
        var current = State ?? throw new InvalidOperationException("清单尚未加载。");
        var updated = await _rpc.InvokeAsync<UserState>(Op.RuntimeSetGlobalDefault, new
        {
            runtime = installation.Runtime,
            installationId = installation.Id,
            expectedRevision = current.Revision,
            confirm = true,
        });
        State = updated;
        foreach (var r in Tools)
        {
            r.Refresh();
        }
        ErrorText = string.Empty;
        InfoMessage = $"{installation.Runtime} 全局默认已更新";
    });

    /// <summary>移除安装：dryRun 预览 → ContentDialog 确认 → confirm:true。</summary>
    public async Task RemoveInstallationAsync(ToolRow row, Installation installation)
    {
        try
        {
            var current = State;
            if (current is null)
            {
                return;
            }
            var dry = await _rpc.InvokeAsync<RemoveResult>(Op.RuntimeRemoveInstallation, new
            {
                id = installation.Id,
                expectedRevision = current.Revision,
                deleteFiles = installation.Source == "downloaded",
                dryRun = true,
            });
            var preview = dry?.Preview;
            if (preview is null)
            {
                return;
            }
            var content = preview.WillDeleteDir
                ? $"将删除产品自有目录 {preview.LocalHome} 并移除记录。"
                : $"仅移除登记记录，不删除外部目录 {preview.LocalHome}。";
            if (preview.IsDefault)
            {
                content += " 它当前是全局默认，将一并清除。";
            }
            var action = preview.WillDeleteDir ? "卸载" : "注销";
            var confirm = await DialogService.ConfirmAsync(
                preview.WillDeleteDir ? $"卸载 {installation.Runtime} {installation.Version}？" : $"注销 {installation.Runtime} {installation.Version} 的登记？",
                content,
                action);
            if (confirm != ContentDialogResult.Primary)
            {
                return;
            }
            await RunExclusiveAsync(async () =>
            {
                var res = await _rpc.InvokeAsync<RemoveResult>(Op.RuntimeRemoveInstallation, new
                {
                    id = installation.Id,
                    expectedRevision = State!.Revision,
                    deleteFiles = installation.Source == "downloaded",
                    confirm = true,
                });
                State = res?.State;
                foreach (var r in Tools)
                {
                    r.Refresh();
                }
                InfoMessage = res?.DirDeleted == true ? "已卸载并删除目录" : "已注销登记";
            });
        }
        catch (RpcException ex)
        {
            ErrorText = ErrorTexts.Friendly(ex);
        }
    }

    /// <summary>发现本机运行时（只读；不执行项目命令）。</summary>
    [RelayCommand]
    private Task DiscoverAsync() => RunExclusiveAsync(async () =>
    {
        Candidates.Clear();
        SelectedCandidates.Clear();
        SelectedCandidateCount = 0;
        var roots = string.IsNullOrWhiteSpace(DiscoveryRoot) ? Array.Empty<string>() : new[] { DiscoveryRoot.Trim() };
        var result = await _rpc.InvokeAsync<DiscoveryResult>(Op.RuntimeDiscover, new { roots });
        DiscoveryStatusText = result?.Status ?? string.Empty;
        if (result is not null)
        {
            foreach (var candidate in result.Candidates)
            {
                var row = new CandidateRow(candidate);
                row.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(CandidateRow.Picked))
                    {
                        if (row.Picked && !SelectedCandidates.Contains(row))
                        {
                            SelectedCandidates.Add(row);
                        }
                        else if (!row.Picked && SelectedCandidates.Contains(row))
                        {
                            SelectedCandidates.Remove(row);
                        }
                        SelectedCandidateCount = SelectedCandidates.Count;
                    }
                };
                Candidates.Add(row);
            }
            if (result.Issues.Count > 0)
            {
                ErrorText = string.Join("\n", result.Issues.Select(i => $"{i.Path}: {i.Message}"));
            }
        }
    });

    /// <summary>检查指定目录（只读，source=user）。</summary>
    [RelayCommand]
    private Task InspectPathAsync() => RunExclusiveAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(DiscoveryRoot))
        {
            return;
        }
        var candidate = await _rpc.InvokeAsync<RuntimeCandidate>(Op.RuntimeInspectPath, new
        {
            tool = InspectTool,
            home = DiscoveryRoot.Trim(),
        });
        if (candidate is not null && !Candidates.Any(c => c.Model.CandidateId == candidate.CandidateId))
        {
            Candidates.Add(new CandidateRow(candidate));
        }
        DiscoveryStatusText = "complete";
    });

    /// <summary>登记所选（confirm:true；只写用户级清单）。</summary>
    [RelayCommand]
    private async Task RegisterCandidatesAsync()
    {
        if (SelectedCandidates.Count == 0)
        {
            return;
        }
        var selected = SelectedCandidates.ToList();
        var confirm = await DialogService.ConfirmAsync(
            $"登记 {selected.Count} 个本机运行时？",
            "只写入 DevToolbox 用户级清单，不会执行运行时程序、切换全局默认或修改 PATH。",
            "确认登记");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            var result = await _rpc.InvokeAsync<RegistrationResult>(Op.RuntimeRegister, new
            {
                candidates = selected.Select(c => new CandidateRef
                {
                    CandidateId = c.Model.CandidateId,
                    Digest = c.Model.Digest,
                    Tool = c.Model.Tool,
                    Home = c.Model.Home,
                    Source = c.Model.Source,
                }).ToList(),
                expectedRevision = State!.Revision,
                confirm = true,
            });
            State = result?.State;
            Candidates.Clear();
            SelectedCandidates.Clear();
            SelectedCandidateCount = 0;
            foreach (var row in Tools)
            {
                row.Refresh();
            }
            var counts = result?.Counts;
            InfoMessage = counts is null ? string.Empty : $"已登记 {counts.Created} 个，已存在 {counts.Linked} 个，跳过 {counts.Skipped} 个";
        });
    }

    // ---- DevSwitch 迁移区块（Gate 1 W2 补；旧 RuntimeSettings.vue 首屏检查与备份导入流） ----

    public string LegacyNotFoundText => "这台机器上没有发现 DevSwitch 的旧数据，不需要迁移。";

    public string LegacySourceTag => LegacyInspection?.Valid == true
        ? $"schema {LegacyInspection.Schema}"
        : "格式无效或不支持";

    [ObservableProperty]
    private string _infoMessage = string.Empty;

    public bool HasInfoMessage => !string.IsNullOrWhiteSpace(InfoMessage);

    [RelayCommand]
    private Task PreviewLegacyAsync() => RunExclusiveAsync(async () =>
    {
        LegacyPreview = await _rpc.InvokeAsync<LegacyPreview>(Op.LegacyPreviewDevSwitchImport);
    });

    /// <summary>
    /// 两步确认导入：预览 → 主按钮「确认导入」（expectedSourceDigest+confirmBackup+confirmImport:true）。
    /// 备份为必须步骤——服务端继承门禁 userstate.go:265 对 !ConfirmBackup 必拒且备份无条件执行，
    /// 恒发 confirmBackup=true，不提供关闭备份的开关（实现裁定见 D4 §5 偏差备案）。
    /// </summary>
    [RelayCommand]
    private async Task ImportLegacyAsync()
    {
        var snapshot = LegacyPreview;
        if (snapshot is null)
        {
            return;
        }
        var confirm = await DialogService.ConfirmAsync(
            "备份并导入 DevSwitch 用户设置？",
            $"导入前会将 state.json 备份到 {snapshot.BackupDirectory}，备份是必须步骤，无法跳过。旧文件和运行时目录不会被修改。",
            "确认导入");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.LegacyImportDevSwitch, new
            {
                sourceId = snapshot.SourceId,
                expectedSourceDigest = snapshot.SourceDigest,
                confirmBackup = true,
                confirmImport = true,
            });
            LegacyPreview = null;
            LegacyImportResultText = $"迁移完成，备份在 {snapshot.BackupDirectory}。";
            await LoadAsync();
            InfoMessage = "用户级运行时设置已导入";
        });
    }
}

/// <summary>工具行（Expander 头 = RuntimeMark + 工具名 + 当前全局默认徽标）。</summary>
public sealed partial class ToolRow : ObservableObject
{
    private readonly RuntimeSettingsViewModel _owner;

    /// <summary>工具行复用页面通道（ToolConfigItemRow 使用）。</summary>
    public DevToolboxRpcClient OwnerRpc => _owner.Rpc;

    public string Name { get; }

    public ObservableCollection<InstallationRow> InstallationRows { get; } = new();

    public ObservableCollection<ToolConfigItemRow> ConfigRows { get; } = new();

    [ObservableProperty]
    private string? _configNote;

    [ObservableProperty]
    private string _selectionLabel = "未选择";

    public ToolRow(string name, RuntimeSettingsViewModel owner)
    {
        Name = name;
        _owner = owner;
    }

    public void RaiseCollectionNotifications()
    {
        OnPropertyChanged(nameof(HasNoInstallationRows));
        OnPropertyChanged(nameof(NoInstallationRowsVis));
        OnPropertyChanged(nameof(HasNoConfigRows));
        OnPropertyChanged(nameof(NoConfigRowsVis));
    }

    public void Refresh()
    {
        InstallationRows.Clear();
        var state = _owner.State;
        if (state is not null)
        {
            foreach (var installation in state.Installations.Where(i => i.Runtime == Name))
            {
                InstallationRows.Add(new InstallationRow(installation, state));
            }
        }
        SelectionLabel = SelectionText(state);
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(HasNoInstallationRows));
        OnPropertyChanged(nameof(NoInstallationRowsVis));
        OnPropertyChanged(nameof(HasNoConfigRows));
    }

    public string EmptyText => $"尚无 {Name} 安装记录；可在「获取运行时」下载或在下方「发现与登记」。";
    public Microsoft.UI.Xaml.Visibility NoInstallationRowsVis => InstallationRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public bool HasNoInstallationRows => InstallationRows.Count == 0;
    public bool HasNoConfigRows => ConfigRows.Count == 0;
    public Microsoft.UI.Xaml.Visibility NoConfigRowsVis => ConfigRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility ConfigNoteVis => string.IsNullOrWhiteSpace(ConfigNote) ? Visibility.Collapsed : Visibility.Visible;

    private string SelectionText(UserState? state)
    {
        var selection = state?.GlobalSelections.GetValueOrDefault(Name);
        if (selection is null || selection.Status == "empty")
        {
            return "未选择";
        }
        if (selection.Status == "unresolved")
        {
            return $"待重新关联 · {selection.UnresolvedHome ?? string.Empty}";
        }
        var item = state?.Installations.FirstOrDefault(i => i.Id == selection.InstallationId);
        return item is null
            ? "待重新关联"
            : $"{item.Version ?? "版本未知"} · {(item.Available ? "可用" : "路径不可用")}";
    }

    /// <summary>环境配置读取（展开时懒加载）。</summary>
    public Task LoadConfigAsync() => _owner.RunExclusiveAsync(async () =>
    {
        try
        {
            var report = await _owner.Rpc.InvokeAsync<ToolConfigReport>(Op.RuntimeToolConfigRead, new { tool = Name });
            ConfigRows.Clear();
            if (report is not null)
            {
                foreach (var item in report.Items)
                {
                    ConfigRows.Add(new ToolConfigItemRow(item, Name, this));
                }
                ConfigNote = report.Note ?? string.Empty;
            }
        }
        catch (RpcException ex)
        {
            ConfigRows.Clear();
            ConfigNote = ErrorTexts.Friendly(ex);
        }
    });
}

/// <summary>安装实例行（isDefault 徽标与按钮可用性由页面状态计算）。</summary>
public sealed partial class InstallationRow : ObservableObject
{
    public Installation Model { get; }

    [ObservableProperty]
    private bool _isDefault;

    public InstallationRow(Installation model, UserState state)
    {
        Model = model;
        Refresh(state);
    }

    public void Refresh(UserState state)
    {
        var selection = state.GlobalSelections.GetValueOrDefault(Model.Runtime);
        IsDefault = selection?.InstallationId == Model.Id;
    }

    public string DisplayName => Model.Version is { Length: > 0 } ? Model.Version : (Model.Label ?? "版本未知");
    public string ModelRuntime => Model.Runtime;
    public string ModelLocalHome => Model.LocalHome;
    public string SourceLabel => Model.Source == "downloaded" ? "已下载" : "已登记";
    public string RemoveLabel => Model.Source == "downloaded" ? "卸载" : "注销";
    public bool CanSetDefault => !IsDefault && Model.Available;
    public Microsoft.UI.Xaml.Visibility IsDefaultVis => IsDefault ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>工具配置项行（Draft 为输入草稿；dryRun 开关行级持有）。</summary>
public sealed partial class ToolConfigItemRow : ObservableObject
{
    public ToolConfigItem Model { get; }
    private readonly ToolRow _tool;

    [ObservableProperty]
    private string _draft = string.Empty;

    [ObservableProperty]
    private string _previewText = string.Empty;

    public ToolConfigItemRow(ToolConfigItem model, string defaultValue, ToolRow tool)
    {
        Model = model;
        _tool = tool;
        Draft = model.Value ?? string.Empty;
    }

    public string Label => Model.Label;
    public string Source => Model.Source;
    public string Note => Model.Note ?? string.Empty;
    public bool Editable => Model.Editable;
    public Microsoft.UI.Xaml.Visibility EditableVis => Editable ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility PreviewTextVis => string.IsNullOrWhiteSpace(PreviewText) ? Visibility.Collapsed : Visibility.Visible;
    public Microsoft.UI.Xaml.Visibility NoteVis => string.IsNullOrWhiteSpace(Note) ? Visibility.Collapsed : Visibility.Visible;
    public string CurrentValue => string.IsNullOrWhiteSpace(Model.Value) ? "未设置" : Model.Value;
    public bool HasValue => !string.IsNullOrWhiteSpace(Model.Value);

    /// <summary>dryRun 预览（默认开，沿承旧交互；结果 InfoBar 呈现）。</summary>
    public Task PreviewAsync() => ApplyAsync(dryRun: true, unset: false);

    public Task ApplyAsync() => ApplyAsync(dryRun: false, unset: false);

    public Task UnsetAsync() => ApplyAsync(dryRun: false, unset: true);

    private async Task ApplyAsync(bool dryRun, bool unset)
    {
        try
        {
            if (dryRun)
            {
                var res = await _tool.OwnerRpc.InvokeAsync<ToolConfigSetResult>(Op.RuntimeToolConfigWrite, new
                {
                    tool = _tool.Name,
                    key = Model.Key,
                    value = Draft,
                    unset = false,
                    dryRun = true,
                });
                PreviewText = $"预览：{res?.Change.Key} 由「{res?.Change.From ?? "未设置"}」→「{res?.Change.To ?? "（清除）"}」（未写入）";
                OnPropertyChanged(nameof(PreviewText));
                OnPropertyChanged(nameof(HasPreview));
                return;
            }
            var confirm = await DialogService.ConfirmAsync(
                unset ? $"恢复 {Model.Key} 为工具默认？" : $"写入 {Model.Key}？",
                unset
                    ? $"清除该用户级配置，恢复 {_tool.Name} 自身默认。不改系统环境。"
                    : $"写入 {_tool.Name} 的用户级配置（{Model.Source}）：{Model.Key}={Draft}。不改系统 PATH/注册表。",
                unset ? "恢复默认" : "应用");
            if (confirm != ContentDialogResult.Primary)
            {
                return;
            }
            await _tool.OwnerRpc.InvokeAsync(Op.RuntimeToolConfigWrite, new
            {
                tool = _tool.Name,
                key = Model.Key,
                value = Draft,
                unset,
                confirm = true,
            });
            await _tool.LoadConfigAsync();
        }
        catch (RpcException ex)
        {
            PreviewText = ErrorTexts.Friendly(ex);
            OnPropertyChanged(nameof(PreviewText));
            OnPropertyChanged(nameof(HasPreview));
        }
    }

    public bool HasPreview => !string.IsNullOrWhiteSpace(PreviewText);
}

/// <summary>发现候选行（勾选状态行级持有）。</summary>
public sealed partial class CandidateRow : ObservableObject
{
    public RuntimeCandidate Model { get; }

    [ObservableProperty]
    private bool _picked;

    public CandidateRow(RuntimeCandidate model) => Model = model;

    public string Headline => $"{Model.Tool}，{Model.Version}";
    public string ModelHome => Model.Home;
    public string ModelTool => Model.Tool;
    public string EvidenceText => $"来源 {Model.Source}，证据 {Model.Confidence}";
    public bool Available => Model.Availability == "available";
    public string AvailabilityText => Available ? "可用" : "不可用";
}
