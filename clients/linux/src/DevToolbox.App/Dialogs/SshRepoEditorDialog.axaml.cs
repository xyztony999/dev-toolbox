using Avalonia.Controls;
using Avalonia.Interactivity;
using DevToolbox.Client.Core.Models;

namespace DevToolbox.App.Dialogs;

/// <summary>登记或修改仓库目标。不访问平台网络。</summary>
public partial class SshRepoEditorDialog : Window
{
    public bool Confirmed { get; private set; }
    public string Platform { get; private set; } = string.Empty;
    public string AccountOrRepo { get; private set; } = string.Empty;
    public string KeyId { get; private set; } = string.Empty;

    public SshRepoEditorDialog(SshRepo? existing, IReadOnlyList<SshKeyChoice> keys)
    {
        InitializeComponent();
        Title = existing is null ? "登记仓库目标" : "修改仓库目标";
        PlatformBox.Text = existing?.Platform ?? string.Empty;
        AccountBox.Text = existing?.AccountOrRepo ?? string.Empty;
        KeyBox.ItemsSource = keys;
        KeyBox.SelectedItem = keys.FirstOrDefault(key => key.Id == existing?.KeyId);
    }

    private void OnPrimaryClick(object? sender, RoutedEventArgs e)
    {
        var platform = (PlatformBox.Text ?? string.Empty).Trim();
        var account = (AccountBox.Text ?? string.Empty).Trim();
        if (platform.Length == 0)
        {
            ShowError("请填写平台。");
            return;
        }
        if (account.Length == 0)
        {
            ShowError("请填写账号或仓库。");
            return;
        }
        if (KeyBox.SelectedItem is not SshKeyChoice key || key.Id.Length == 0)
        {
            ShowError("请选择一把可用的密钥。");
            return;
        }
        Platform = platform;
        AccountOrRepo = account;
        KeyId = key.Id;
        Confirmed = true;
        Close();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Confirmed = false;
        Close();
    }

    private void ShowError(string message)
    {
        FormError.Text = message;
        FormError.IsVisible = true;
    }
}
