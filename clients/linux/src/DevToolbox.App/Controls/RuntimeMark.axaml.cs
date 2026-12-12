using DevToolbox.App.Controls.RuntimeMarkInternals;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Controls
{
    /// <summary>
    /// 运行时标识（RuntimeMark.vue 复刻）：key 归一化（golang→go 等）后渲染对应品牌图形；
    /// java 与未知工具回退首字母徽标（与旧版 fallback 规则一致）。纯展示控件。
    /// </summary>
    public sealed partial class RuntimeMark : UserControl
    {
        public static readonly StyledProperty<string?> RuntimeNameProperty =
            AvaloniaProperty.Register<RuntimeMark, string?>(nameof(RuntimeName), string.Empty);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == RuntimeNameProperty)
            {
                Render();
            }
        }

        public string RuntimeName
        {
            get => (string)GetValue(RuntimeNameProperty);
            set => SetValue(RuntimeNameProperty, value);
        }

        public RuntimeMark()
        {
            InitializeComponent();
            // 注意：不得设 DataContext = this——外部以 RuntimeName="{Binding Name}"
            // 绑定工具名，Self 化会让该绑定找 RuntimeMark 自身（无 Name 属性）
            // 而失败，图标恒为空（GUI 冒烟实测）。本控件 XAML 无绑定，Render()
            // 由 RuntimeName 属性变更与 Loaded 驱动。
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
            // Avalonia 侧圆角用 Border 承载（Grid 无 CornerRadius 属性；
            // WinUI 的 Grid.CornerRadius 亦不通用——差异备案 D4 §0）
            var fallback = new Border
            {
                Background = new SolidColorBrush(Colors.Gray),
                CornerRadius = new CornerRadius(3),
                Width = 18,
                Height = 18,
                Child = new TextBlock
                {
                    Text = label,
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Colors.White),
                    HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Center,
                    VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center,
                },
            };
            RootGrid.Children.Add(fallback);
        }

        /// <summary>

    }

    namespace RuntimeMarkInternals
    {

        /// <summary>
        /// 运行时把 SVG path 字符串转成 Path。Avalonia 侧用 PathGeometry 直接编译
        /// （WinUI 侧用 XamlReader.Load 解析 Data 迷你语言；Avalonia 的
        /// AvaloniaXamlLoader.Load 返回 void，不能作为表达式取值——差异备案 D4 §0）。
        /// </summary>
        public static class RuntimeMarkGeometryBuilder
        {
            public static Control? BuildPath(string data, string colorHex)
            {
                try
                {
                    var geometry = PathGeometry.Parse(data);
                    var path = new Avalonia.Controls.Shapes.Path
                    {
                        Width = 18,
                        Height = 18,
                        Stretch = Stretch.Uniform,
                        Fill = new SolidColorBrush(Color.Parse(colorHex)),
                        Data = geometry,
                    };
                    return path;
                }
                catch
                {
                    return null; // 图形解析失败回退首字母徽标
                }
            }
        }
    }
}
