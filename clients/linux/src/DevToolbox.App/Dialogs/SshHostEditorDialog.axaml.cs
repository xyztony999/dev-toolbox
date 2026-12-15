using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DevToolbox.Client.Core.Models;

namespace DevToolbox.App.Dialogs;

/// <summary>登记或修改主机。主按钮「保存」即确认。</summary>
public partial class SshHostEditorDialog : Window
{
    public bool Confirmed { get; private set; }
    public string Alias { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public int Port { get; private set; } = 22;
    public string LoginUser { get; private set; } = string.Empty;
    public string KeyId { get; private set; } = string.Empty;

    public SshHostEditorDialog(SshHost? existing, IReadOnlyList<SshKeyChoice> keys)
    {
        InitializeComponent();
        Title = existing is null ? "登记主机" : "修改主机";
        AliasBox.Text = existing?.Alias ?? string.Empty;
        AddressBox.Text = existing?.Address ?? string.Empty;
        PortBox.Text = existing is { Port: > 0 } ? existing.Port.ToString() : "22";
        LoginBox.Text = existing?.LoginUser ?? string.Empty;
        KeyBox.ItemsSource = keys;
        KeyBox.SelectedItem = keys.FirstOrDefault(key => key.Id == existing?.KeyId);
    }

    private void OnPrimaryClick(object? sender, RoutedEventArgs e)
    {
        var alias = (AliasBox.Text ?? string.Empty).Trim();
        var address = (AddressBox.Text ?? string.Empty).Trim();
        var login = (LoginBox.Text ?? string.Empty).Trim();
        var portText = (PortBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(portText))
        {
            portText = "22";
        }
        if (!Regex.IsMatch(alias, "^[A-Za-z0-9][A-Za-z0-9_-]*$") || alias.Length > 64)
        {
            ShowError("别名要用字母或数字开头，后面可以是字母、数字、下划线或短横线。");
            return;
        }
        if (address.Length == 0)
        {
            ShowError("请填写地址。");
            return;
        }
        if (!int.TryParse(portText, out var port) || port is < 1 or > 65535)
        {
            ShowError("端口要在 1 到 65535 之间。");
            return;
        }
        if (login.Length == 0)
        {
            ShowError("请填写登录用户。");
            return;
        }
        if (KeyBox.SelectedItem is not SshKeyChoice key || key.Id.Length == 0)
        {
            ShowError("请选择一把可用的密钥。");
            return;
        }
        Alias = alias;
        Address = address;
        Port = port;
        LoginUser = login;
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
