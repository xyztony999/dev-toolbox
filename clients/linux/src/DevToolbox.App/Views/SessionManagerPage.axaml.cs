using DevToolbox.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Views;

/// <summary>会话页（D4 §11）：session.preview + session.open（confirm:true）。</summary>
public sealed partial class SessionManagerPage : UserControl
{
    public SessionManagerViewModel VM { get; } = new();

    public SessionManagerPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await VM.LoadPathChoicesAsync(null);
    }

    private async void OnBrowseClick(object sender, RoutedEventArgs e)
        => await VM.BrowseAsync();

    private async void OnPreviewClick(object sender, RoutedEventArgs e)
        => await VM.PreviewAsync();

    private async void OnOpenTerminalClick(object sender, RoutedEventArgs e)
        => await VM.OpenTerminalAsync();
}
