using DevToolbox.App.Services;
using DevToolbox.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DevToolbox.App.Views;

/// <summary>
/// 壳层（1:1 移植旧 Vue 客户端 App.vue）：chrome-bar + rail(6 个 rail-btn) + stage(Frame)。
/// 导航=rail 按钮 Click → 切换 Frame 页面 + 刷新选中态（旧 .rail-btn.on 语义）。
/// </summary>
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
        // 启动接入（P-02-01）：窗口内容就绪后连接服务（拉起/握手/首读设置/订阅）
        // Window 不是 FrameworkElement 没有 Loaded 事件，挂到根内容元素上
        // 时序对照旧客户端：先完成服务握手，再进项目视图（否则页面首拉在连接前发起）
        ((FrameworkElement)this.Content).Loaded += OnLoaded;
    }

    public ShellViewModel VM { get; } = new();

    /// <summary>跨页导航入口：页面（如运行时页的「获取运行时」）请求切换主视图。</summary>
    internal void NavigateTo(string tag) => NavigateToCore(tag);

    private async void OnLoaded(object sender, RoutedEventArgs args)
    {
        try
        {
            await VM.InitializeAsync();
            // 握手完成后进入默认视图（旧客户端：service.hello 成功→进入项目页）
            NavigateToCore("projects");
        }
        catch (Exception)
        {
            // InitializeAsync 已把失败落到 Failed 态（含重试入口）；此处兜底保证 async void 不崩进程
        }
    }

    /// <summary>rail 按钮点击（旧 .rail-btn @click="view = ..." 语义）。</summary>
    private void OnRailClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag })
        {
            NavigateToCore(tag);
        }
    }

    /// <summary>刷新 rail 选中态：选中项=accent 左竖条 + rail-on 底色 + accent-strong 文字（旧 .rail-btn.on）。</summary>
    private void UpdateRailSelection(string tag)
    {
        var rail = (Grid)ContentHost.Children[0];
        foreach (var child in rail.Children)
        {
            // 「关于」项：按钮外包一层 Grid（右上角 InfoBadge 红点悬浮，见 XAML），选中态处理下钻一层取按钮
            var candidate = child;
            if (candidate is Grid { Children.Count: > 0 } wrapper && wrapper.Children[0] is Button nested)
            {
                candidate = nested;
            }
            if (candidate is not Button button || button.Tag is not string buttonTag)
            {
                continue;
            }
            var on = buttonTag == tag;
            button.Background = on
                ? (Brush)Application.Current.Resources["DtRailOnBrush"]
                : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            button.Foreground = on
                ? (Brush)Application.Current.Resources["DtAccentStrongBrush"]
                : (Brush)Application.Current.Resources["DtRailInkBrush"];
            // 自绘 SVG 图标（rail 五项均为 Viewbox+Path）同步颜色：
            // 描边图标设 Stroke；fill 圆点（关于页 info 的 dot）设 Fill；TextBlock 随 Foreground 自动继承
            SyncIconBrushes(button, button.Foreground);
            // 旧 .rail-btn.on::before：左侧 2px accent 竖条（top/bottom 12 内缩），首次选中时注入，之后只切可见性
            if (button.Content is Grid host)
            {
                if (host.Children.Count == 2 && host.Children[0] is Border bar)
                {
                    bar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            else
            {
                var grid = new Grid();
                var bar = new Border
                {
                    Width = 2,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(-6, 12, 0, 12),
                    CornerRadius = new CornerRadius(2),
                    Background = (Brush)Application.Current.Resources["DtAccentBrush"],
                    Visibility = on ? Visibility.Visible : Visibility.Collapsed,
                };
                grid.Children.Add(bar);
                var content = button.Content;
                button.Content = null;
                grid.Children.Add((UIElement)content);
                button.Content = grid;
            }
        }
    }

    private void NavigateToCore(string tag)
    {
        var page = tag switch
        {
            "projects" => typeof(ProjectsPage),
            "runtime" => typeof(RuntimeSettingsPage),
            "runtime-install" => typeof(RuntimeInstallPage),
            "git" => typeof(GitIdentityPage),
            "ssh" => typeof(SshAccessPage),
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
        UpdateRailSelection(tag);
        ChromePlace.Text = tag switch
        {
            "runtime" => "运行时",
            "runtime-install" => "获取运行时",
            "git" => "Git 身份",
            "ssh" => "远程",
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

    /// <summary>把颜色同步到按钮内容树里的所有自绘 Path（描边→Stroke；fill 图形→Fill）。</summary>
    private static void SyncIconBrushes(DependencyObject root, Brush brush)
    {
        var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
            if (child is Microsoft.UI.Xaml.Shapes.Path path)
            {
                if (path.Stroke is not null)
                {
                    path.Stroke = brush;
                }
                else
                {
                    path.Fill = brush;
                }
            }
            else
            {
                SyncIconBrushes(child, brush);
            }
        }
    }
}
