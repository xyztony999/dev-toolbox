using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Views;

/// <summary>运行时页（D4 §5）：工具 Expander 行内命令以 Tag 传行 VM。</summary>
public sealed partial class RuntimeSettingsPage : UserControl
{
    public RuntimeSettingsViewModel VM { get; } = new();

    public RuntimeSettingsPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await VM.LoadAsync();
    }

    /// <summary>Expander 展开时懒加载环境配置（沿承旧 onCollapseChange）。</summary>
    private async void OnToolExpanding(object sender, object args)
    {
        if ((sender as Control)?.Tag is ToolRow row)
        {
            await row.LoadConfigAsync();
        }
    }

    private async void OnSetDefaultClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is InstallationRow row)
        {
            await VM.SetDefaultForAsync(row);
        }
    }

    private async void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is InstallationRow row)
        {
            await VM.RemoveInstallationRowAsync(row);
        }
    }

    private async void OnPreviewConfigClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is ToolConfigItemRow row)
        {
            await row.PreviewAsync();
        }
    }

    private async void OnApplyConfigClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is ToolConfigItemRow row)
        {
            await row.ApplyAsync();
        }
    }

    private async void OnUnsetConfigClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is ToolConfigItemRow row)
        {
            await row.UnsetAsync();
        }
    }

    private void OnOpenRuntimeInstallClick(object sender, RoutedEventArgs e)
        => Shell.NavigateTo("runtime-install");

    private void OnCancelLegacyClick(object sender, RoutedEventArgs e)
        => VM.LegacyPreview = null;
}
