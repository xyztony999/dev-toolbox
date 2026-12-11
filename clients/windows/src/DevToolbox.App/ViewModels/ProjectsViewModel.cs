using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevToolbox.App.Services;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 项目页（D4 §4，旧 App.vue 项目主视图 + preview-sheet 等价迁移）：
/// 左列已登记项目 + 右侧四页签（概览/仓库/模块/问题）；扫描登记走 FolderPicker→scanPreview→Dialog→register；
/// 仓库/模块为客户端本地过滤（沿承 App.vue filter，无服务端分页）。
/// </summary>
public sealed partial class ProjectsViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;

    public ObservableCollection<Project> Projects { get; } = new();

    public Microsoft.UI.Xaml.Visibility NotHasSelected => HasSelected ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    public Microsoft.UI.Xaml.Visibility WhenHasSelected => HasSelected ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    [ObservableProperty]
    private Project? _selected;

    /// <summary>扫描候选（preview-sheet 等价：ContentDialog 呈现）。</summary>
    [ObservableProperty]
    private Candidate? _candidate;

    [ObservableProperty]
    private string _candidateDisplayName = string.Empty;

    [ObservableProperty]
    private string _repoFilter = string.Empty;

    [ObservableProperty]
    private string _moduleFilter = string.Empty;

    [ObservableProperty]
    private bool _onlyPendingModules;

    /// <summary>扫描器当前版本（旧快照比对，stale 提示）。</summary>
    [ObservableProperty]
    private string _currentScanVersion = string.Empty;

    public ProjectsViewModel()
    {
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(RepoFilter) or nameof(OnlyPendingModules))
            {
                OnPropertyChanged(nameof(VisibleRepositories));
                OnPropertyChanged(nameof(RepoCountText));
            }
            if (e.PropertyName is nameof(ModuleFilter) or nameof(OnlyPendingModules) or nameof(Selected))
            {
                OnPropertyChanged(nameof(VisibleModules));
                OnPropertyChanged(nameof(ModuleCountText));
            }
            if (e.PropertyName == nameof(Busy))
            {
                OnPropertyChanged(nameof(CanRescan));
                OnPropertyChanged(nameof(CanRemove));
            }
        };
    }

    partial void OnSelectedChanged(Project? value)
    {
        OnPropertyChanged(nameof(VisibleRepositories));
        OnPropertyChanged(nameof(VisibleModules));
        OnPropertyChanged(nameof(RepoCountText));
        OnPropertyChanged(nameof(ModuleCountText));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(HasIssues));
        OnPropertyChanged(nameof(IssueCountText));
        OnPropertyChanged(nameof(SummaryResolved));
        OnPropertyChanged(nameof(SummaryUnknown));
        OnPropertyChanged(nameof(SummaryConflict));
        OnPropertyChanged(nameof(SummaryUnsupported));
        OnPropertyChanged(nameof(ScanStale));
        OnPropertyChanged(nameof(HasSelected));
        // 可见性绑定的是这两个派生属性，缺了它们详情面板永远不切换
        OnPropertyChanged(nameof(NotHasSelected));
        OnPropertyChanged(nameof(WhenHasSelected));
        OnPropertyChanged(nameof(CanRescan));
        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(ScanStatusLabel));
    }

    public bool HasSelected => Selected is not null;

    /// <summary>页面标题（选中项目名或「登记项目」）。</summary>
    public string Title => Selected?.DisplayName ?? "登记项目";

    public bool HasIssues => IssueList.Count > 0;

    public bool HasNoIssues => !HasIssues;

    public bool HasCandidateIssues => (Candidate?.Issues?.Count ?? 0) > 0;

    public string CandidateIssueText
    {
        get
        {
            var issues = Candidate?.Issues ?? new List<ScanIssue>();
            return string.Join("；", issues.Take(3).Select(i => i.Message));
        }
    }

    /// <summary>运行时声明状态计数（概览页签直出；x:Bind 需要展开为独立属性）。</summary>
    public int SummaryResolved => RequirementSummary.Resolved;
    public int SummaryUnknown => RequirementSummary.Unknown;
    public int SummaryConflict => RequirementSummary.Conflict;
    public int SummaryUnsupported => RequirementSummary.Unsupported;

    public bool CanRescan => HasSelected && !Busy;
    public bool CanRemove => HasSelected && !Busy;

    private (int Resolved, int Unknown, int Conflict, int Unsupported) RequirementSummary
    {
        get
        {
            int resolved = 0, unknown = 0, conflict = 0, unsupported = 0;
            foreach (var module in Selected?.Modules ?? new List<Module>())
            {
                foreach (var requirement in module.Requirements)
                {
                    switch (requirement.Status)
                    {
                        case "resolved": resolved++; break;
                        case "unknown": unknown++; break;
                        case "conflict": conflict++; break;
                        case "unsupported": unsupported++; break;
                    }
                }
            }
            return (resolved, unknown, conflict, unsupported);
        }
    }

    // Busy 变化影响命令可用性（基类已生成 OnBusyChanged 实现，经 PropertyChanged 订阅联动派生属性）

    partial void OnCandidateChanged(Candidate? value)
    {
        OnPropertyChanged(nameof(CandidateRootPath));
        OnPropertyChanged(nameof(CandidateRepositoriesCount));
        OnPropertyChanged(nameof(CandidateModulesCount));
        OnPropertyChanged(nameof(CandidateStatus));
        OnPropertyChanged(nameof(HasCandidateIssues));
        OnPropertyChanged(nameof(CandidateIssueText));
    }

    public string CandidateRootPath => Candidate?.RootPath ?? string.Empty;
    public int CandidateRepositoriesCount => Candidate?.Repositories.Count ?? 0;
    public int CandidateModulesCount => Candidate?.Modules.Count ?? 0;
    public string CandidateStatus => Candidate?.Status ?? string.Empty;


    public string ScanStatusLabel => Selected?.ScanStatus switch
    {
        "complete" => "扫描完成",
        "partial" => "部分完成：部分目录未能读取",
        "cancelled" => "已取消",
        null => string.Empty,
        var s => s,
    };

    /// <summary>旧快照判定：lastScanAt 存在且落盘扫描器版本 ≠ 当前扫描器（旧快照无该字段也视为过期）。</summary>
    public bool ScanStale
        => !string.IsNullOrEmpty(Selected?.LastScanAt)
           && !string.IsNullOrEmpty(CurrentScanVersion)
           && Selected?.ScanToolVersion != CurrentScanVersion;

    public IReadOnlyList<Repository> VisibleRepositories
    {
        get
        {
            var keyword = RepoFilter.Trim().ToLowerInvariant();
            var repos = Selected?.Repositories ?? new List<Repository>();
            if (string.IsNullOrEmpty(keyword))
            {
                return repos;
            }
            return repos.Where(r => r.Path.ToLowerInvariant().Contains(keyword)).ToList();
        }
    }

    public string RepoCountText => $"显示 {VisibleRepositories.Count} / {(Selected?.Repositories.Count ?? 0)}";

    public IReadOnlyList<Module> VisibleModules
    {
        get
        {
            var keyword = ModuleFilter.Trim().ToLowerInvariant();
            var modules = Selected?.Modules ?? new List<Module>();
            if (OnlyPendingModules)
            {
                modules = modules.Where(m => m.Requirements.Any(r => r.Status is "unknown" or "conflict")).ToList();
            }
            if (string.IsNullOrEmpty(keyword))
            {
                return modules;
            }
            return modules.Where(m => m.RelativePath.ToLowerInvariant().Contains(keyword)).ToList();
        }
    }

    public string ModuleCountText => $"显示 {VisibleModules.Count} / {(Selected?.Modules.Count ?? 0)}";

    public IReadOnlyList<ScanIssue> IssueList => Selected?.Issues ?? new List<ScanIssue>();

    public string IssueCountText => $"扫描提示 {IssueList.Count}";

    /// <summary>首屏：project.list + scanToolVersion（stale 比对）。</summary>
    public Task LoadAsync() => RunExclusiveAsync(async () =>
    {
        var projects = await _rpc.InvokeAsync<List<Project>>(Op.ProjectList) ?? new List<Project>();
        ReplaceProjects(projects);
        if (Selected is null && Projects.Count > 0)
        {
            Selected = Projects[0];
        }
        if (string.IsNullOrEmpty(CurrentScanVersion))
        {
            try
            {
                var version = await _rpc.InvokeAsync<ScanToolVersionResult>(Op.ProjectScanToolVersion);
                CurrentScanVersion = version?.Version ?? string.Empty;
            }
            catch (RpcException)
            {
                CurrentScanVersion = string.Empty;
            }
        }
    });

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync();

    /// <summary>扫描登记流第一步：FolderPicker → project.scanPreview（只读扫描纪律不变）。</summary>
    [RelayCommand]
    private Task ScanRegisterAsync() => RunExclusiveAsync(async () =>
    {
        var path = await FilePickerService.PickFolderAsync();
        if (string.IsNullOrWhiteSpace(path))
        {
            return; // 用户取消：无副作用
        }
        var candidate = await _rpc.InvokeAsync<Candidate>(Op.ProjectScanPreview, new { rootPath = path });
        if (candidate is null)
        {
            throw new RpcException(RpcErrorCodes.OperationFailed, "扫描没有返回候选。");
        }
        Candidate = candidate;
        CandidateDisplayName = candidate.DisplayName;
    });

    /// <summary>扫描登记流第二步：project.register（candidateId + expectedEvidenceDigest 防漂移）。</summary>
    [RelayCommand]
    private Task ConfirmRegisterAsync() => RunExclusiveAsync(async () =>
    {
        var candidate = Candidate ?? throw new InvalidOperationException("没有可登记的扫描候选。");
        var added = await _rpc.InvokeAsync<Project>(Op.ProjectRegister, new
        {
            candidateId = candidate.Id,
            expectedEvidenceDigest = candidate.EvidenceDigest,
            rootPath = candidate.RootPath,
            displayName = CandidateDisplayName,
        });
        Candidate = null;
        if (added is not null)
        {
            var existing = Projects.FirstOrDefault(p => p.Id == added.Id);
            if (existing is not null)
            {
                var index = Projects.IndexOf(existing);
                Projects[index] = added;
            }
            else
            {
                Projects.Add(added);
            }
            Selected = added;
        }
    });

    [RelayCommand]
    private void CancelRegister() => Candidate = null;

    /// <summary>重扫（乐观锁 expectedRevision）。</summary>
    [RelayCommand]
    private Task RescanAsync() => RunExclusiveAsync(async () =>
    {
        var current = Selected;
        if (current is null)
        {
            return;
        }
        var updated = await _rpc.InvokeAsync<Project>(Op.ProjectRescan, new
        {
            projectId = current.Id,
            expectedRevision = current.Revision,
        });
        if (updated is not null)
        {
            var index = Projects.IndexOf(Projects.First(p => p.Id == updated.Id));
            Projects[index] = updated;
            Selected = updated;
        }
    });

    /// <summary>移除登记（二次确认 → confirm:true；不动用户文件）。</summary>
    [RelayCommand]
    private async Task RemoveAsync()
    {
        var current = Selected;
        if (current is null)
        {
            return;
        }
        var result = await DialogService.ConfirmAsync(
            $"移除“{current.DisplayName}”？",
            "只移除 DevToolbox 中的登记，不会删除项目目录或修改 Git 配置。",
            "移除登记");
        if (result != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.ProjectUnregister, new
            {
                projectId = current.Id,
                expectedRevision = current.Revision,
                confirm = true,
            });
            Projects.Remove(current);
            Selected = Projects.FirstOrDefault();
        });
    }

    /// <summary>打开数据目录（app.open kind=config 白名单守卫；target=本产品数据目录）。</summary>
    [RelayCommand]
    private Task OpenConfigDirAsync() => RunExclusiveAsync(async () =>
    {
        var info = await _rpc.InvokeAsync<ClientInfo>(Op.AppInfo);
        if (info is not null)
        {
            await _rpc.InvokeAsync(Op.AppOpen, new { kind = "config", target = info.ConfigDir });
        }
    });

    private void ReplaceProjects(List<Project> projects)
    {
        Projects.Clear();
        foreach (var project in projects)
        {
            Projects.Add(project);
        }
    }
}

public sealed class ScanToolVersionResult
{
    [System.Text.Json.Serialization.JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;
}
