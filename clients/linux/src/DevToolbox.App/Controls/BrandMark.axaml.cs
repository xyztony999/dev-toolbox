using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Controls;

/// <summary>品牌标识（BrandMark.vue 复刻；纯展示）。</summary>
public sealed partial class BrandMark : UserControl
{
    // Avalonia 11.2.3 的 Register 无 notifying 回调重载：变更响应走 OnPropertyChanged
    // （WinUI 侧 DependencyProperty 的 PropertyMetadata 回调形态在本侧不适用）。
    // 默认值=品牌陶土色：不再依赖 Loaded 时机的资源查找（WinUI 的
    // ApplicationForegroundThemeBrush 键在 Avalonia 不存在，曾致 Fill=null 白块）
    public static readonly StyledProperty<Brush?> ForegroundBrushProperty =
        AvaloniaProperty.Register<BrandMark, Brush?>(
            nameof(ForegroundBrush), new SolidColorBrush(Color.Parse("#a34b2a")));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ForegroundBrushProperty)
        {
            InvalidateVisual();
        }
    }

    public BrandMark()
    {
        InitializeComponent();
        Loaded += (_, _) => ForegroundBrush ??= (Brush)Application.Current.Resources["DtRailInkBrush"];
    }

    public Brush? ForegroundBrush
    {
        get => (Brush?)GetValue(ForegroundBrushProperty);
        set => SetValue(ForegroundBrushProperty, value);
    }

}
