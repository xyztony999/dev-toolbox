using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.Services;

/// <summary>ContentDialog 显示辅助（须挂 XamlRoot；主按钮=动作文字，非“确定”）。</summary>
public static class DialogService
{
    public static Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        var window = App.Current?.MainWindow;
        dialog.XamlRoot = window?.Content?.XamlRoot
            ?? throw new InvalidOperationException("对话框没有可用的 XamlRoot（窗口尚未就绪）。");
        return dialog.ShowAsync().AsTask();
    }

    /// <summary>两步确认（confirm:true 配对）：主按钮=动作文字，默认“取消”。</summary>
    public static Task<ContentDialogResult> ConfirmAsync(string title, string content, string actionText, string cancelText = "取消")
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = actionText,
            CloseButtonText = cancelText,
            DefaultButton = ContentDialogButton.Primary,
        };
        return ShowAsync(dialog);
    }
}
