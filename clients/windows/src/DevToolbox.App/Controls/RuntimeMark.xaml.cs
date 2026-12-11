using DevToolbox.App.Controls.RuntimeMarkInternals;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DevToolbox.App.Controls
{
    /// <summary>
    /// 运行时标识（RuntimeMark.vue 复刻）：key 归一化（golang→go 等）后渲染对应品牌图形；
    /// java 与未知工具回退首字母徽标（与旧版 fallback 规则一致）。纯展示控件。
    /// </summary>
    public sealed partial class RuntimeMark : UserControl
    {
        public static readonly DependencyProperty RuntimeNameProperty = DependencyProperty.Register(
            nameof(RuntimeName), typeof(string), typeof(RuntimeMark),
            new PropertyMetadata(string.Empty, (d, _) => ((RuntimeMark)d).Render()));

        public string RuntimeName
        {
            get => (string)GetValue(RuntimeNameProperty);
            set => SetValue(RuntimeNameProperty, value);
        }

        public RuntimeMark()
        {
            InitializeComponent();
            Loaded += (_, _) => Render();
        }

        private void Render()
        {
            RootGrid.Children.Clear();
            var key = RuntimeLogos.NormalizeKey(RuntimeName ?? string.Empty);
            if (RuntimeLogos.Logos.TryGetValue(key, out var logo))
            {
                var path = RuntimeMarkGeometryBuilder.BuildPath(logo.Path, logo.Color);
                if (path is not null)
                {
                    RootGrid.Children.Add(path);
                    return;
                }
            }
            // 回退：首字母徽标（RuntimeMark.vue .fallback 语义）
            var name = RuntimeName ?? string.Empty;
            var label = name.Length == 0 ? "·" : name[..1].ToUpperInvariant();
            var fallback = new Grid
            {
                Background = new SolidColorBrush(Microsoft.UI.Colors.Gray),
                CornerRadius = new CornerRadius(3),
                Width = 18,
                Height = 18,
            };
            fallback.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 10,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
            RootGrid.Children.Add(fallback);
        }
    }

    namespace RuntimeMarkInternals
    {
        /// <summary>运行时把 SVG path 字符串转成 Path（WinUI 的 Data 迷你语言在 XAML 解析期支持）。</summary>
        public static class RuntimeMarkGeometryBuilder
        {
            public static UIElement? BuildPath(string data, string colorHex)
            {
                try
                {
                    var xaml =
                        "<Path xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                        "Width='18' Height='18' Stretch='Uniform' " +
                        $"Fill='{colorHex}' Data='{System.Security.SecurityElement.Escape(data)}'/>";
                    return Microsoft.UI.Xaml.Markup.XamlReader.Load(xaml) as UIElement;
                }
                catch
                {
                    return null; // 图形解析失败回退首字母徽标
                }
            }
        }
    }
}
