using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DevToolbox.App.Services;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 会话页（D4 §11，旧 SessionManager.vue 等价）：路径 → session.preview 只读环境卡 →
/// 选终端 → ContentDialog 确认 → session.open（confirm:true）。
/// 环境只作用于服务端启动的新终端子进程，不改已开终端（会话优先纪律）。
/// </summary>
public sealed partial class SessionManagerViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;

    public ObservableCollection<string> PathChoices { get; } = new();

    public ObservableCollection<TerminalInfo> Terminals { get; } = new();

    public Microsoft.UI.Xaml.Visibility WhenHasChoices => HasChoices ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility NotHasChoices => HasChoices ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    public Microsoft.UI.Xaml.Visibility WhenHasPreview => HasPreview ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    [ObservableProperty]
    private string _cwd = string.Empty;

    [ObservableProperty]
    private TerminalInfo? _selectedTerminal;

    [ObservableProperty]
    private SessionPreview? _preview;

    public bool HasPreview => Preview is not null;
    public bool HasTerminal => (Preview?.Terminals.Count ?? 0) > 0;

    public bool HasNoTerminal => !HasTerminal;

    public string InjectSummary
    {
        get
        {
            var tools = Preview?.Tools;
            if (tools is null)
            {
                return string.Empty;
            }
            int injected = tools.Count(t => t.Status == "injected");
            return $"{injected} 项注入 · {tools.Count - injected} 项跳过";
        }
    }

    /// <summary>Git 身份行（resolved: none/manual/profileId）。</summary>
    public string GitIdentityText
    {
        get
        {
            var identity = Preview?.GitIdentity;
            if (identity is null)
            {
                return string.Empty;
            }
            if (identity.Resolved == "none")
            {
                return "未解析到 Git 身份（提交前请确认）";
            }
            if (identity.Resolved == "manual")
            {
                return "手工配置（全局或仓库级）";
            }
            return string.IsNullOrEmpty(identity.ProfileId) ? identity.Resolved : $"档案 {identity.ProfileId}";
        }
    }

    public string ResultText { get; private set; } = string.Empty;

    /// <summary>路径候选：已登记项目根目录与仓库路径（导航参数带入时预置）。</summary>
    public async Task LoadPathChoicesAsync(string? initialPath)
    {
        try
        {
            var projects = await _rpc.InvokeAsync<List<Project>>(Op.ProjectList) ?? new List<Project>();
            PathChoices.Clear();
            foreach (var project in projects)
            {
                if (!string.IsNullOrEmpty(project.RootPath) && !PathChoices.Contains(project.RootPath))
                {
                    PathChoices.Add(project.RootPath);
                }
                foreach (var repo in project.Repositories)
                {
                    if (!string.IsNullOrEmpty(repo.Path) && !PathChoices.Contains(repo.Path))
                    {
                        PathChoices.Add(repo.Path);
                    }
                }
            }
            Cwd = string.IsNullOrEmpty(initialPath) ? PathChoices.FirstOrDefault() ?? string.Empty : initialPath;
            OnPropertyChanged(nameof(HasChoices));
            await PreviewAsync();
        }
        catch (RpcException ex)
        {
            ErrorText = ErrorTexts.Friendly(ex);
        }
    }

    public bool HasChoices => PathChoices.Count > 0;

    /// <summary>预览环境（只读）。</summary>
    public Task PreviewAsync() => RunExclusiveAsync(async () =>
    {
        Preview = await _rpc.InvokeAsync<SessionPreview>(Op.SessionPreview, new { path = Cwd });
        Terminals.Clear();
        if (Preview is not null)
        {
            foreach (var terminal in Preview.Terminals)
            {
                Terminals.Add(terminal);
            }
            SelectedTerminal = Terminals.FirstOrDefault();
        }
        OnPropertyChanged(nameof(HasPreview));
        OnPropertyChanged(nameof(HasTerminal));
        OnPropertyChanged(nameof(InjectSummary));
        OnPropertyChanged(nameof(GitIdentityText));
    });

    /// <summary>打开终端（两步确认 → confirm:true；服务进程启动子进程，客户端退出不影响）。</summary>
    public async Task OpenTerminalAsync()
    {
        if (!HasTerminal || SelectedTerminal is null)
        {
            return;
        }
        var confirm = await DialogService.ConfirmAsync(
            "打开上下文终端？",
            "将按上面预览的环境打开一个新终端。环境只对这个终端生效，不修改全局默认，也不影响已经打开的终端。",
            "打开终端");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            var result = await _rpc.InvokeAsync<SessionOpenResult>(Op.SessionOpen, new
            {
                path = Cwd,
                terminalId = SelectedTerminal.Id,
                confirm = true,
            });
            ResultText = $"终端已打开（{result?.TerminalId}，pid {result?.Pid}）。";
            OnPropertyChanged(nameof(ResultText));
            OnPropertyChanged(nameof(HasResult));
        });
    }

    public bool HasResult => !string.IsNullOrWhiteSpace(ResultText);

    /// <summary>选择项目文件夹作为工作目录（客户端原生气泡）。</summary>
    public async Task BrowseAsync()
    {
        var path = await FilePickerService.PickFolderAsync();
        if (!string.IsNullOrWhiteSpace(path))
        {
            Cwd = path;
            if (!PathChoices.Contains(path))
            {
                PathChoices.Add(path);
                OnPropertyChanged(nameof(HasChoices));
            }
            await PreviewAsync();
        }
    }
}
