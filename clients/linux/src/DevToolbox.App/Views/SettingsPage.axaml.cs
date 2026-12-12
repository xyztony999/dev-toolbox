using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Views;

/// <summary>设置页（D4 §12）。</summary>
public sealed partial class SettingsPage : UserControl
{
    public SettingsViewModel VM { get; } = new();

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await VM.LoadAsync();
    }

    private async void OnApplyAccentClick(object sender, RoutedEventArgs e)
        => await VM.ApplyAccentCommand.ExecuteAsync(null);

    private async void OnRemoveProjectClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is SourceProject project)
        {
            await VM.RemoveSourceProjectAsync(project);
        }
    }

    private void OnCopyPathClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is string text && text.Length > 0)
        {
            // Avalonia 侧剪贴板：TopLevel.Clipboard（WinRT DataPackage 无对应物；
            // 差异备案 D4 §0）。SetTextAsync 失败不影响主流程（浏览器/无头环境无剪贴板）。
            _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(text);
        }
    }

    private void OnCancelImportClick(object sender, RoutedEventArgs e)
        => VM.SnapshotImportPayload = string.Empty;
}
