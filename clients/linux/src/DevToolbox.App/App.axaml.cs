using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using DevToolbox.App.Services;

namespace DevToolbox.App;

/// <summary>
/// 应用入口（D4 §3 壳）：单实例互斥、RPC 接入、主题应用由壳层与各服务组织。
/// 与 Windows 侧同构；差异仅在 Application 启动模型（Avalonia 无 LaunchActivatedEventArgs）。
/// </summary>
public partial class App : Application
{
    public static App? Current { get; private set; }

    public Window? MainWindow { get; private set; }

    public override void Initialize()
    {
        try
        {
            Current = this;
            AvaloniaXamlLoader.Load(this);
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(AppContext.BaseDirectory, "startup-error.log"),
                "App.Initialize: " + ex);
            throw;
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        try
        {
            // L-02-01 单实例：第二次启动唤起已有窗口，不开新实例
            if (!SingleInstanceGuard.TryAcquire())
            {
                SingleInstanceGuard.SignalExistingWindow();
                Environment.Exit(0);
                return;
            }

            var window = new Views.MainWindow
            {
                DataContext = new ViewModels.ShellViewModel(),
            };
            MainWindow = window;
            ThemeService.Instance.Register(window);
            DialogService.Owner = window;
            Views.Shell.Current = window;
            SingleInstanceGuard.ListenForActivation(Avalonia.Threading.Dispatcher.UIThread, () =>
            {
                window.Show();
                window.Activate();
            });
            window.Show();
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(AppContext.BaseDirectory, "startup-error.log"),
                "OnFrameworkInitializationCompleted: " + ex);
            throw;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
