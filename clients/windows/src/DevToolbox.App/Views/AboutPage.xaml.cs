using DevToolbox.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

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

    private async void OnOpenReleasesClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        => await VM.OpenRepoAsync(AboutViewModel.RepoUrl + "/releases");
}
