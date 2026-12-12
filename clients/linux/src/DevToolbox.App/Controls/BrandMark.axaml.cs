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
    public static readonly StyledProperty<Brush?> ForegroundBrushProperty =
        AvaloniaProperty.Register<BrandMark, Brush?>(nameof(ForegroundBrush));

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
        Loaded += (_, _) => ForegroundBrush ??= (Brush)Application.Current.Resources["ApplicationForegroundThemeBrush"];
    }

    public Brush? ForegroundBrush
    {
        get => (Brush?)GetValue(ForegroundBrushProperty);
        set => SetValue(ForegroundBrushProperty, value);
    }

}
