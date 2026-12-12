using DevToolbox.App.Services;
using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Views;

/// <summary>项目页（D4 §4）：扫描候选确认走 ContentDialog（preview-sheet 等价迁移）。</summary>
public sealed partial class ProjectsPage : UserControl
{
    public ProjectsViewModel VM { get; } = new();

    public ProjectsPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await VM.LoadAsync();
        VM.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName == nameof(ProjectsViewModel.Candidate))
            {
                if (VM.Candidate is not null)
                {
                    var dialog = new Dialogs.RegisterDialog();
                    dialog.Model.DisplayName = VM.Candidate.DisplayName ?? string.Empty;
                    await dialog.ShowDialog(WindowHost.Owner ?? (Window)this.VisualRoot!);
                    if (dialog.Confirmed)
                    {
                        VM.CandidateDisplayName = dialog.Model.DisplayName;
                        await VM.ConfirmRegisterCommand.ExecuteAsync(null);
                    }
                    else
                    {
                        VM.CancelRegisterCommand.Execute(null);
                    }
                }
            }
        };
    }


    // 卡片点击双保险：SelectionChanged 与 SelectedItem 双向绑定都直推 VM
    // （Avalonia ListBox 无 WinUI 的 ItemClick 事件；点击=选中语义由
    // SelectionChanged 承担——差异备案 D4 §0）。
    private void ProjectList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox list && list.SelectedItem is Project project)
        {
            VM.Selected = project;
        }
    }

    private void OnOpenSessionClick(object sender, RoutedEventArgs e)
        => Shell.NavigateTo("session");
}
