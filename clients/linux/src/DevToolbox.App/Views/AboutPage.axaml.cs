using DevToolbox.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DevToolbox.App.Views;

/// <summary>关于页（D4 §13）。</summary>
public sealed partial class AboutPage : UserControl
{
    public AboutViewModel VM { get; } = new();

    public AboutPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await VM.LoadAsync();
    }

    private async void OnOpenRepoClick(object sender, RoutedEventArgs e)
        => await VM.OpenRepoAsync(AboutViewModel.RepoUrl);

    private void OnAboutScrollSizeChanged(object? sender, SizeChangedEventArgs e)
        => AboutHost.MinHeight = e.NewSize.Height;

    private async void OnOpenReleasesClick(object sender, RoutedEventArgs e)
        => await VM.OpenRepoAsync(AboutViewModel.RepoUrl + "/releases");

    private async void OnOpenIssuesClick(object sender, RoutedEventArgs e)
        => await VM.OpenRepoAsync(AboutViewModel.RepoUrl + "/issues");

    private async void OnCopyConfigClick(object sender, RoutedEventArgs e)
    {
        var text = VM.Info?.ConfigDir;
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(text);
        }
    }
}
