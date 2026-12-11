using DevToolbox.App.Services;
using DevToolbox.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.Views;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Title = "DevToolbox";
        WindowHostRegistry.Register(this);
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        Closed += OnClosed;
        // 任务栏/标题栏图标（旧 icongen 产线沿用；解包应用运行期需要显式 SetIcon）
        try
        {
            AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico"));
        }
        catch (Exception)
        {
            // 图标缺失不阻断启动（兜底走 exe 内嵌图标）
        }
        // 严格对照旧 rail 五项：默认落在项目视图
        NavView.SelectedItem = NavView.MenuItems[0];
        NavView.ItemInvoked += OnNavViewItemInvoked;
        // 启动接入（P-02-01）：窗口内容就绪后连接服务（拉起/握手/首读设置/订阅）
        // Window 不是 FrameworkElement 没有 Loaded 事件，挂到根内容元素上
        ((Microsoft.UI.Xaml.FrameworkElement)this.Content).Loaded += OnLoaded;
    }

    public ShellViewModel VM { get; } = new();

    /// <summary>跨页导航入口：页面（如运行时页的「获取运行时」）请求切换主视图。</summary>
    internal void NavigateTo(string tag) => NavigateToCore(tag);

    private async void OnLoaded(object sender, RoutedEventArgs args)
    {
        try
        {
            await VM.InitializeAsync();
            NavigateToCore("projects");
        }
        catch (Exception)
        {
            // InitializeAsync 已把失败落到 Failed 态（含重试入口）；此处兜底保证 async void 不崩进程
        }
    }

    private void OnNavViewItemInvoked(Microsoft.UI.Xaml.Controls.NavigationView sender,
        Microsoft.UI.Xaml.Controls.NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer is Microsoft.UI.Xaml.Controls.NavigationViewItem item && item.Tag is string tag)
        {
            NavigateToCore(tag);
        }
    }

    private void RailButton_Checked(object sender, RoutedEventArgs args)
    {
        // 兼容保留：rail 已改由 NavigationView 承载，导航走 OnNavViewItemInvoked
    }

    private void NavigateToCore(string tag)
    {
        var page = tag switch
        {
            "projects" => typeof(ProjectsPage),
            "runtime" => typeof(RuntimeSettingsPage),
            "runtime-install" => typeof(RuntimeInstallPage),
            "git" => typeof(GitIdentityPage),
            "session" => typeof(SessionManagerPage),
            "settings" => typeof(SettingsPage),
            "about" => typeof(AboutPage),
            _ => null,
        };
        if (page is null || RootFrame.Content?.GetType() == page)
        {
            return;
        }
        RootFrame.Navigate(page);
        ChromePlace.Text = tag switch
        {
            "runtime" => "运行时",
            "runtime-install" => "获取运行时",
            "git" => "Git 身份",
            "session" => "会话",
            "settings" => "设置",
            "about" => "关于",
            _ => "项目",
        };
    }

    private void OnClosed(object sender, object args)
    {
        WindowHostRegistry.Unregister(this);
        VM.Dispose();
    }
}
