using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Controls;

/// <summary>KeygenPanel 内嵌区（D4 §10）：生成 / 选用 / 导出；部分失败如实呈现。</summary>
public sealed partial class KeygenPanelControl : UserControl
{
    public KeygenPanelViewModel VM { get; } = new();

    public KeygenPanelControl()
    {
        InitializeComponent();
        // 内嵌控件自持 VM/属性：XAML 绑定自身成员，必须自设 DataContext
        // （否则继承页面 DataContext，绑定全部失效——GUI 冒烟实测）
        DataContext = this;
        // 对齐旧 KeygenPanel.vue 打开行为：拉选项 + 拉本机密钥清单（+ 页签形态的档案清单）
        Loaded += async (_, _) =>
        {
            await VM.LoadOptionsAsync();
            await VM.LoadProfilesAsync();
            await VM.LoadKeysAsync();
        };
    }

    /// <summary>由宿主页注入档案上下文（ProfileEditor 打开时携带 id/姓名/邮箱）。</summary>
    public void BindProfile(string id, string name, string email)
    {
        VM.ProfileId = id;
        VM.ProfileName = name;
        VM.ProfileEmail = email;
    }

    private async void OnPreviewClick(object sender, RoutedEventArgs e)
        => await VM.PreviewCommand.ExecuteAsync(null);

    private async void OnCreateClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await VM.CreateAsync();
        }
        catch (RpcException ex)
        {
            // 部分失败：partial.data（KeygenResult）照常展示 + 重试写档案入口
            VM.CapturePartialFailure(ex);
        }
    }

    private async void OnRetryProfileWriteClick(object sender, RoutedEventArgs e)
        => await VM.RetryProfileWriteAsync();

    private async void OnReloadKeysClick(object sender, RoutedEventArgs e)
        => await VM.LoadKeysAsync();

    private async void OnSelectKeyClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is LocalKeySummary key)
        {
            await VM.SelectKeyAsync(key);
        }
    }

    private async void OnExportKeyClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is LocalKeySummary key)
        {
            await VM.ExportKeyAsync(key);
        }
    }

    private async void OnCopyKeyClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is LocalKeySummary key)
        {
            await VM.CopyPublicKeyAsync(key);
        }
    }

    private async void OnBrowseOutputClick(object sender, RoutedEventArgs e)
        => await VM.BrowseOutputAsync();
}
