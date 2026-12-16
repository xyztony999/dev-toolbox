using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DevToolbox.App.Services;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Microsoft.UI.Xaml;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 远程访问页。读设置、四份列表和待确认；会改数据或会连出本机的调用都带 confirm:true。
/// 不调用 ssh.execution.start 和 ssh.execution.wait。私钥和口令不进列表、不进提示文案。
/// </summary>
public sealed partial class SshAccessViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;
    private readonly SshConfirmSession _session = SshConfirmSession.Instance;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private readonly List<SshKey> _keys = new();
    private readonly List<SshKeyRow> _keyRows = new();
    private string _keyFilter = string.Empty;
    private bool _attached;
    private bool _keysLoaded;
    private bool _hostsLoaded;
    private bool _reposLoaded;
    private bool _grantsLoaded;
    private bool _pendingLoaded;

    public ObservableCollection<SshKeyRow> FilteredKeys { get; } = new();
    public ObservableCollection<SshHostRow> Hosts { get; } = new();
    public ObservableCollection<SshRepoRow> Repos { get; } = new();
    public ObservableCollection<SshGrantRow> Grants { get; } = new();
    public ObservableCollection<SshPendingRow> Pending { get; } = new();

    [ObservableProperty]
    private double _confirmTimeoutSec = 60;

    [ObservableProperty]
    private double _commandTimeoutSec = 120;

    [ObservableProperty]
    private string _infoMessage = string.Empty;

    [ObservableProperty]
    private string _warningText = string.Empty;

    [ObservableProperty]
    private bool _hasLoaded;

    public bool HasInfoMessage => !string.IsNullOrWhiteSpace(InfoMessage);
    public bool HasWarning => !string.IsNullOrWhiteSpace(WarningText);

    public Visibility LoadingVisibility => Busy && !HasLoaded ? Visibility.Visible : Visibility.Collapsed;
    public Visibility RetryVisibility => HasError ? Visibility.Visible : Visibility.Collapsed;
    public Visibility InfoVisibility => HasInfoMessage ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WarningVisibility => HasWarning ? Visibility.Visible : Visibility.Collapsed;

    public Visibility EmptyKeysVisibility => _keysLoaded && !Busy && FilteredKeys.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility EmptyHostsVisibility => _hostsLoaded && !Busy && Hosts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility EmptyReposVisibility => _reposLoaded && !Busy && Repos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility EmptyGrantsVisibility => _grantsLoaded && !Busy && Grants.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility EmptyPendingVisibility => _pendingLoaded && !Busy && Pending.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility KeyHeaderVisibility => FilteredKeys.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility HostHeaderVisibility => Hosts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility RepoHeaderVisibility => Repos.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility GrantHeaderVisibility => Grants.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PendingHeaderVisibility => Pending.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public string EmptyKeysText => string.IsNullOrEmpty(_keyFilter)
        ? "还没有密钥。可以生成一把，或导入已有私钥。"
        : "这个用途下还没有密钥。";

    public IReadOnlyList<SshKey> ActiveHostKeys => _keys
        .Where(key => key.Purpose == SshCode.PurposeHostLogin && key.Status == SshCode.KeyActive)
        .ToList();

    public IReadOnlyList<SshKey> ActiveRepoKeys => _keys
        .Where(key => key.Purpose == SshCode.PurposeRepo && key.Status == SshCode.KeyActive)
        .ToList();

    public IReadOnlyList<SshHost> EnabledHosts { get; private set; } = new List<SshHost>();

    partial void OnInfoMessageChanged(string value) => NotifyChrome();
    partial void OnWarningTextChanged(string value) => NotifyChrome();

    public void Attach()
    {
        if (_attached)
        {
            return;
        }
        _attached = true;
        _session.PendingChanged += OnPendingChanged;
        _session.Notice += OnNotice;
        _rpc.ConnectionStateChanged += OnConnection;
    }

    public void Detach()
    {
        if (!_attached)
        {
            return;
        }
        _attached = false;
        _session.PendingChanged -= OnPendingChanged;
        _session.Notice -= OnNotice;
        _rpc.ConnectionStateChanged -= OnConnection;
    }

    /// <summary>用途筛选只改本地列表，不另发请求。</summary>
    public void SetKeyFilter(string? purpose)
    {
        _keyFilter = purpose ?? string.Empty;
        RebuildKeyFilter();
    }

    public SshKeyRow? FindKey(string? id) => _keyRows.FirstOrDefault(row => row.Id == id);
    public SshHostRow? FindHost(string? id) => Hosts.FirstOrDefault(row => row.Id == id);
    public SshRepoRow? FindRepo(string? id) => Repos.FirstOrDefault(row => row.Id == id);
    public SshGrantRow? FindGrant(string? id) => Grants.FirstOrDefault(row => row.Id == id);

    public Task LoadAsync() => RunLocked(LoadCoreAsync);

    public void ShowError(Exception ex)
    {
        ErrorText = ex is RpcException rpc ? SshErrorTexts.Friendly(rpc) : ex.Message;
        InfoMessage = string.Empty;
        WarningText = string.Empty;
        NotifyChrome();
    }

    public void ShowInfo(string message)
    {
        InfoMessage = message;
        ErrorText = string.Empty;
        WarningText = string.Empty;
        NotifyChrome();
    }

    public Task GenerateKeyAsync(string purpose, string algorithm) => RunLocked(async () =>
    {
        await _rpc.InvokeAsync<SshKey>(Op.SshKeyGenerate, new { purpose, algorithm, confirm = true }).ConfigureAwait(true);
        await ReloadKeysCoreAsync().ConfigureAwait(true);
        ShowInfo("密钥已生成。");
    });

    /// <summary>privateKey 只出现在这一次请求参数里，不写入页面状态。</summary>
    public Task ImportKeyAsync(string purpose, string privateKey) => RunLocked(async () =>
    {
        await _rpc.InvokeAsync<SshKey>(Op.SshKeyImport, new { purpose, privateKey, confirm = true }).ConfigureAwait(true);
        await ReloadKeysCoreAsync().ConfigureAwait(true);
        ShowInfo("密钥已导入。");
    });

    public Task SetKeyStatusAsync(string id, string status) => RunLocked(async () =>
    {
        await _rpc.InvokeAsync<SshKey>(Op.SshKeySetStatus, new { id, status, confirm = true }).ConfigureAwait(true);
        await ReloadKeysCoreAsync().ConfigureAwait(true);
        ShowInfo(status == SshCode.KeyRetired ? "密钥已停用。" : "密钥已重新启用。");
    });

    public async Task<string> CopyPublicKeyAsync(string id)
    {
        await _gate.WaitAsync().ConfigureAwait(true);
        try
        {
            var result = await _rpc.InvokeAsync<SshPublicKeyResult>(Op.SshKeyPublic, new { id }).ConfigureAwait(true);
            return result?.PublicKey ?? string.Empty;
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task SaveHostAsync(string? id, string alias, string address, int port, string loginUser, string keyId) => RunLocked(async () =>
    {
        await _rpc.InvokeAsync<SshHost>(Op.SshHostSave, new
        {
            id = string.IsNullOrEmpty(id) ? null : id,
            alias,
            address,
            port,
            loginUser,
            keyId,
            confirm = true,
        }).ConfigureAwait(true);
        await ReloadHostsCoreAsync().ConfigureAwait(true);
        ShowInfo("主机已保存。");
    });

    public Task SetHostStatusAsync(string id, string status) => RunLocked(async () =>
    {
        await _rpc.InvokeAsync<SshHost>(Op.SshHostSetStatus, new { id, status, confirm = true }).ConfigureAwait(true);
        await ReloadHostsCoreAsync().ConfigureAwait(true);
        ShowInfo(status == SshCode.HostDisabled ? "主机已停用。" : "主机已重新启用。");
    });

    public Task ProbeAsync(string id) => RunLocked(async () =>
    {
        try
        {
            var result = await _rpc.InvokeAsync<SshProbeResult>(Op.SshHostProbe, new { id, confirm = true }).ConfigureAwait(true);
            await ReloadHostsCoreAsync().ConfigureAwait(true);
            if (result?.Connectivity == SshCode.ConnectivityFailed)
            {
                ShowWarning(SshText.ProbeFailedNotice);
                return;
            }
            ShowInfo("已经连上。");
        }
        catch (RpcException ex)
        {
            try
            {
                await ReloadHostsCoreAsync().ConfigureAwait(true);
            }
            catch (RpcException)
            {
                // 保留原来的检查失败。
            }
            if (ex.Code == "SSH_SSH_FAILED")
            {
                ShowWarning(SshText.ProbeFailedNotice);
                return;
            }
            ShowError(ex);
        }
    });

    /// <summary>password 只出现在这一次请求参数里。</summary>
    public Task SetPasswordAsync(string hostId, string password) => RunLocked(async () =>
    {
        await _rpc.InvokeAsync(Op.SshPasswordSet, new { hostId, password, confirm = true }).ConfigureAwait(true);
        await ReloadHostsCoreAsync().ConfigureAwait(true);
        ShowInfo("口令已保存。");
    });

    public Task ClearPasswordAsync(string hostId) => RunLocked(async () =>
    {
        await _rpc.InvokeAsync(Op.SshPasswordClear, new { hostId, confirm = true }).ConfigureAwait(true);
        await ReloadHostsCoreAsync().ConfigureAwait(true);
        ShowInfo("口令已清除。");
    });

    public Task SaveRepoAsync(string? id, string platform, string accountOrRepo, string keyId) => RunLocked(async () =>
    {
        await _rpc.InvokeAsync<SshRepoTarget>(Op.SshRepoSave, new
        {
            id = string.IsNullOrEmpty(id) ? null : id,
            platform,
            accountOrRepo,
            keyId,
            confirm = true,
        }).ConfigureAwait(true);
        await ReloadReposCoreAsync().ConfigureAwait(true);
        ShowInfo("仓库目标已保存。");
    });

    public Task CreateGrantAsync(string hostAlias, IReadOnlyList<string> ops) => RunLocked(async () =>
    {
        await _rpc.InvokeAsync<SshGrant>(Op.SshGrantCreate, new { hostAlias, ops, confirm = true }).ConfigureAwait(true);
        await ReloadGrantsCoreAsync().ConfigureAwait(true);
        ShowInfo("授权已新增。");
    });

    public Task UpdateGrantAsync(string id, IReadOnlyList<string> ops) => RunLocked(async () =>
    {
        await _rpc.InvokeAsync<SshGrant>(Op.SshGrantUpdate, new { id, ops, confirm = true }).ConfigureAwait(true);
        await ReloadGrantsCoreAsync().ConfigureAwait(true);
        ShowInfo("授权范围已保存。");
    });

    public Task SetGrantStatusAsync(string id, string status) => RunLocked(async () =>
    {
        await _rpc.InvokeAsync<SshGrant>(Op.SshGrantSetStatus, new { id, status, confirm = true }).ConfigureAwait(true);
        await ReloadGrantsCoreAsync().ConfigureAwait(true);
        ShowInfo(status == SshCode.GrantRevoked ? "授权已撤销。" : "授权已重新启用。");
    });

    public Task SaveTimeoutAsync(int confirmSec, int commandSec) => RunLocked(async () =>
    {
        var updated = await _rpc.InvokeAsync<SshSettings>(Op.SshSettingsSet, new
        {
            confirmTimeoutSec = confirmSec,
            commandTimeoutSec = commandSec,
            confirm = true,
        }).ConfigureAwait(true);
        ApplySettings(updated ?? new SshSettings { ConfirmTimeoutSec = confirmSec, CommandTimeoutSec = commandSec });
        ShowInfo("超时已保存。");
    });

    private async Task LoadCoreAsync()
    {
        Busy = true;
        ErrorText = string.Empty;
        NotifyChrome();
        string? failure = null;
        try
        {
            try
            {
                await _session.EnsureSubscribedAsync().ConfigureAwait(true);
            }
            catch (RpcException ex)
            {
                failure = SshErrorTexts.Friendly(ex);
            }

            SshSettings? settings = null;
            try
            {
                settings = await _rpc.InvokeAsync<SshSettings>(Op.SshSettingsGet).ConfigureAwait(true);
            }
            catch (RpcException ex)
            {
                failure ??= SshErrorTexts.Friendly(ex);
            }

            SshItemList<SshKey>? keys = null;
            try
            {
                keys = await _rpc.InvokeAsync<SshItemList<SshKey>>(Op.SshKeyList).ConfigureAwait(true);
            }
            catch (RpcException ex)
            {
                failure ??= SshErrorTexts.Friendly(ex);
            }

            SshItemList<SshHost>? hosts = null;
            try
            {
                hosts = await _rpc.InvokeAsync<SshItemList<SshHost>>(Op.SshHostList).ConfigureAwait(true);
            }
            catch (RpcException ex)
            {
                failure ??= SshErrorTexts.Friendly(ex);
            }

            SshItemList<SshRepoTarget>? repos = null;
            try
            {
                repos = await _rpc.InvokeAsync<SshItemList<SshRepoTarget>>(Op.SshRepoList).ConfigureAwait(true);
            }
            catch (RpcException ex)
            {
                failure ??= SshErrorTexts.Friendly(ex);
            }

            SshItemList<SshGrant>? grants = null;
            try
            {
                grants = await _rpc.InvokeAsync<SshItemList<SshGrant>>(Op.SshGrantList).ConfigureAwait(true);
            }
            catch (RpcException ex)
            {
                failure ??= SshErrorTexts.Friendly(ex);
            }

            SshItemList<SshExecutionSummary>? pending = null;
            try
            {
                pending = await _rpc.InvokeAsync<SshItemList<SshExecutionSummary>>(Op.SshExecutionListPending).ConfigureAwait(true);
            }
            catch (RpcException ex)
            {
                failure ??= SshErrorTexts.Friendly(ex);
            }

            if (settings is not null)
            {
                ApplySettings(settings);
            }
            if (keys is not null)
            {
                ApplyKeys(keys.Items);
            }
            if (hosts is not null)
            {
                ApplyHosts(hosts.Items);
            }
            if (repos is not null)
            {
                ApplyRepos(repos.Items);
            }
            if (grants is not null)
            {
                ApplyGrants(grants.Items);
            }
            if (pending is not null)
            {
                ApplyPending(pending.Items);
            }

            HasLoaded = true;
            if (failure is null)
            {
                ErrorText = string.Empty;
            }
            else
            {
                ErrorText = failure;
                InfoMessage = string.Empty;
                WarningText = string.Empty;
            }
        }
        catch (RpcException ex)
        {
            ErrorText = SshErrorTexts.Friendly(ex);
        }
        finally
        {
            Busy = false;
            NotifyChrome();
        }
    }

    private async Task ReloadKeysCoreAsync()
    {
        var keys = await _rpc.InvokeAsync<SshItemList<SshKey>>(Op.SshKeyList).ConfigureAwait(true);
        ApplyKeys(keys?.Items);
        if (Hosts.Count > 0 || _hostsLoaded)
        {
            ApplyHostKeyLabels();
        }
    }

    private async Task ReloadHostsCoreAsync()
    {
        var hosts = await _rpc.InvokeAsync<SshItemList<SshHost>>(Op.SshHostList).ConfigureAwait(true);
        ApplyHosts(hosts?.Items);
    }

    private async Task ReloadReposCoreAsync()
    {
        var repos = await _rpc.InvokeAsync<SshItemList<SshRepoTarget>>(Op.SshRepoList).ConfigureAwait(true);
        ApplyRepos(repos?.Items);
    }

    private async Task ReloadGrantsCoreAsync()
    {
        var grants = await _rpc.InvokeAsync<SshItemList<SshGrant>>(Op.SshGrantList).ConfigureAwait(true);
        ApplyGrants(grants?.Items);
    }

    private async Task ReloadPendingCoreAsync()
    {
        var pending = await _rpc.InvokeAsync<SshItemList<SshExecutionSummary>>(Op.SshExecutionListPending).ConfigureAwait(true);
        ApplyPending(pending?.Items);
    }

    private void ApplySettings(SshSettings settings)
    {
        var confirm = settings.ConfirmTimeoutSec > 0 ? settings.ConfirmTimeoutSec : 60;
        var command = settings.CommandTimeoutSec > 0 ? settings.CommandTimeoutSec : 120;
        ConfirmTimeoutSec = confirm;
        CommandTimeoutSec = command;
        _session.ConfirmTimeoutSec = confirm;
    }

    private void ApplyKeys(List<SshKey>? items)
    {
        _keys.Clear();
        if (items is not null)
        {
            _keys.AddRange(items);
        }
        _keyRows.Clear();
        foreach (var key in _keys)
        {
            _keyRows.Add(new SshKeyRow
            {
                Id = key.Id,
                Status = key.Status,
                PurposeText = SshText.Purpose(key.Purpose),
                AlgorithmText = SshText.Algorithm(key.Algorithm),
                StatusText = SshText.KeyStatus(key.Status),
                PublicKeyText = SshText.TruncatePublic(key.PublicKey),
                CreatedText = SshText.Time(key.CreatedAt),
                StatusActionText = key.Status == SshCode.KeyRetired ? "重新启用" : "停用",
            });
        }
        _keysLoaded = true;
        RebuildKeyFilter();
    }

    private void RebuildKeyFilter()
    {
        FilteredKeys.Clear();
        foreach (var row in _keyRows)
        {
            if (string.IsNullOrEmpty(_keyFilter))
            {
                FilteredKeys.Add(row);
                continue;
            }
            var key = _keys.FirstOrDefault(item => item.Id == row.Id);
            if (key is not null && key.Purpose == _keyFilter)
            {
                FilteredKeys.Add(row);
            }
        }
        OnPropertyChanged(nameof(EmptyKeysText));
        NotifyChrome();
    }

    private void ApplyHosts(List<SshHost>? items)
    {
        EnabledHosts = (items ?? new List<SshHost>()).Where(host => host.Status == SshCode.HostEnabled).ToList();
        Replace(Hosts, (items ?? new List<SshHost>()).Select(host => new SshHostRow
        {
            Id = host.Id,
            Alias = host.Alias,
            Address = host.Address,
            Port = host.Port,
            LoginUser = host.LoginUser,
            KeyId = host.KeyId,
            Status = host.Status,
            KeyText = KeyLabel(host.KeyId),
            PasswordText = SshText.PasswordPresence(host.PasswordPresence),
            StatusText = SshText.HostStatus(host.Status),
            ConnectivityText = SshText.Connectivity(host.Connectivity),
            StatusActionText = host.Status == SshCode.HostDisabled ? "重新启用" : "停用",
        }));
        _hostsLoaded = true;
        NotifyChrome();
    }

    private void ApplyHostKeyLabels()
    {
        foreach (var row in Hosts.ToList())
        {
            var index = Hosts.IndexOf(row);
            if (index < 0)
            {
                continue;
            }
            Hosts[index] = new SshHostRow
            {
                Id = row.Id,
                Alias = row.Alias,
                Address = row.Address,
                Port = row.Port,
                LoginUser = row.LoginUser,
                KeyId = row.KeyId,
                Status = row.Status,
                KeyText = KeyLabel(row.KeyId),
                PasswordText = row.PasswordText,
                StatusText = row.StatusText,
                ConnectivityText = row.ConnectivityText,
                StatusActionText = row.StatusActionText,
            };
        }
    }

    private string KeyLabel(string? keyId)
    {
        if (string.IsNullOrEmpty(keyId))
        {
            return "未命名";
        }
        var key = _keys.FirstOrDefault(item => item.Id == keyId);
        return key is null ? "未命名" : SshText.KeyPrefix(key.PublicKey);
    }

    private void ApplyRepos(List<SshRepoTarget>? items)
    {
        Replace(Repos, (items ?? new List<SshRepoTarget>()).Select(repo => new SshRepoRow
        {
            Id = repo.Id,
            Platform = repo.Platform,
            AccountOrRepo = repo.AccountOrRepo,
            KeyId = repo.KeyId,
            KeyText = KeyLabel(repo.KeyId),
        }));
        _reposLoaded = true;
        NotifyChrome();
    }

    private void ApplyGrants(List<SshGrant>? items)
    {
        Replace(Grants, (items ?? new List<SshGrant>()).Select(grant => new SshGrantRow
        {
            Id = grant.Id,
            HostAlias = grant.HostAlias,
            Ops = grant.Ops ?? new List<string>(),
            OpsText = SshText.Ops(grant.Ops),
            Status = grant.Status,
            StatusText = SshText.GrantStatus(grant.Status),
            StatusActionText = grant.Status == SshCode.GrantRevoked ? "重新启用" : "撤销",
        }));
        _grantsLoaded = true;
        NotifyChrome();
    }

    private void ApplyPending(List<SshExecutionSummary>? items)
    {
        var timeout = _session.ConfirmTimeoutSec;
        Replace(Pending, (items ?? new List<SshExecutionSummary>()).Select(item => new SshPendingRow
        {
            Id = item.Id,
            Alias = item.HostAlias,
            OpText = SshText.Op(item.Op),
            CommandOrPath = Blank(SshText.CommandOrPath(item.Op, item.Command, item.LocalPath, item.RemotePath)),
            DeadlineText = SshText.DeadlineText(item.Deadline, item.CreatedAt, timeout),
        }));
        _pendingLoaded = true;
        NotifyChrome();
    }

    private static string Blank(string text) => string.IsNullOrWhiteSpace(text) ? "—" : text;

    private async Task RunLocked(Func<Task> action)
    {
        await _gate.WaitAsync().ConfigureAwait(true);
        try
        {
            await action().ConfigureAwait(true);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void OnPendingChanged(object? sender, EventArgs e) => RunOnUi(async () =>
    {
        if (!await _gate.WaitAsync(0).ConfigureAwait(true))
        {
            return;
        }
        try
        {
            await ReloadPendingCoreAsync().ConfigureAwait(true);
            await ReloadHostsCoreAsync().ConfigureAwait(true);
        }
        catch (RpcException ex)
        {
            ShowError(ex);
        }
        finally
        {
            _gate.Release();
        }
    });

    private void OnNotice(object? sender, SshNoticeEventArgs e)
    {
        if (e.Message == SshText.TimeoutNotice)
        {
            ShowWarning(e.Message);
            return;
        }
        ShowInfo(e.Message);
    }

    private void OnConnection(object? sender, RpcConnectionEventArgs e)
    {
        if (e.State != RpcConnectionState.Connected || !HasLoaded)
        {
            return;
        }
        RunOnUi(async () =>
        {
            if (!await _gate.WaitAsync(0).ConfigureAwait(true))
            {
                return;
            }
            try
            {
                await LoadCoreAsync().ConfigureAwait(true);
            }
            finally
            {
                _gate.Release();
            }
        });
    }

    private void ShowWarning(string message)
    {
        WarningText = message;
        ErrorText = string.Empty;
        InfoMessage = string.Empty;
        NotifyChrome();
    }

    private void NotifyChrome()
    {
        OnPropertyChanged(nameof(HasInfoMessage));
        OnPropertyChanged(nameof(HasWarning));
        OnPropertyChanged(nameof(LoadingVisibility));
        OnPropertyChanged(nameof(RetryVisibility));
        OnPropertyChanged(nameof(InfoVisibility));
        OnPropertyChanged(nameof(WarningVisibility));
        OnPropertyChanged(nameof(EmptyKeysVisibility));
        OnPropertyChanged(nameof(EmptyHostsVisibility));
        OnPropertyChanged(nameof(EmptyReposVisibility));
        OnPropertyChanged(nameof(EmptyGrantsVisibility));
        OnPropertyChanged(nameof(EmptyPendingVisibility));
        OnPropertyChanged(nameof(KeyHeaderVisibility));
        OnPropertyChanged(nameof(HostHeaderVisibility));
        OnPropertyChanged(nameof(RepoHeaderVisibility));
        OnPropertyChanged(nameof(GrantHeaderVisibility));
        OnPropertyChanged(nameof(PendingHeaderVisibility));
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    private static void RunOnUi(Func<Task> work)
    {
        var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        if (queue is not null && queue.HasThreadAccess)
        {
            _ = work();
            return;
        }
        var windowQueue = App.Current?.MainWindow?.DispatcherQueue;
        windowQueue?.TryEnqueue(() => { _ = work(); });
    }
}

public sealed class SshKeyRow
{
    public string Id { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string PurposeText { get; init; } = string.Empty;
    public string AlgorithmText { get; init; } = string.Empty;
    public string StatusText { get; init; } = string.Empty;
    public string PublicKeyText { get; init; } = string.Empty;
    public string CreatedText { get; init; } = string.Empty;
    public string StatusActionText { get; init; } = string.Empty;
    public string Mark => SshMark.Of(PurposeText);
    public string DetailText => AlgorithmText + " · " + StatusText;
}

public sealed class SshHostRow
{
    public string Id { get; init; } = string.Empty;
    public string Alias { get; init; } = string.Empty;
    public string Address { get; init; } = string.Empty;
    public int Port { get; init; }
    public string PortText => Port > 0 ? Port.ToString() : "22";
    public string LoginUser { get; init; } = string.Empty;
    public string KeyId { get; init; } = string.Empty;
    public string KeyText { get; init; } = string.Empty;
    public string PasswordText { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string StatusText { get; init; } = string.Empty;
    public string ConnectivityText { get; init; } = string.Empty;
    public string StatusActionText { get; init; } = string.Empty;
    public string Mark => SshMark.Of(Alias);
    public string EndpointText => string.IsNullOrEmpty(LoginUser) ? Address + ":" + PortText : LoginUser + "@" + Address + ":" + PortText;
    public string MetaText => "密钥 " + KeyText + " · 口令" + PasswordText;
    public string StateText => StatusText + " · 连通 " + ConnectivityText;
}

public sealed class SshRepoRow
{
    public string Id { get; init; } = string.Empty;
    public string Platform { get; init; } = string.Empty;
    public string AccountOrRepo { get; init; } = string.Empty;
    public string KeyId { get; init; } = string.Empty;
    public string KeyText { get; init; } = string.Empty;
    public string Mark => SshMark.Of(Platform);
    public string MetaText => "密钥 " + KeyText;
}

public sealed class SshGrantRow
{
    public string Id { get; init; } = string.Empty;
    public string HostAlias { get; init; } = string.Empty;
    public string OpsText { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string StatusText { get; init; } = string.Empty;
    public string StatusActionText { get; init; } = string.Empty;
    public IReadOnlyList<string> Ops { get; init; } = new List<string>();
    public string Mark => SshMark.Of(HostAlias);
}

public sealed class SshPendingRow
{
    public string Id { get; init; } = string.Empty;
    public string Alias { get; init; } = string.Empty;
    public string OpText { get; init; } = string.Empty;
    public string CommandOrPath { get; init; } = string.Empty;
    public string DeadlineText { get; init; } = string.Empty;
    public string Mark => SshMark.Of(Alias);
}

internal static class SshMark
{
    public static string Of(string text) => string.IsNullOrEmpty(text) ? "·" : text.Substring(0, 1);
}
