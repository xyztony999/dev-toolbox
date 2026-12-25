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
        // 页面随导航重建：离开时解除 VM 对共享更新状态的订阅，避免旧 VM 被进程单例一直持有
        DetachedFromLogicalTree += (_, _) => VM.Detach();
    }

    private async void OnOpenRepoClick(object sender, RoutedEventArgs e)
        => await VM.OpenRepoAsync(AboutViewModel.RepoUrl);

    /// <summary>打开发布页（app.open kind=repo target=releaseUrl；releaseUrl 为空不动作——W-1 裁定）。</summary>
    private async void OnOpenReleaseClick(object? sender, RoutedEventArgs e)
        => await VM.OpenReleaseAsync();

    /// <summary>提示条上的「打开发布页」（NoticeBar ActionRequested，EventArgs 委托）。</summary>
    private async void OnBannerActionRequested(object? sender, EventArgs e)
        => await VM.OpenReleaseAsync();

    /// <summary>提示条被用户关闭：本次运行内不再出现（关闭标记为 UI 过程数据，D4 §13）。</summary>
    private void OnUpdateBannerClosed(object? sender, EventArgs e)
        => VM.DismissBanner();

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
