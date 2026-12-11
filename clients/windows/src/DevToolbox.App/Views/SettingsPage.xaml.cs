using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace DevToolbox.App.Views;

/// <summary>设置页（D4 §12）。</summary>
public sealed partial class SettingsPage : Page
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
        if ((sender as FrameworkElement)?.Tag is SourceProject project)
        {
            await VM.RemoveSourceProjectAsync(project);
        }
    }

    private void OnCopyPathClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string text && text.Length > 0)
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
    }

    private void OnCancelImportClick(object sender, RoutedEventArgs e)
        => VM.SnapshotImportPayload = string.Empty;
}
