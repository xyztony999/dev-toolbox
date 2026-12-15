using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DevToolbox.App.Dialogs;

/// <summary>导入私钥。读出后立刻清掉文本框，不回显到列表。</summary>
public partial class SshKeyImportDialog : Window
{
    public bool Confirmed { get; private set; }
    public string Purpose { get; private set; } = "host_login";
    private string _privateKey = string.Empty;

    public SshKeyImportDialog()
    {
        InitializeComponent();
    }

    public string TakePrivateKey()
    {
        var value = _privateKey;
        _privateKey = string.Empty;
        return value;
    }

    private void OnPrimaryClick(object? sender, RoutedEventArgs e)
    {
        var text = PrivateKeyBox.Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowError("请粘贴私钥。");
            return;
        }
        Purpose = PurposeBox.SelectedItem is ComboBoxItem { Tag: string tag } && tag.Length > 0
            ? tag
            : "host_login";
        _privateKey = text;
        PrivateKeyBox.Text = string.Empty;
        Confirmed = true;
        Close();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        PrivateKeyBox.Text = string.Empty;
        _privateKey = string.Empty;
        Confirmed = false;
        Close();
    }

    private void ShowError(string message)
    {
        FormError.Text = message;
        FormError.IsVisible = true;
    }
}
