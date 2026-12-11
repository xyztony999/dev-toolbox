using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevToolbox.App.Services;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// RemoteManager 内嵌区（D4 §9，旧 RemoteManager.vue 等价）：远程清单/增删改 + 镜像设置/清除 + 凭据。
/// token 一次性通道：PasswordBox 取值不进任何状态，写入成功/失败即清空输入（页面层执行）。
/// </summary>
public sealed partial class RemoteManagerViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;

    public ObservableCollection<RemoteRow> Remotes { get; } = new();

    public bool HasNoRemotes => Remotes.Count == 0;
    public Microsoft.UI.Xaml.Visibility NoItemsRemotes => Remotes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility DialogCardVis => DialogMode == RemoteDialogMode.None ? Visibility.Collapsed : Visibility.Visible;
    public string DialogTitle => DialogMode switch
    {
        RemoteDialogMode.Add => "新增 Remote",
        RemoteDialogMode.SetUrl => $"修改「{FormFrom}」的 fetch 地址",
        RemoteDialogMode.Rename => $"重命名「{FormFrom}」",
        RemoteDialogMode.Mirror => $"为「{FormFrom}」设置镜像推送",
        _ => string.Empty,
    };
    public string DialogAction => DialogMode switch
    {
        RemoteDialogMode.Add => "新增",
        RemoteDialogMode.SetUrl => "保存",
        RemoteDialogMode.Rename => "保存",
        RemoteDialogMode.Mirror => "开启镜像",
        _ => "确定",
    };
    public Microsoft.UI.Xaml.Visibility DialogField1Vis => DialogMode == RemoteDialogMode.Add ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility DialogField2Vis => DialogMode is RemoteDialogMode.SetUrl or RemoteDialogMode.Mirror ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility DialogField3Vis => DialogMode == RemoteDialogMode.Rename ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    private string _repoPath = string.Empty;

    // 模态表单（同一时刻只开一个）
    [ObservableProperty]
    private RemoteDialogMode _dialogMode = RemoteDialogMode.None;

    partial void OnDialogModeChanged(RemoteDialogMode value)
    {
        OnPropertyChanged(nameof(DialogCardVis));
        OnPropertyChanged(nameof(DialogField1Vis));
        OnPropertyChanged(nameof(DialogField2Vis));
        OnPropertyChanged(nameof(DialogField3Vis));
        OnPropertyChanged(nameof(DialogTitle));
        OnPropertyChanged(nameof(DialogAction));
        OnPropertyChanged(nameof(HasNoRemotes));
        OnPropertyChanged(nameof(NoItemsRemotes));
    }

    [ObservableProperty]
    private string _formName = string.Empty;

    [ObservableProperty]
    private string _formUrl = string.Empty;

    [ObservableProperty]
    private string _formFrom = string.Empty;

    [ObservableProperty]
    private string _formTo = string.Empty;

    partial void OnRepoPathChanged(string value) => _ = LoadAsync();

    public Task LoadAsync() => RunExclusiveAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(RepoPath))
        {
            return;
        }
        var remotes = await _rpc.InvokeAsync<List<GitRemoteInfo>>(Op.GitRemoteList, new { repo = RepoPath }) ?? new List<GitRemoteInfo>();
        Remotes.Clear();
        foreach (var remote in remotes)
        {
            Remotes.Add(new RemoteRow(remote));
        }
        OnPropertyChanged(nameof(HasNoRemotes));
    });

    public void OpenAdd()
    {
        FormName = string.Empty;
        FormUrl = string.Empty;
        DialogMode = RemoteDialogMode.Add;
    }

    public void OpenSetUrl(RemoteRow remote)
    {
        FormFrom = remote.Name;
        FormUrl = remote.Model.Url ?? string.Empty;
        DialogMode = RemoteDialogMode.SetUrl;
    }

    public void OpenRename(RemoteRow remote)
    {
        FormFrom = remote.Name;
        FormTo = remote.Name;
        DialogMode = RemoteDialogMode.Rename;
    }

    public void OpenMirror(RemoteRow remote)
    {
        FormFrom = remote.Name;
        FormUrl = string.Empty;
        DialogMode = RemoteDialogMode.Mirror;
    }

    public void CancelDialog() => DialogMode = RemoteDialogMode.None;

    /// <summary>提交当前模态（各动作 confirm:true；删除/取消镜像走两步确认）。</summary>
    public async Task SubmitDialogAsync()
    {
        var mode = DialogMode;
        DialogMode = RemoteDialogMode.None;
        await RunExclusiveAsync(async () =>
        {
            switch (mode)
            {
                case RemoteDialogMode.Add:
                    await _rpc.InvokeAsync(Op.GitRemoteAdd, new { repo = RepoPath, name = FormName, url = FormUrl, confirm = true });
                    InfoMessage = $"已新增 remote「{FormName}」";
                    break;
                case RemoteDialogMode.SetUrl:
                    await _rpc.InvokeAsync(Op.GitRemoteSetUrl, new { repo = RepoPath, name = FormFrom, url = FormUrl, confirm = true });
                    InfoMessage = $"「{FormFrom}」fetch 地址已更新";
                    break;
                case RemoteDialogMode.Rename:
                    await _rpc.InvokeAsync(Op.GitRemoteRename, new { repo = RepoPath, from = FormFrom, to = FormTo, confirm = true });
                    InfoMessage = $"已重命名为「{FormTo}」";
                    break;
                case RemoteDialogMode.Mirror:
                    await _rpc.InvokeAsync(Op.GitMirrorSet, new { repo = RepoPath, remote = FormFrom, mirrorUrl = FormUrl, confirm = true });
                    InfoMessage = "镜像推送已开启";
                    break;
            }
            await LoadAsync();
        });
    }

    /// <summary>删除 remote（两步确认 → confirm:true）。</summary>
    public async Task RemoveAsync(RemoteRow remote)
    {
        var confirm = await DialogService.ConfirmAsync(
            $"删除 remote「{remote.Name}」？",
            $"将移除 {remote.UrlText}；不影响其他 remote 与凭据。",
            "删除");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.GitRemoteRemove, new { repo = RepoPath, name = remote.Name, confirm = true });
            InfoMessage = $"已删除「{remote.Name}」";
            await LoadAsync();
        });
    }

    /// <summary>取消镜像推送（两步确认）。</summary>
    public async Task UnmirrorAsync(RemoteRow remote)
    {
        var confirm = await DialogService.ConfirmAsync(
            $"取消「{remote.Name}」的镜像推送？",
            "push 将回到仅使用 fetch 地址。",
            "取消镜像");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.GitMirrorUnset, new { repo = RepoPath, remote = remote.Name, confirm = true });
            InfoMessage = "镜像推送已取消";
            await LoadAsync();
        });
    }

    [ObservableProperty]
    private string _infoMessage = string.Empty;

    public bool HasInfoMessage => !string.IsNullOrWhiteSpace(InfoMessage);

    // —— 凭据（无密文清单；一次性 token 通道） ——

    public ObservableCollection<CredentialRow> Credentials { get; } = new();

    [ObservableProperty]
    private string _credHost = "github.com";

    [ObservableProperty]
    private string _credUsername = string.Empty;

    /// <summary>凭据清单（仅 host/username，无密文）。</summary>
    [RelayCommand]
    public Task RefreshCredentialsAsync() => RunExclusiveAsync(async () =>
    {
        var list = await _rpc.InvokeAsync<List<GitCredentialEntry>>(Op.GitCredentialList, new { host = string.Empty }) ?? new List<GitCredentialEntry>();
        Credentials.Clear();
        foreach (var entry in list)
        {
            Credentials.Add(new CredentialRow(entry));
        }
    });

    /// <summary>写入凭据（调用方在 finally 中清空 PasswordBox）。</summary>
    public Task CredentialSetAsync(string token) => RunExclusiveAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.GitCredentialSet, new
        {
            host = CredHost,
            username = CredUsername,
            token,
            confirm = true,
        });
        InfoMessage = "凭据已写入 helper";
        await RefreshCredentialsAsync();
    });

    /// <summary>helper 登录（弹 helper 自有交互）。</summary>
    [RelayCommand]
    public Task CredentialLoginAsync(string host) => RunExclusiveAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.GitCredentialLogin, new { host, username = string.Empty });
        InfoMessage = $"helper 登录完成：{host}";
        await RefreshCredentialsAsync();
    });

    /// <summary>擦除（confirm）。</summary>
    public async Task CredentialRemoveAsync(CredentialRow entry)
    {
        var confirm = await DialogService.ConfirmAsync(
            $"擦除 {entry.Name} 的凭据？",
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
                host = entry.Name,
                username = entry.Username,
                confirm = true,
            });
            InfoMessage = "凭据已请求 helper 擦除";
            await RefreshCredentialsAsync();
        });
    }
}

