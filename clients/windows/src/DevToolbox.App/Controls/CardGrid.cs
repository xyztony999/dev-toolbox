using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.Controls;

/// <summary>
/// 卡片容器（旧 .section/.plan-card/.task-card 语义）：套用 DtCardGrid 主题样式的 Grid。
/// </summary>
public sealed class CardGrid : Grid
{
    public CardGrid()
    {
        if (Application.Current.Resources.TryGetValue("DtCardGrid", out var value) && value is Style style)
        {
            Style = style;
        }
        HorizontalAlignment = HorizontalAlignment.Stretch;
    }
}
