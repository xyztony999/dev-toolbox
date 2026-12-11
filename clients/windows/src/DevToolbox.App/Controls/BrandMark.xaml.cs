using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DevToolbox.App.Controls;

/// <summary>品牌标识（BrandMark.vue 复刻；纯展示）。</summary>
public sealed partial class BrandMark : UserControl
{
    public static readonly DependencyProperty ForegroundBrushProperty = DependencyProperty.Register(
        nameof(ForegroundBrush), typeof(Brush), typeof(BrandMark), new PropertyMetadata(null, OnForegroundChanged));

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

    private static void OnForegroundChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
    }
}
