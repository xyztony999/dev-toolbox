using DevToolbox.App.Services;
using DevToolbox.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Views;

/// <summary>
/// 壳层（1:1 移植旧 Vue 客户端 App.vue）：chrome-bar + rail(5 个 rail-btn) + stage(Frame)。
/// 导航=rail 按钮 Click → 切换 Frame 页面 + 刷新选中态（旧 .rail-btn.on 语义）。
/// </summary>
public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Title = "DevToolbox";
        // Avalonia 侧标题栏：ExtendsContentIntoTitleBar 由 chrome-bar 自绘替代
        // （Window.ExtendClientAreaToDecorationsHint 在 XAML 侧声明；SetTitleBar
        /// 无对应物——自绘 bar 自身处理拖拽区，差异备案 D4 §0）
        Closed += OnClosed;
        // 任务栏/窗口图标（缺图标不阻断启动）
        try
        {
            Icon = new WindowIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico"));
        }
        catch (Exception)
        {
        }
        // 启动接入（P-02-01）：窗口内容就绪后连接服务（拉起/握手/首读设置/订阅）
        // Window 不是 Control 没有 Loaded 事件，挂到根内容元素上
        // 时序对照旧客户端：先完成服务握手，再进项目视图（否则页面首拉在连接前发起）
        ((Control)this.Content).Loaded += OnLoaded;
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

    /// <summary>
    /// 解析主题词典画刷：按窗口当前变体查找，Default 兜底。
    /// 此前 Resources["key"] 顶层索引不搜索 ThemeDictionaries，恒返回 null——
    /// 点击 rail 后 Foreground/Stroke 被清 null，按钮整体隐形（用户实测）。
    /// </summary>
    private Brush? ThemedBrush(string key)
    {
        var app = Application.Current;
        if (app is null)
        {
            return null;
        }
        if (app.Resources.TryGetResource(key, ActualThemeVariant, out var v) && v is Brush b1)
        {
            return b1;
        }
        if (app.Resources.TryGetResource(key, ThemeVariant.Default, out var v2) && v2 is Brush b2)
        {
            return b2;
        }
        return null;
    }

    /// <summary>刷新 rail 选中态：选中项=accent 左竖条 + rail-on 底色 + accent-strong 文字（旧 .rail-btn.on）。</summary>
    private void UpdateRailSelection(string tag)
    {
        // converter 给带视觉属性的 Grid 包了 Border（Avalonia Grid 无 Border*/Padding），
        // ContentHost.Children[0] 可能是 Border(Grid) 或直接 Grid——按实际类型解包。
        var railHost = ContentHost.Children[0];
        var rail = railHost switch
        {
            Border b when b.Child is Grid g => g,
            Grid g => g,
            _ => null,
        };
        if (rail is null)
        {
            return;
        }
        foreach (var child in rail.Children)
        {
            if (child is not Button button || button.Tag is not string buttonTag)
            {
                continue;
            }
            var on = buttonTag == tag;
            button.Background = on
                ? ThemedBrush("DtRailOnBrush")
                : new SolidColorBrush(Colors.Transparent);
            button.Foreground = on
                ? ThemedBrush("DtAccentStrongBrush")
                : ThemedBrush("DtRailInkBrush");
            // 自绘 SVG 图标（rail 五项均为 Viewbox+Path）同步颜色：
            // 描边图标设 Stroke；fill 圆点（关于页 info 的 dot）设 Fill；TextBlock 随 Foreground 自动继承
            SyncIconBrushes(button, button.Foreground);
            // 旧 .rail-btn.on::before：左侧 2px accent 竖条（top/bottom 12 内缩），首次选中时注入，之后只切可见性
            if (button.Content is Border wrap && wrap.Child is Grid hostB)
            {
                if (hostB.Children.Count == 2 && hostB.Children[0] is Border barB)
                {
                    barB.IsVisible = on;
                }
            }
            else if (button.Content is Grid host)
            {
                if (host.Children.Count == 2 && host.Children[0] is Border bar)
                {
                    bar.IsVisible = on;
                }
            }
            else
            {
                var grid = new Grid();
                var bar = new Border
                {
                    Width = 2,
                    VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Stretch,
                    HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Left,
                    Margin = new Thickness(-6, 12, 0, 12),
                    CornerRadius = new CornerRadius(2),
                    Background = (IBrush)Application.Current!.Resources["DtAccentBrush"]!,
                    IsVisible = on,
                };
                grid.Children.Add(bar);
                var content = button.Content;
                button.Content = null;
                grid.Children.Add((Control)content!);
                button.Content = grid;
            }
        }
    }

    private void NavigateToCore(string tag)
    {
        // Avalonia 侧壳层 stage 用 ContentControl + CurrentPage 切换（WinUI 的
        // Frame.Navigate 无对应物；差异备案 D4 §0）。页面实例按需新建。
        object? page = tag switch
        {
            "projects" => new ProjectsPage(),
            "runtime" => new RuntimeSettingsPage(),
            "runtime-install" => new RuntimeInstallPage(),
            "git" => new GitIdentityPage(),
            "session" => new SessionManagerPage(),
            "settings" => new SettingsPage(),
            "about" => new AboutPage(),
            _ => null,
        };
        if (page is null || RootFrame.Content?.GetType() == page.GetType())
        {
            return;
        }
        // 关键：页面 XAML 绑定的是自身 VM 属性（{Binding VM.X}），必须把
        // DataContext 设为页面实例，否则继承 Window 的 ShellViewModel 导致
        // 全部绑定失效（按钮禁用/列表空/Tab 头显示类型名——GUI 冒烟实测）。
        if (page is Avalonia.Controls.Control fe)
        {
            fe.DataContext = fe;
        }
        RootFrame.Content = page;
        UpdateRailSelection(tag);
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
        VM.Dispose();
    }

    /// <summary>把颜色同步到按钮内容树里的所有自绘 Path（描边→Stroke；fill 图形→Fill）。</summary>
    private static void SyncIconBrushes(Visual root, IBrush brush)
    {
        // Avalonia 侧用 VisualTree.GetVisualChildren 遍历（WinUI 的 VisualTreeHelper
        // GetChildrenCount/GetChild 无对应物；差异备案 D4 §0）。
        foreach (var child in root.GetVisualChildren())
        {
            if (child is Avalonia.Controls.Shapes.Path path)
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
