using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using DevToolbox.App.Services;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 远程页（PageSpec ssh-access）：密钥 / 主机 / 仓库 / 授权 / 待确认。
/// 会改数据或会连出本机的动作先经对话框确认，再带 confirm:true。
/// 允许或拒绝代执行只调 ssh.execution.confirm，不调用 start / wait。
/// </summary>
public sealed partial class SshAccessViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;
    private bool _attached;
    private int _loadedConfirmTimeout = 60;

    public ObservableCollection<SshKey> Keys { get; } = new();
    public ObservableCollection<SshKey> VisibleKeys { get; } = new();
    public ObservableCollection<SshHost> Hosts { get; } = new();
    public ObservableCollection<SshRepo> Repos { get; } = new();
    public ObservableCollection<SshGrant> Grants { get; } = new();
    public ObservableCollection<SshExecutionSummary> Pending { get; } = new();

    [ObservableProperty]
    private string _purposeFilter = string.Empty;

    [ObservableProperty]
    private string _confirmTimeoutText = "60";

    [ObservableProperty]
    private string _commandTimeoutText = "120";

    [ObservableProperty]
    private string _infoMessage = string.Empty;

    [ObservableProperty]
    private string _warningText = string.Empty;

    public bool HasInfoMessage => !string.IsNullOrWhiteSpace(InfoMessage);
    public bool HasWarning => !string.IsNullOrWhiteSpace(WarningText);
    public bool ShowKeyEmptyAll => !HasError && VisibleKeys.Count == 0 && string.IsNullOrEmpty(PurposeFilter);
    public bool ShowKeyEmptyFilter => !HasError && VisibleKeys.Count == 0 && !string.IsNullOrEmpty(PurposeFilter);
    public bool ShowHostEmpty => !HasError && Hosts.Count == 0;
    public bool ShowRepoEmpty => !HasError && Repos.Count == 0;
    public bool ShowGrantEmpty => !HasError && Grants.Count == 0;
    public bool ShowPendingEmpty => !HasError && Pending.Count == 0;

    public IReadOnlyList<SshKeyChoice> HostKeyChoices => Choices(SshText.PurposeHost);
    public IReadOnlyList<SshKeyChoice> RepoKeyChoices => Choices(SshText.PurposeRepo);

    public IReadOnlyList<string> EnabledHostAliases =>
        Hosts.Where(host => host.Status == SshText.HostEnabled).Select(host => host.Alias).ToList();

    partial void OnPurposeFilterChanged(string value) => RebuildVisibleKeys();

    partial void OnInfoMessageChanged(string value) => OnPropertyChanged(nameof(HasInfoMessage));

    partial void OnWarningTextChanged(string value) => OnPropertyChanged(nameof(HasWarning));

    public async Task EnterAsync()
    {
        Attach();
        await LoadAsync();
        try
        {
            await SshDesktopSession.EnsureAsync();
            if (!HasError)
            {
                SshDesktopSession.Sync(Pending.ToList(), _loadedConfirmTimeout);
            }
        }
        catch (RpcException ex)
        {
            SetError(SshErrorTexts.Friendly(ex));
        }
    }

    public void Leave()
    {
        if (!_attached)
        {
            return;
        }
        _attached = false;
        SshDesktopSession.PendingUpdated -= OnPendingUpdated;
        SshDesktopSession.Failed -= OnSessionFailed;
        SshDesktopSession.Notice -= OnSessionNotice;
    }

    public Task LoadAsync() => RunSshAsync(async () =>
    {
        var settings = await _rpc.InvokeAsync<SshSettings>(Op.SshSettingsGet);
        var keys = await _rpc.InvokeAsync<SshListResult<SshKey>>(Op.SshKeyList);
        var hosts = await _rpc.InvokeAsync<SshListResult<SshHost>>(Op.SshHostList);
        var repos = await _rpc.InvokeAsync<SshListResult<SshRepo>>(Op.SshRepoList);
        var grants = await _rpc.InvokeAsync<SshListResult<SshGrant>>(Op.SshGrantList);
        var pending = await _rpc.InvokeAsync<SshListResult<SshExecutionSummary>>(Op.SshExecutionListPending);
        ApplySettings(settings);
        ApplyKeys(keys?.Items);
        ApplyHosts(hosts?.Items);
        ApplyRepos(repos?.Items);
        ApplyGrants(grants?.Items);
        ApplyPending(pending?.Items);
    });

    public Task GenerateKeyAsync(string purpose, string algorithm) => RunSshAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.SshKeyGenerate, new { purpose, algorithm, confirm = true });
        await ReloadKeysAsync();
    });

    public Task ImportKeyAsync(string purpose, string privateKey) => RunSshAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.SshKeyImport, new { purpose, privateKey, confirm = true });
        await ReloadKeysAsync();
    });

    public async Task SetKeyStatusAsync(SshKey key)
    {
        var retiring = key.Status != SshText.KeyRetired;
        var confirm = await DialogService.ConfirmAsync(
            retiring ? "停用密钥" : "重新启用",
            retiring
                ? "停用后，新的主机和仓库目标不能再选这把密钥。"
                : "重新启用后，新的主机和仓库目标可以再选这把密钥。",
            retiring ? "停用" : "重新启用");
        if (confirm != ConfirmResult.Primary)
        {
            return;
        }
        await RunSshAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.SshKeySetStatus, new
            {
                id = key.Id,
                status = retiring ? SshText.KeyRetired : SshText.KeyActive,
                confirm = true,
            });
            await ReloadKeysAsync();
        });
    }

    public Task CopyPublicKeyAsync(SshKey key) => RunSshAsync(async () =>
    {
        var result = await _rpc.InvokeAsync<SshPublicKeyResult>(Op.SshKeyPublic, new { id = key.Id });
        var text = result?.PublicKey ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            SetError("没有公钥可以复制。");
            return;
        }
        var copied = false;
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var clipboard = WindowHost.Owner?.Clipboard;
            if (clipboard is null)
            {
                return;
            }
            await clipboard.SetTextAsync(text);
            copied = true;
        });
        if (!copied)
        {
            SetError("没有写入剪贴板。");
            return;
        }
        InfoMessage = "公钥已复制。";
    });

    public Task SaveHostAsync(string? id, string alias, string address, int port, string loginUser, string keyId)
        => RunSshAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.SshHostSave, new
            {
                id,
                alias,
                address,
                port,
                loginUser,
                keyId,
                confirm = true,
            });
            await ReloadHostsAsync();
        });

    public async Task SetHostStatusAsync(SshHost host)
    {
        var disabling = host.Status != SshText.HostDisabled;
        var confirm = await DialogService.ConfirmAsync(
            disabling ? "停用主机" : "重新启用",
            disabling ? $"停用后，不能再给「{host.Alias}」新建授权。" : $"重新启用主机「{host.Alias}」。",
            disabling ? "停用" : "重新启用");
        if (confirm != ConfirmResult.Primary)
        {
            return;
        }
        await RunSshAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.SshHostSetStatus, new
            {
                id = host.Id,
                status = disabling ? SshText.HostDisabled : SshText.HostEnabled,
                confirm = true,
            });
            await ReloadHostsAsync();
        });
    }

    public Task SetPasswordAsync(string hostId, string password) => RunSshAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.SshPasswordSet, new { hostId, password, confirm = true });
        await ReloadHostsAsync();
    });

    public Task ClearPasswordAsync(string hostId) => RunSshAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.SshPasswordClear, new { hostId, confirm = true });
        await ReloadHostsAsync();
    });

    public async Task ProbeAsync(SshHost host)
    {
        var confirm = await DialogService.ConfirmAsync(
            "检查连通",
            $"现在检查「{host.Alias}」能不能连上？",
            "检查");
        if (confirm != ConfirmResult.Primary)
        {
            return;
        }
        await RunSshAsync(async () =>
        {
            try
            {
                var result = await _rpc.InvokeAsync<SshProbeResult>(Op.SshHostProbe, new { id = host.Id, confirm = true });
                await ReloadHostsAsync();
                if (result?.Connectivity == "failed")
                {
                    WarningText = "没有连上。";
                }
            }
            catch (RpcException ex) when (IsCode(ex, "SSH_SSH_FAILED") || IsCode(ex, "SSH_SSH_CLIENT_MISSING"))
            {
                try
                {
                    await ReloadHostsAsync();
                }
                catch (RpcException)
                {
                    // 保留这次连通失败的说明
                }
                WarningText = SshErrorTexts.Friendly(ex);
            }
        });
    }

    public Task SaveRepoAsync(string? id, string platform, string accountOrRepo, string keyId)
        => RunSshAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.SshRepoSave, new
            {
                id,
                platform,
                accountOrRepo,
                keyId,
                confirm = true,
            });
            await ReloadReposAsync();
        });

    public Task CreateGrantAsync(string hostAlias, IReadOnlyList<string> ops) => RunSshAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.SshGrantCreate, new { hostAlias, ops, confirm = true });
        await ReloadGrantsAsync();
    });

    public Task UpdateGrantAsync(string id, IReadOnlyList<string> ops) => RunSshAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.SshGrantUpdate, new { id, ops, confirm = true });
        await ReloadGrantsAsync();
    });

    public async Task SetGrantStatusAsync(SshGrant grant)
    {
        var revoking = grant.Status != SshText.GrantRevoked;
        var confirm = await DialogService.ConfirmAsync(
            revoking ? "撤销授权" : "重新启用",
            revoking ? $"撤销后，代理不能再按这条授权操作「{grant.HostAlias}」。" : $"重新启用对「{grant.HostAlias}」的授权。",
            revoking ? "撤销" : "重新启用");
        if (confirm != ConfirmResult.Primary)
        {
            return;
        }
        await RunSshAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.SshGrantSetStatus, new
            {
                id = grant.Id,
                status = revoking ? SshText.GrantRevoked : SshText.GrantActive,
                confirm = true,
            });
            await ReloadGrantsAsync();
        });
    }

    public Task DecideAsync(string id, bool accept) => SshDesktopSession.DecideAsync(id, accept);

    public async Task SaveTimeoutsAsync()
    {
        if (!int.TryParse(ConfirmTimeoutText.Trim(), out var confirmTimeout) ||
            !int.TryParse(CommandTimeoutText.Trim(), out var commandTimeout))
        {
            SetError("确认等待和命令上限都要是整数。");
            return;
        }
        var confirm = await DialogService.ConfirmAsync(
            "保存超时",
            $"确认等待 {confirmTimeout} 秒，命令上限 {commandTimeout} 秒。",
            "保存超时");
        if (confirm != ConfirmResult.Primary)
        {
            return;
        }
        await RunSshAsync(async () =>
        {
            await _rpc.InvokeAsync(Op.SshSettingsSet, new
            {
                confirmTimeoutSec = confirmTimeout,
                commandTimeoutSec = commandTimeout,
                confirm = true,
            });
            _loadedConfirmTimeout = confirmTimeout;
            ConfirmTimeoutText = confirmTimeout.ToString();
            CommandTimeoutText = commandTimeout.ToString();
        });
    }

    private void Attach()
    {
        if (_attached)
        {
            return;
        }
        _attached = true;
        SshDesktopSession.PendingUpdated += OnPendingUpdated;
        SshDesktopSession.Failed += OnSessionFailed;
        SshDesktopSession.Notice += OnSessionNotice;
    }

    private void OnPendingUpdated(IReadOnlyList<SshExecutionSummary> items)
    {
        ApplyPending(items);
        _ = ReloadHostsQuietlyAsync();
    }

    private void OnSessionFailed(string message) => SetError(message);

    private void OnSessionNotice(string message) => WarningText = message;

    private async Task ReloadKeysAsync()
    {
        var keys = await _rpc.InvokeAsync<SshListResult<SshKey>>(Op.SshKeyList);
        ApplyKeys(keys?.Items);
        StampReferences();
    }

    private async Task ReloadHostsAsync()
    {
        var hosts = await _rpc.InvokeAsync<SshListResult<SshHost>>(Op.SshHostList);
        ApplyHosts(hosts?.Items);
    }

    private async Task ReloadReposAsync()
    {
        var repos = await _rpc.InvokeAsync<SshListResult<SshRepo>>(Op.SshRepoList);
        ApplyRepos(repos?.Items);
    }

    private async Task ReloadGrantsAsync()
    {
        var grants = await _rpc.InvokeAsync<SshListResult<SshGrant>>(Op.SshGrantList);
        ApplyGrants(grants?.Items);
    }

    private async Task ReloadHostsQuietlyAsync()
    {
        try
        {
            await ReloadHostsAsync();
        }
        catch (RpcException ex)
        {
            SetError(SshErrorTexts.Friendly(ex));
        }
    }

    private void ApplySettings(SshSettings? settings)
    {
        _loadedConfirmTimeout = settings is { ConfirmTimeoutSec: > 0 } ? settings.ConfirmTimeoutSec : 60;
        var command = settings is { CommandTimeoutSec: > 0 } ? settings.CommandTimeoutSec : 120;
        ConfirmTimeoutText = _loadedConfirmTimeout.ToString();
        CommandTimeoutText = command.ToString();
    }

    private void ApplyKeys(List<SshKey>? items)
    {
        Replace(Keys, items);
        RebuildVisibleKeys();
        StampReferences();
        OnPropertyChanged(nameof(HostKeyChoices));
        OnPropertyChanged(nameof(RepoKeyChoices));
    }

    private void ApplyHosts(List<SshHost>? items)
    {
        var list = items ?? new List<SshHost>();
        StampHosts(list);
        Replace(Hosts, list);
        OnPropertyChanged(nameof(ShowHostEmpty));
        OnPropertyChanged(nameof(EnabledHostAliases));
    }

    private void ApplyRepos(List<SshRepo>? items)
    {
        var list = items ?? new List<SshRepo>();
        StampRepos(list);
        Replace(Repos, list);
        OnPropertyChanged(nameof(ShowRepoEmpty));
    }

    private void ApplyGrants(List<SshGrant>? items)
    {
        Replace(Grants, items);
        OnPropertyChanged(nameof(ShowGrantEmpty));
    }

    private void ApplyPending(IReadOnlyList<SshExecutionSummary>? items)
    {
        var list = items?.ToList() ?? new List<SshExecutionSummary>();
        foreach (var item in list)
        {
            item.DeadlineText = SshText.FormatDeadline(item.Deadline, item.CreatedAt, _loadedConfirmTimeout);
        }
        Replace(Pending, list);
        OnPropertyChanged(nameof(ShowPendingEmpty));
    }

    private void RebuildVisibleKeys()
    {
        var filtered = string.IsNullOrEmpty(PurposeFilter)
            ? Keys.ToList()
            : Keys.Where(key => key.Purpose == PurposeFilter).ToList();
        Replace(VisibleKeys, filtered);
        OnPropertyChanged(nameof(ShowKeyEmptyAll));
        OnPropertyChanged(nameof(ShowKeyEmptyFilter));
    }

    private void StampReferences()
    {
        StampHosts(Hosts);
        StampRepos(Repos);
    }

    private void StampHosts(IEnumerable<SshHost> hosts)
    {
        foreach (var host in hosts)
        {
            host.KeyLabel = LabelFor(host.KeyId);
        }
    }

    private void StampRepos(IEnumerable<SshRepo> repos)
    {
        foreach (var repo in repos)
        {
            repo.KeyLabel = LabelFor(repo.KeyId);
        }
    }

    private string LabelFor(string? keyId)
    {
        var key = Keys.FirstOrDefault(item => item.Id == keyId);
        return SshText.KeyLabel(key?.PublicKey);
    }

    private IReadOnlyList<SshKeyChoice> Choices(string purpose) =>
        Keys.Where(key => key.Purpose == purpose && key.Status == SshText.KeyActive)
            .Select(key => new SshKeyChoice(key.Id, SshText.KeyLabel(key.PublicKey)))
            .ToList();

    private async Task RunSshAsync(Func<Task> action)
    {
        if (Busy)
        {
            return;
        }
        Busy = true;
        ErrorText = string.Empty;
        InfoMessage = string.Empty;
        WarningText = string.Empty;
        try
        {
            await action();
        }
        catch (RpcException ex)
        {
            SetError(SshErrorTexts.Friendly(ex));
        }
        catch (Exception ex)
        {
            SetError(ex.Message);
        }
        finally
        {
            Busy = false;
            NotifyEmpties();
        }
    }

    private void SetError(string message)
    {
        ErrorText = message;
        NotifyEmpties();
    }

    private void NotifyEmpties()
    {
        OnPropertyChanged(nameof(ShowKeyEmptyAll));
        OnPropertyChanged(nameof(ShowKeyEmptyFilter));
        OnPropertyChanged(nameof(ShowHostEmpty));
        OnPropertyChanged(nameof(ShowRepoEmpty));
        OnPropertyChanged(nameof(ShowGrantEmpty));
        OnPropertyChanged(nameof(ShowPendingEmpty));
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T>? items)
    {
        target.Clear();
        if (items is null)
        {
            return;
        }
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    private static bool IsCode(RpcException ex, string code)
        => string.Equals(ex.Code, code, StringComparison.Ordinal)
           || (ex.Message?.Contains(code, StringComparison.Ordinal) ?? false);
}

