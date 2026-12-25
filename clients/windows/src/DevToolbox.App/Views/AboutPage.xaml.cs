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
        // 页面随导航重建：卸载时解除共享更新状态的订阅，避免旧 VM 泄漏回调
        Unloaded += (_, _) => VM.Detach();
    }

    private async void OnOpenRepoClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        => await VM.OpenRepoAsync(AboutViewModel.RepoUrl);

    /// <summary>手动检查更新（trigger=manual；进行中按钮禁用 + ProgressRing，重复点击无效）。</summary>
    private async void OnCheckUpdateClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        => await VM.CheckUpdateAsync();

    /// <summary>打开发布页（app.open kind=repo；releaseUrl 为空不动作）。</summary>
    private async void OnOpenReleaseClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        => await VM.OpenReleasePageAsync();

    /// <summary>提示条关闭：本次运行内不再出现（红点保留，PageSpec §3）。</summary>
    private void OnUpdateBannerClose(InfoBar sender, object args)
        => VM.DismissBanner();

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
