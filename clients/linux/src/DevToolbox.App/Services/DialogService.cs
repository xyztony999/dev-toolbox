using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Services;

/// <summary>确认对话框结果（对齐 WinUI ContentDialogResult 的 Primary/Secondary/None 三态）。</summary>
public enum ConfirmResult
{
    None,
    Primary,
    Secondary,
}

/// <summary>
/// 对话框宿主（Avalonia 用 Window + ShowDialog 承载，替代 WinUI ContentDialog；D4 §0 A-2）。
/// 主按钮文字由调用方给出——按钮写动作不写系统腔（ER-04）。
/// </summary>
public static class DialogService
{
    /// <summary>主窗口持有者：VM 无窗口引用，由壳层在启动时注入。</summary>
    public static Window? Owner { get; set; }

    /// <summary>
    /// 两步确认对话框（阻断性动作统一入口）。返回 Primary（主按钮）/ None（取消/关闭）。
    /// </summary>
    public static async Task<ConfirmResult> ConfirmAsync(string title, string body, string primaryText)
    {
        var owner = Owner;
        if (owner is null)
        {
            // 无宿主窗口（如单测/无头）：不能阻塞式弹窗，按未确认处理并由调用方给出错误。
            return ConfirmResult.None;
        }
        var dialog = BuildConfirmWindow(title, body, primaryText);
        await dialog.ShowDialog(owner);
        return dialog.Result;
    }

    private static ConfirmWindow BuildConfirmWindow(string title, string body, string primaryText)
        => new(title, body, primaryText);
}

/// <summary>确认对话框窗口（代码内建，避免为每个确认场景写一份 XAML）。</summary>
public partial class ConfirmWindow : Window
{
    private readonly string _primaryText;

    public ConfirmResult Result { get; private set; } = ConfirmResult.None;

    public ConfirmWindow()
    {
        _primaryText = "确定";
        InitializeComponent();
    }

    public ConfirmWindow(string title, string body, string primaryText) : this()
    {
        _primaryText = primaryText;
        Title = title;
        DataContext = new ConfirmWindowModel { Body = body, PrimaryText = primaryText };
    }

    private void OnPrimaryClick(object? sender, RoutedEventArgs e)
    {
        Result = ConfirmResult.Primary;
        Close();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Result = ConfirmResult.None;
        Close();
    }
}

/// <summary>确认对话框的展示数据。</summary>
public sealed class ConfirmWindowModel
{
    public string Body { get; init; } = string.Empty;
    public string PrimaryText { get; init; } = "确定";
}