internal static class SshErrorTexts
{
    public static string Friendly(RpcException ex)
    {
        if (Is(ex, "SSH_NO_DESKTOP"))
        {
            return "没有打开的桌面，这次操作已拒绝。";
        }
        if (Is(ex, "SSH_EXECUTION_TIMEOUT"))
        {
            return "确认超时，这次操作没有执行。";
        }
        if (Is(ex, "SSH_HOST_ALIAS_TAKEN"))
        {
            return "这个别名已经用过了，换一个。";
        }
        if (Is(ex, "SSH_KEY_RETIRED"))
        {
            return "这把密钥已停用。先启用，或改选另一把。";
        }
        if (Is(ex, "SSH_SSH_CLIENT_MISSING"))
        {
            return "本机没有可用的 SSH 客户端。";
        }
        if (Is(ex, "SSH_PAYLOAD_TOO_LARGE"))
        {
            return "这次下载超过 4MB，没有传回。";
        }
        if (Is(ex, "CONFIRMATION_REQUIRED"))
        {
            return "这次还没有确认，什么都没改。";
        }
        if (Is(ex, "SSH_SSH_FAILED"))
        {
            return "没有连上。";
        }
        if (Is(ex, "SSH_KEY_ENCRYPTED"))
        {
            return "这把私钥有口令，这里不能导入。先去掉口令，再选文件或粘贴。";
        }
        if (Is(ex, "SSH_KEY_PUBLIC_FILE"))
        {
            return "选到的是公钥。请改选私钥文件，通常没有 .pub。";
        }
        if (Is(ex, "SSH_KEY_UNSUPPORTED"))
        {
            return "这是 PuTTY 的 ppk 文件。请先转成 OpenSSH 私钥再导入。";
        }
        if (Is(ex, "SSH_INVALID_REQUEST"))
        {
            return "认不出这把私钥。请选 OpenSSH 或 PEM 私钥，或把文本粘贴进来。";
        }
        return string.IsNullOrWhiteSpace(ex.Message) ? ex.Code : ex.Message;
    }

    private static bool Is(RpcException ex, string code)
        => string.Equals(ex.Code, code, StringComparison.Ordinal)
           || (ex.Message?.Contains(code, StringComparison.Ordinal) ?? false);
}
