using Avalonia.Controls;
using Avalonia.Interactivity;
using DevToolbox.App.Services;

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
            ShowError("请粘贴私钥，或选择一个私钥文件。");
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

    private async void OnPickFileClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var path = await FilePickerService.OpenFileAsync(this, "选择私钥文件", new[] { "*" });
            if (path is null)
            {
                return;
            }
            var info = new FileInfo(path);
            if (info.Length > 256 * 1024)
            {
                ShowError("这个文件太大，不像私钥。换一个文件，或直接粘贴。");
                return;
            }
            PrivateKeyBox.Text = (await File.ReadAllTextAsync(path)).Trim();
            FormError.IsVisible = false;
        }
        catch (Exception)
        {
            ShowError("这个文件读不出来。换一个私钥文件，或直接粘贴。");
        }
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
