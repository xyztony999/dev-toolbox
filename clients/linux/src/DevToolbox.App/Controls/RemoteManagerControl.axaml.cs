using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Controls;

/// <summary>RemoteManager 内嵌区（D4 §9）。</summary>
public sealed partial class RemoteManagerControl : UserControl
{
    public RemoteManagerViewModel VM { get; } = new();

    public RemoteManagerControl()
    {
        InitializeComponent();
        // 内嵌控件自持 VM/属性：XAML 绑定自身成员，必须自设 DataContext
        // （否则继承页面 DataContext，绑定全部失效——GUI 冒烟实测）
        DataContext = this;
    }

    private async void OnReloadClick(object sender, RoutedEventArgs e)
        => await VM.LoadAsync();

    private void OnAddClick(object sender, RoutedEventArgs e) => VM.OpenAdd();

    private void OnSetUrlClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is RemoteRow remote)
        {
            VM.OpenSetUrl(remote);
        }
    }

    private void OnRenameClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is RemoteRow remote)
        {
            VM.OpenRename(remote);
        }
    }

    private void OnMirrorClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is RemoteRow remote)
        {
            VM.OpenMirror(remote);
        }
    }

    private async void OnUnmirrorClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is RemoteRow remote)
        {
            await VM.UnmirrorAsync(remote);
        }
    }

    private async void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is RemoteRow remote)
        {
            await VM.RemoveAsync(remote);
        }
    }

    private async void OnSubmitClick(object sender, RoutedEventArgs e)
        => await VM.SubmitDialogAsync();

    private void OnCancelDialogClick(object sender, RoutedEventArgs e) => VM.CancelDialog();

    private async void OnReloadCredentialsClick(object sender, RoutedEventArgs e)
        => await VM.RefreshCredentialsCommand.ExecuteAsync(null);

    /// <summary>
    /// 写入凭据（D4 §9 credentialSet，confirm:true）：PasswordBox 一次性取值，处理即清零
    /// （成功与失败都清空，原文不回显）。结果反馈走 VM 既有 InfoBar 通道：
    /// 成功 InfoMessage「凭据已写入 helper」，失败 ErrorText（RunExclusiveAsync 归一）。
    /// </summary>
    private async void OnCredentialSetClick(object sender, RoutedEventArgs e)
    {
        var token = VM.TokenInput ?? string.Empty;
        if (string.IsNullOrEmpty(token))
        {
            VM.ErrorText = "还没有粘贴访问令牌。先在上方粘贴令牌，再点「写入 helper」。";
            return;
        }
        try
        {
            await VM.CredentialSetAsync(token);
        }
        finally
        {
            VM.TokenInput = string.Empty;
        }
    }

    private async void OnCredentialLoginClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is string host)
        {
            await VM.CredentialLoginCommand.ExecuteAsync(host);
        }
    }

    private async void OnCredentialRemoveClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is CredentialRow entry)
        {
            await VM.CredentialRemoveAsync(entry);
        }
    }
}
