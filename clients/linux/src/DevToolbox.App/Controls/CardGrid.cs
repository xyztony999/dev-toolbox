using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Controls;

/// <summary>
/// 卡片容器（旧 .section/.plan-card/.task-card 语义）：套用 DtCardGrid 主题样式的 Grid。
/// </summary>
public sealed class CardGrid : Grid
{
    public CardGrid()
    {
        // Avalonia 侧 Grid 无 Style 属性（WinUI FrameworkElement.Style）：卡片视觉改由
        // ThemeResources.axaml 的 DtCard* 资源与 XAML 侧 Classes 承载（差异备案 D4 §0）。
        _ = Application.Current?.Resources.TryGetValue("DtCardGrid", out _);
        HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Stretch;
    }
}
