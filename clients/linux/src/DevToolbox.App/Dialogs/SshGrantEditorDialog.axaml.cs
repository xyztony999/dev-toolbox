using Avalonia.Controls;
using Avalonia.Interactivity;
using DevToolbox.Client.Core.Models;

namespace DevToolbox.App.Dialogs;

/// <summary>新增授权或修改范围。修改时不改别名。</summary>
public partial class SshGrantEditorDialog : Window
{
    private readonly bool _editing;

    public bool Confirmed { get; private set; }
    public string HostAlias { get; private set; } = string.Empty;
    public IReadOnlyList<string> Ops { get; private set; } = Array.Empty<string>();

    public SshGrantEditorDialog(SshGrant? existing, IReadOnlyList<string> aliases)
    {
        _editing = existing is not null;
        InitializeComponent();
        Title = _editing ? "修改范围" : "新增授权";
        PrimaryButton.Content = _editing ? "保存" : "新增";
        AliasBox.ItemsSource = aliases;
        AliasBox.IsVisible = !_editing;
        AliasLabel.IsVisible = !_editing;
        AliasText.IsVisible = _editing;
        AliasText.Text = existing?.HostAlias ?? string.Empty;
        if (!_editing && aliases.Count == 1)
        {
            AliasBox.SelectedItem = aliases[0];
        }
        ProbeBox.IsChecked = existing?.Ops.Contains("probe") == true;
        ExecBox.IsChecked = existing?.Ops.Contains("exec") == true;
        UploadBox.IsChecked = existing?.Ops.Contains("upload") == true;
        DownloadBox.IsChecked = existing?.Ops.Contains("download") == true;
    }

    private void OnPrimaryClick(object? sender, RoutedEventArgs e)
    {
        var alias = _editing
            ? (AliasText.Text ?? string.Empty).Trim()
            : (AliasBox.SelectedItem as string ?? string.Empty).Trim();
        if (alias.Length == 0)
        {
            ShowError("请选择主机。");
            return;
        }
        var ops = new List<string>();
        if (ProbeBox.IsChecked == true) ops.Add("probe");
        if (ExecBox.IsChecked == true) ops.Add("exec");
        if (UploadBox.IsChecked == true) ops.Add("upload");
        if (DownloadBox.IsChecked == true) ops.Add("download");
        if (ops.Count == 0)
        {
            ShowError("至少勾一项。");
            return;
        }
        HostAlias = alias;
        Ops = ops;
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
