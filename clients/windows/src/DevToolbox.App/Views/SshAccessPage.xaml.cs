using DevToolbox.App.Dialogs;
using DevToolbox.App.Services;
using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace DevToolbox.App.Views;

/// <summary>远程访问页：五个页签加页底超时。确认窗由 SshConfirmSession 负责。</summary>
public sealed partial class SshAccessPage : Page
{
    public SshAccessViewModel VM { get; } = new();

    public SshAccessPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += (_, _) => VM.Detach();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        VM.Attach();
        await VM.LoadAsync();
    }

    private async void OnRetryClick(object sender, RoutedEventArgs e) => await VM.LoadAsync();

    private void OnKeyFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        var tag = ((sender as ComboBox)?.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
        VM.SetKeyFilter(tag);
    }

    private async void OnGenerateClick(object sender, RoutedEventArgs e) => await SshDialogs.ShowGenerateAsync(VM);

    private async void OnImportClick(object sender, RoutedEventArgs e) => await SshDialogs.ShowImportAsync(VM);

    private async void OnCopyKeyClick(object sender, RoutedEventArgs e)
    {
        var id = TagOf(sender);
        if (string.IsNullOrEmpty(id))
        {
            return;
        }
        try
        {
            var publicKey = await VM.CopyPublicKeyAsync(id);
            if (string.IsNullOrWhiteSpace(publicKey))
            {
                VM.ShowError(new RpcException("SSH_KEY_NOT_FOUND", "找不到这把密钥的公钥。"));
                return;
            }
            var package = new DataPackage();
            package.SetText(publicKey);
            Clipboard.SetContent(package);
            Clipboard.Flush();
            VM.ShowInfo("公钥已复制。");
        }
        catch (RpcException ex)
        {
            VM.ShowError(ex);
        }
        catch (Exception)
        {
            VM.ShowError(new RpcException(string.Empty, "没能复制公钥。再试一次。"));
        }
    }

    private async void OnKeyStatusClick(object sender, RoutedEventArgs e)
    {
        var row = VM.FindKey(TagOf(sender));
        if (row is null)
        {
            return;
        }
        var retire = row.Status != SshCode.KeyRetired;
        var result = await DialogService.ConfirmAsync(
            retire ? "停用密钥" : "重新启用密钥",
            retire
                ? "停用后，新的主机和仓库目标不能再选这把密钥。"
                : "重新启用后，新的主机和仓库目标可以再选这把密钥。",
            retire ? "停用" : "重新启用");
        if (result != ContentDialogResult.Primary)
        {
            return;
        }
        try
        {
            await VM.SetKeyStatusAsync(row.Id, retire ? SshCode.KeyRetired : SshCode.KeyActive);
        }
        catch (RpcException ex)
        {
            VM.ShowError(ex);
        }
    }

    private async void OnAddHostClick(object sender, RoutedEventArgs e) => await SshDialogs.ShowHostAsync(VM, null);

    private async void OnEditHostClick(object sender, RoutedEventArgs e)
    {
        var row = VM.FindHost(TagOf(sender));
        if (row is not null)
        {
            await SshDialogs.ShowHostAsync(VM, row);
        }
    }

    private async void OnPasswordClick(object sender, RoutedEventArgs e)
    {
        var row = VM.FindHost(TagOf(sender));
        if (row is not null)
        {
            await SshDialogs.ShowPasswordAsync(VM, row);
        }
    }

    private async void OnClearPasswordClick(object sender, RoutedEventArgs e)
    {
        var row = VM.FindHost(TagOf(sender));
        if (row is null)
        {
            return;
        }
        var result = await DialogService.ConfirmAsync(
            "清除口令",
            $"清除后，「{row.Alias}」不再使用封存的口令。",
            "清除口令");
        if (result != ContentDialogResult.Primary)
        {
            return;
        }
        try
        {
            await VM.ClearPasswordAsync(row.Id);
        }
        catch (RpcException ex)
        {
            VM.ShowError(ex);
        }
    }

    private async void OnProbeClick(object sender, RoutedEventArgs e)
    {
        var row = VM.FindHost(TagOf(sender));
        if (row is null)
        {
            return;
        }
        var result = await DialogService.ConfirmAsync(
            "检查连通",
            $"现在检查「{row.Alias}」能不能连上？",
            "检查");
        if (result != ContentDialogResult.Primary)
        {
            return;
        }
        await VM.ProbeAsync(row.Id);
    }

    private async void OnHostStatusClick(object sender, RoutedEventArgs e)
    {
        var row = VM.FindHost(TagOf(sender));
        if (row is null)
        {
            return;
        }
        var disable = row.Status != SshCode.HostDisabled;
        var result = await DialogService.ConfirmAsync(
            disable ? "停用主机" : "重新启用主机",
            disable
                ? "停用后，不能再为它新增授权，已有授权上的新操作也会被拒绝。"
                : "重新启用后，可以再为它新增授权。",
            disable ? "停用" : "重新启用");
        if (result != ContentDialogResult.Primary)
        {
            return;
        }
        try
        {
            await VM.SetHostStatusAsync(row.Id, disable ? SshCode.HostDisabled : SshCode.HostEnabled);
        }
        catch (RpcException ex)
        {
            VM.ShowError(ex);
        }
    }

    private async void OnAddRepoClick(object sender, RoutedEventArgs e) => await SshDialogs.ShowRepoAsync(VM, null);

    private async void OnEditRepoClick(object sender, RoutedEventArgs e)
    {
        var row = VM.FindRepo(TagOf(sender));
        if (row is not null)
        {
            await SshDialogs.ShowRepoAsync(VM, row);
        }
    }

    private async void OnAddGrantClick(object sender, RoutedEventArgs e) => await SshDialogs.ShowGrantAsync(VM, null);

    private async void OnEditGrantClick(object sender, RoutedEventArgs e)
    {
        var row = VM.FindGrant(TagOf(sender));
        if (row is not null)
        {
            await SshDialogs.ShowGrantAsync(VM, row);
        }
    }

    private async void OnGrantStatusClick(object sender, RoutedEventArgs e)
    {
        var row = VM.FindGrant(TagOf(sender));
        if (row is null)
        {
            return;
        }
        var revoke = row.Status != SshCode.GrantRevoked;
        var result = await DialogService.ConfirmAsync(
            revoke ? "撤销授权" : "重新启用授权",
            revoke
                ? "撤销后，代理不能再对这台主机做这些操作。"
                : "重新启用后，原来允许的操作恢复生效。范围不变。",
            revoke ? "撤销" : "重新启用");
        if (result != ContentDialogResult.Primary)
        {
            return;
        }
        try
        {
            await VM.SetGrantStatusAsync(row.Id, revoke ? SshCode.GrantRevoked : SshCode.GrantActive);
        }
        catch (RpcException ex)
        {
            VM.ShowError(ex);
        }
    }

    private async void OnAllowClick(object sender, RoutedEventArgs e) => await DecideAsync(TagOf(sender), accept: true);

    private async void OnRejectClick(object sender, RoutedEventArgs e) => await DecideAsync(TagOf(sender), accept: false);

    private async Task DecideAsync(string? id, bool accept)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }
        try
        {
            if (accept)
            {
                await SshConfirmSession.Instance.AllowAsync(id);
            }
            else
            {
                await SshConfirmSession.Instance.RejectAsync(id);
            }
        }
        catch (RpcException ex)
        {
            VM.ShowError(ex);
        }
    }

    private async void OnSaveTimeoutClick(object sender, RoutedEventArgs e)
    {
        var confirm = ConfirmTimeoutBox.Value;
        var command = CommandTimeoutBox.Value;
        if (double.IsNaN(confirm) || double.IsNaN(command) || confirm != Math.Truncate(confirm) || command != Math.Truncate(command))
        {
            VM.ShowError(new RpcException("SSH_INVALID_REQUEST", "请填写整数。超时按整秒计。"));
            return;
        }
        var confirmSec = (int)confirm;
        var commandSec = (int)command;
        var result = await DialogService.ConfirmAsync(
            "保存超时",
            $"确认等待改为 {confirmSec} 秒，命令上限改为 {commandSec} 秒。",
            "保存超时");
        if (result != ContentDialogResult.Primary)
        {
            return;
        }
        try
        {
            await VM.SaveTimeoutAsync(confirmSec, commandSec);
        }
        catch (RpcException ex)
        {
            VM.ShowError(ex);
        }
    }

    private static string? TagOf(object sender) => (sender as FrameworkElement)?.Tag as string;
}
