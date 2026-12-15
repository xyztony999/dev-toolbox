namespace DevToolbox.App.Views;

/// <summary>
/// 壳层导航入口（页面跨页导航用）：由 App 在窗口就绪后注入 MainWindow。
/// 对应 WinUI 侧页面直接调 ((App)Application.Current).MainWindow.NavigateTo 的形态。
/// </summary>
public static class Shell
{
    /// <summary>当前壳层窗口；未就绪时返回 null。</summary>
    public static MainWindow? Current { get; set; }

    /// <summary>跨页导航（projects/runtime/runtime-install/git/ssh/session/settings/about）。</summary>
    public static void NavigateTo(string tag) => Current?.NavigateTo(tag);
}
