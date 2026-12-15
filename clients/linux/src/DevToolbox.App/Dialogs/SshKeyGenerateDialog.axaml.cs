using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DevToolbox.App.Dialogs;

/// <summary>生成密钥。主按钮「生成」即确认，调用方再带 confirm:true。</summary>
public partial class SshKeyGenerateDialog : Window
{
    public bool Confirmed { get; private set; }
    public string Purpose { get; private set; } = "host_login";
    public string Algorithm { get; private set; } = "ed25519";

    public SshKeyGenerateDialog()
    {
        InitializeComponent();
    }

    private void OnPrimaryClick(object? sender, RoutedEventArgs e)
    {
        Purpose = SelectedTag(PurposeBox, "host_login");
        Algorithm = SelectedTag(AlgorithmBox, "ed25519");
        Confirmed = true;
        Close();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Confirmed = false;
        Close();
    }

    private static string SelectedTag(ComboBox box, string fallback)
        => box.SelectedItem is ComboBoxItem { Tag: string tag } && tag.Length > 0 ? tag : fallback;
}
