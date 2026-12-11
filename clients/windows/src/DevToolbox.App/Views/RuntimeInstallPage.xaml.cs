using DevToolbox.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.Views;

/// <summary>获取运行时页（D4 §6）：进入订阅 event.install、离开退订（F3）。</summary>
public sealed partial class RuntimeInstallPage : Page, IDisposable
{
    public RuntimeInstallViewModel VM { get; } = new();

    public RuntimeInstallPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await VM.EnterAsync();
        Unloaded += async (_, _) => await VM.LeaveAsync();
    }

    /// <summary>壳层导航离开时兜底退订（MainWindow.OnFrameNavigating）。</summary>
    public async void Dispose()
    {
        try
        {
            await VM.LeaveAsync();
        }
        catch
        {
            // 页面销毁竞态静默
        }
    }
}
