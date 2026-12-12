using DevToolbox.App.Dialogs;
using DevToolbox.App.Services;
using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Views;

/// <summary>
/// Git 身份页（D4 §7）：档案编辑走 ProfileEditorDialog；破坏性动作一律二次确认。
/// </summary>
public sealed partial class GitIdentityPage : UserControl
{
    public GitIdentityViewModel VM { get; } = new();

    public GitIdentityPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await VM.LoadAsync();
    }

    private async void OnNewProfileClick(object sender, RoutedEventArgs e)
        => await ShowProfileEditorAsync(editing: null);

    private async void OnEditProfileClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is GitProfile profile)
        {
            await ShowProfileEditorAsync(profile);
        }
    }

    /// <summary>档案编辑（ContentDialog；保存失败错误回显在对话框内）。</summary>
    private async Task ShowProfileEditorAsync(GitProfile? editing)
    {
        while (true)
        {
            var dialog = new ProfileEditorDialog(editing);
            await dialog.ShowDialog(WindowHost.Owner ?? (Window)this.VisualRoot!);
            if (!dialog.Saved)
            {
                return; // 取消：Dialog 关闭无副作用
            }
            // 客户端预检（与 Profile.Validate 同源规则）→ git.saveProfile（confirm:true）
            var precheck = dialog.Validate();
            if (precheck is not null)
            {
                await DialogService.ConfirmAsync("档案没有保存", precheck, "返回编辑");
                continue;
            }
            await VM.SaveProfileAsync(dialog.BuildProfile());
            return;
        }
    }

    private async void OnRemoveProfileClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is GitProfile profile)
        {
            await VM.RemoveProfileAsync(profile);
        }
    }

    private void OnStartGlobalClick(object sender, RoutedEventArgs e)
    {
        VM.ChangingGlobal = true;
        VM.GlobalPick = string.Empty;
        VM.GlobalPreview = null;
    }

    private void OnCancelGlobalClick(object sender, RoutedEventArgs e)
    {
        VM.ChangingGlobal = false;
        VM.GlobalPreview = null;
    }

    private async void OnBrowseRepoClick(object sender, RoutedEventArgs e)
        => await VM.BrowseRepoPathCommand.ExecuteAsync(null);

    private async void OnBrowseQueryClick(object sender, RoutedEventArgs e)
    {
        var path = await FilePickerService.PickFolderAsync(WindowHost.Owner ?? (Window)this.VisualRoot!);
        if (!string.IsNullOrWhiteSpace(path))
        {
            VM.QueryPath = path;
        }
    }

    private async void OnBrowseRuleClick(object sender, RoutedEventArgs e)
        => await VM.BrowseRuleDirCommand.ExecuteAsync(null);

    private async void OnUnbindClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is DirectoryRule rule)
        {
            await VM.UnbindAsync(rule);
        }
    }

    /// <summary>主页签切换：首次进入「迁移」页签自动只读探测旧 gitid 档案（D4 §7.7）。</summary>
    private void OnMainTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MigrateTab is not null && MigrateTab.IsSelected && VM.Legacy is null)
        {
            _ = VM.PreviewLegacyCommand.ExecuteAsync(null);
        }
    }

    /// <summary>扫描清单勾选变化 → 「导入所选」可用性。</summary>
    private void OnScanSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ImportSelectedButton is not null && ScanRowsList is not null)
        {
            ImportSelectedButton.IsEnabled = ScanRowsList.SelectedItems.Count > 0;
        }
    }

    /// <summary>收编所选（D4 §7.6 两步流：dryRun 预览 → ContentDialog 确认 → confirm 导入，逻辑在 VM）。</summary>
    private async void OnImportSelectedClick(object sender, RoutedEventArgs e)
    {
        if (ScanRowsList is null)
        {
            return;
        }
        var rows = ScanRowsList.SelectedItems.OfType<ScanRow>().ToList();
        if (rows.Count == 0)
        {
            return;
        }
        await VM.AdoptSelectedAsync(rows);
    }

    private void OnClearScopeLocal(object sender, RoutedEventArgs e) => VM.ClearScope = "local";

    private void OnClearScopeGlobal(object sender, RoutedEventArgs e) => VM.ClearScope = "global";

    /// <summary>清除身份配置（D4 §7.5；二次确认在 VM 内）。</summary>
    private async void OnClearIdentityClick(object sender, RoutedEventArgs e)
        => await VM.ClearIdentityAsync(VM.ClearScope, VM.ClearPath);

    private async void OnBrowseScanRootClick(object sender, RoutedEventArgs e)
        => await VM.BrowseScanRootCommand.ExecuteAsync(null);

    private async void OnBrowseAuditClick(object sender, RoutedEventArgs e)
        => await VM.BrowseAuditRepoCommand.ExecuteAsync(null);
}
