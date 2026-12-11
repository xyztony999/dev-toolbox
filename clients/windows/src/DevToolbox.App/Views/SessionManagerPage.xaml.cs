using DevToolbox.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.Views;

/// <summary>会话页（D4 §11）：session.preview + session.open（confirm:true）。</summary>
public sealed partial class SessionManagerPage : Page
{
    public SessionManagerViewModel VM { get; } = new();

    public SessionManagerPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await VM.LoadPathChoicesAsync(null);
    }

    private async void OnBrowseClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        => await VM.BrowseAsync();

    private async void OnPreviewClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        => await VM.PreviewAsync();

    private async void OnOpenTerminalClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        => await VM.OpenTerminalAsync();
}
