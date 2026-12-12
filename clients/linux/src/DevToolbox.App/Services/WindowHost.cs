namespace DevToolbox.App.Services;

/// <summary>
/// 宿主窗口访问点（VM 无窗口引用，统一经此类取壳层窗口）。
/// 与 DialogService.Owner 同一来源（App.OnFrameworkInitializationCompleted 注入）。
/// </summary>
public static class WindowHost
{
    /// <summary>主窗口（画廊/文件选择/剪贴板的宿主）。未就绪时返回 null。</summary>
    public static Avalonia.Controls.Window? Owner => DialogService.Owner;
}
