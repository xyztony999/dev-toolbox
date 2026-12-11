using DevToolbox.App.Services;
using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.Views;

/// <summary>项目页（D4 §4）：扫描候选确认走 ContentDialog（preview-sheet 等价迁移）。</summary>
public sealed partial class ProjectsPage : Page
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
                    var result = await DialogService.ShowAsync(RegisterDialog);
                    if (result == ContentDialogResult.Primary)
                    {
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


    // 卡片点击双保险：ItemClick（Invoke 语义）与 SelectionChanged（选择语义）都直推 VM，
    // 不依赖 x:Bind TwoWay 的属性回调（本机 2.6.5 实测回调路径不可靠）。
    private void ProjectList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is Project project)
        {
            VM.Selected = project;
        }
    }

    private void ProjectList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListView list && list.SelectedItem is Project project && !ReferenceEquals(VM.Selected, project))
        {
            VM.Selected = project;
        }
    }
    private void OnOpenSessionClick(object sender, RoutedEventArgs e)
        => ((App)Microsoft.UI.Xaml.Application.Current).MainWindow?.NavigateTo("session");
}
