using Avalonia.Controls;
using Avalonia.Interactivity;
using DevToolbox.App.Dialogs;
using DevToolbox.App.Services;
using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;

namespace DevToolbox.App.Views;

/// <summary>远程页。表单和确认都用独立 Window，不嵌套 ContentDialog。</summary>
public sealed partial class SshAccessPage : UserControl
{
    public SshAccessViewModel VM { get; } = new();

    public SshAccessPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await VM.EnterAsync();
        Unloaded += (_, _) => VM.Leave();
    }

    private Window OwnerWindow => WindowHost.Owner ?? (Window)VisualRoot!;

    private async void OnRetryClick(object? sender, RoutedEventArgs e) => await VM.EnterAsync();

    private void OnPurposeFilterChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedItem: ComboBoxItem { Tag: string tag } })
        {
            VM.PurposeFilter = tag == "all" ? string.Empty : tag;
        }
    }

    private async void OnGenerateKeyClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new SshKeyGenerateDialog();
        await dialog.ShowDialog(OwnerWindow);
        if (!dialog.Confirmed)
        {
            return;
        }
        await VM.GenerateKeyAsync(dialog.Purpose, dialog.Algorithm);
    }

    private async void OnImportKeyClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new SshKeyImportDialog();
        await dialog.ShowDialog(OwnerWindow);
        if (!dialog.Confirmed)
        {
            return;
        }
        var privateKey = dialog.TakePrivateKey();
        try
        {
            await VM.ImportKeyAsync(dialog.Purpose, privateKey);
        }
        finally
        {
            privateKey = string.Empty;
        }
    }

    private async void OnCopyKeyClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is SshKey key)
        {
            await VM.CopyPublicKeyAsync(key);
        }
    }

    private async void OnKeyStatusClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is SshKey key)
        {
            await VM.SetKeyStatusAsync(key);
        }
    }

    private async void OnAddHostClick(object? sender, RoutedEventArgs e) => await EditHostAsync(null);

    private async void OnEditHostClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is SshHost host)
        {
            await EditHostAsync(host);
        }
    }

    private async Task EditHostAsync(SshHost? host)
    {
        var dialog = new SshHostEditorDialog(host, VM.HostKeyChoices);
        await dialog.ShowDialog(OwnerWindow);
        if (!dialog.Confirmed)
        {
            return;
        }
        await VM.SaveHostAsync(host?.Id, dialog.Alias, dialog.Address, dialog.Port, dialog.LoginUser, dialog.KeyId);
    }

    private async void OnSetPasswordClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not SshHost host)
        {
            return;
        }
        var dialog = new SshPasswordDialog(host.Alias, clear: false);
        await dialog.ShowDialog(OwnerWindow);
        if (!dialog.Confirmed)
        {
            return;
        }
        var password = dialog.TakePassword();
        try
        {
            await VM.SetPasswordAsync(host.Id, password);
        }
        finally
        {
            password = string.Empty;
        }
    }

    private async void OnClearPasswordClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not SshHost host)
        {
            return;
        }
        var dialog = new SshPasswordDialog(host.Alias, clear: true);
        await dialog.ShowDialog(OwnerWindow);
        if (!dialog.Confirmed)
        {
            return;
        }
        await VM.ClearPasswordAsync(host.Id);
    }

    private async void OnProbeClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is SshHost host)
        {
            await VM.ProbeAsync(host);
        }
    }

    private async void OnHostStatusClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is SshHost host)
        {
            await VM.SetHostStatusAsync(host);
        }
    }

    private async void OnAddRepoClick(object? sender, RoutedEventArgs e) => await EditRepoAsync(null);

    private async void OnEditRepoClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is SshRepo repo)
        {
            await EditRepoAsync(repo);
        }
    }

    private async Task EditRepoAsync(SshRepo? repo)
    {
        var dialog = new SshRepoEditorDialog(repo, VM.RepoKeyChoices);
        await dialog.ShowDialog(OwnerWindow);
        if (!dialog.Confirmed)
        {
            return;
        }
        await VM.SaveRepoAsync(repo?.Id, dialog.Platform, dialog.AccountOrRepo, dialog.KeyId);
    }

    private async void OnAddGrantClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new SshGrantEditorDialog(null, VM.EnabledHostAliases);
        await dialog.ShowDialog(OwnerWindow);
        if (!dialog.Confirmed)
        {
            return;
        }
        await VM.CreateGrantAsync(dialog.HostAlias, dialog.Ops);
    }

    private async void OnEditGrantClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not SshGrant grant)
        {
            return;
        }
        var dialog = new SshGrantEditorDialog(grant, VM.EnabledHostAliases);
        await dialog.ShowDialog(OwnerWindow);
        if (!dialog.Confirmed)
        {
            return;
        }
        await VM.UpdateGrantAsync(grant.Id, dialog.Ops);
    }

    private async void OnGrantStatusClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is SshGrant grant)
        {
            await VM.SetGrantStatusAsync(grant);
        }
    }

    private async void OnAcceptClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is SshExecutionSummary item)
        {
            await VM.DecideAsync(item.Id, true);
        }
    }

    private async void OnRejectClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is SshExecutionSummary item)
        {
            await VM.DecideAsync(item.Id, false);
        }
    }

    private async void OnSaveTimeoutClick(object? sender, RoutedEventArgs e) => await VM.SaveTimeoutsAsync();
}
