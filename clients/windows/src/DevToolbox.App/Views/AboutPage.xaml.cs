using DevToolbox.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace DevToolbox.App.Views;

/// <summary>关于页（D4 §13）。</summary>
public sealed partial class AboutPage : Page
{
    public AboutViewModel VM { get; } = new();

    public AboutPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await VM.LoadAsync();
    }

    private async void OnOpenRepoClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        => await VM.OpenRepoAsync(AboutViewModel.RepoUrl);

    private void OnAboutScrollSizeChanged(object sender, SizeChangedEventArgs e)
        => AboutHost.MinHeight = e.NewSize.Height;

    private async void OnOpenReleasesClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        => await VM.OpenRepoAsync(AboutViewModel.RepoUrl + "/releases");

    private async void OnOpenIssuesClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        => await VM.OpenRepoAsync(AboutViewModel.RepoUrl + "/issues");

    private void OnCopyConfigClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        var text = VM.Info?.ConfigDir;
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
        Clipboard.Flush();
    }
}
