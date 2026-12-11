using DevToolbox.App.Services;
using DevToolbox.App.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace DevToolbox.App;

/// <summary>
/// 应用入口（D4 §3 壳）：单实例互斥、RPC 接入、主题应用由壳层与各服务组织。
/// </summary>
public partial class App : Application
{
    public static App? Current { get; private set; }

    public MainWindow? MainWindow { get; private set; }

    public App()
    {
        try
        {
            Current = this;
            InitializeComponent();
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(AppContext.BaseDirectory, "startup-error.log"),
                "App ctor: " + ex);
            throw;
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            OnLaunchedCore(args);
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(AppContext.BaseDirectory, "startup-error.log"),
                "OnLaunched: " + ex);
            throw;
        }
    }

    private void OnLaunchedCore(LaunchActivatedEventArgs args)
    {
        // P-02-01 单实例：第二次启动唤起已有窗口，不开新实例
        if (!SingleInstanceGuard.TryAcquire())
        {
            SingleInstanceGuard.SignalExistingWindow();
            Exit();
            return;
        }

        MainWindow = new MainWindow();
        MainWindow.Activate();

        // 已有窗口唤起
        var dispatcher = MainWindow.DispatcherQueue;
        SingleInstanceGuard.ListenForActivation(dispatcher, () =>
        {
            dispatcher.TryEnqueue(() =>
            {
                var window = MainWindow;
                if (window is null)
                {
                    return;
                }
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
                if (!window.AppWindow.IsVisible)
                {
                    window.AppWindow.Show(false);
                }
                NativeMethods.SetForegroundWindow(hwnd);
            });
        });

        // 主题变化监听（跟随系统：UISettings 变更 → 重新应用呈现）
        ThemeService.Instance.StartSystemThemeWatch();
    }
}

internal static class NativeMethods
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(nint hWnd);
}