public enum RemoteDialogMode
{
    None,
    Add,
    SetUrl,
    Rename,
    Mirror,
}


/// <summary>Remote 行（含 Visibility 派生，规避 XamlCompiler codegen 缺陷）。</summary>
public sealed partial class RemoteRow : ObservableObject
{
    public GitRemoteInfo Model { get; }

    public RemoteRow(GitRemoteInfo model) => Model = model;

    public string Name => Model.Name;
    public string UrlText => string.IsNullOrWhiteSpace(Model.Url) ? "（无）" : Model.Url;
    public string PushUrlsText
    {
        get
        {
            var urls = Model.PushUrls ?? new List<string>();
            return urls.Count == 0 ? string.Empty : "push  " + string.Join("\npush  ", urls);
        }
    }
    public Microsoft.UI.Xaml.Visibility PushUrlsVis => PushUrlsText.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    public bool Mirror => Model.Mirror;
    public System.Collections.Generic.IReadOnlyList<string> PushUrls => Model.PushUrls ?? new List<string>();
    public string Account => Model.Account ?? string.Empty;
    public bool HasAccount => !string.IsNullOrWhiteSpace(Model.Account);
    public Microsoft.UI.Xaml.Visibility MirrorVis => Mirror ? Visibility.Visible : Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility NotMirrorVis => Mirror ? Visibility.Collapsed : Visibility.Visible;
    public Microsoft.UI.Xaml.Visibility AccountVis => HasAccount ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>凭据行。</summary>
public sealed partial class CredentialRow : ObservableObject
{
    public GitCredentialEntry Model { get; }

    public CredentialRow(GitCredentialEntry model) => Model = model;

    public string Name => Model.Host;
    public string Username => Model.Username ?? string.Empty;
}
