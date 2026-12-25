using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Controls;

/// <summary>InfoBar 等价控件（D4 §0 A-3）：Severity 用左边色点区分。</summary>
public partial class NoticeBar : UserControl
{
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<NoticeBar, bool>(nameof(IsOpen));

    public static readonly StyledProperty<bool> IsClosableProperty =
        AvaloniaProperty.Register<NoticeBar, bool>(nameof(IsClosable), true);

    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<NoticeBar, string?>(nameof(Message));

    public static readonly StyledProperty<string> SeverityProperty =
        AvaloniaProperty.Register<NoticeBar, string>(nameof(Severity), "Informational");

    /// <summary>动作按钮文字（v1.2 检查更新增量：WinUI InfoBar action button 的等价承载；空=不显示）。</summary>
    public static readonly StyledProperty<string?> ActionLabelProperty =
        AvaloniaProperty.Register<NoticeBar, string?>(nameof(ActionLabel));

    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public bool IsClosable
    {
        get => GetValue(IsClosableProperty);
        set => SetValue(IsClosableProperty, value);
    }

    public string? Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    /// <summary>标题（WinUI InfoBar.Title 的等价承载）。</summary>
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<NoticeBar, string?>(nameof(Title));

    /// <summary>标题是否非空（XAML 直接绑 IsVisible）。</summary>
    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>动作按钮文字；非空时按钮可见。</summary>
    public string? ActionLabel
    {
        get => GetValue(ActionLabelProperty);
        set => SetValue(ActionLabelProperty, value);
    }

    /// <summary>动作按钮被点（宿主按业务处置，如打开发布页）。</summary>
    public event EventHandler? ActionRequested;

    /// <summary>用户点关闭（IsOpen 置 false 后触发；宿主借此同步 VM 过程状态，如提示条本次运行内不再出现）。</summary>
    public event EventHandler? Closed;

    public string Severity
    {
        get => GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    public NoticeBar()
    {
        InitializeComponent();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TitleProperty)
        {
            // HasTitle 是普通 CLR 属性：经 AvaloniaObject 的通知通道广播
            // 通知 HasTitle（CLR 属性）变化
            OnTitleChangedForBinding();
        }
        if (change.Property == SeverityProperty || change.Property == MessageProperty)
        {
            ApplySeverity();
        }
        if (change.Property == ActionLabelProperty)
        {
            ApplyActionLabel();
        }
    }

    private void OnTitleChangedForBinding()
    {
        // 触发 XAML 对 HasTitle 的重新求值（Avalonia 对 CLR 属性支持有限，
        // 故在 Title 变化时同步刷新可见性呈现）。
        TitleText.IsVisible = !string.IsNullOrWhiteSpace(Title);
    }

    private void ApplyActionLabel()
    {
        if (ActionButton is null)
        {
            return;
        }
        ActionButton.Content = ActionLabel;
        ActionButton.IsVisible = !string.IsNullOrWhiteSpace(ActionLabel);
    }

    private void ApplySeverity()
    {
        if (Dot is null)
        {
            return;
        }
        Dot.Background = Severity switch
        {
            "Error" => new SolidColorBrush(Color.Parse("#B3261E")),
            "Warning" => new SolidColorBrush(Color.Parse("#B7791F")),
            "Success" => new SolidColorBrush(Color.Parse("#2E7D32")),
            _ => new SolidColorBrush(Color.Parse("#4A6E8A")),
        };
    }

    private void OnCloseClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        IsOpen = false;
        Closed?.Invoke(this, EventArgs.Empty);
    }

    private void OnActionClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => ActionRequested?.Invoke(this, EventArgs.Empty);

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        // 初始即带 ActionLabel 的场景（绑定未先行变更时补一次呈现）
        ApplyActionLabel();
    }
}
