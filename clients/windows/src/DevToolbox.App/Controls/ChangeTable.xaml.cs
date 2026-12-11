using DevToolbox.Client.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.Controls;

/// <summary>变更预览表（ChangeTable.vue 复刻）：展示服务端 dry-run 的 ConfigChange 列表。</summary>
public sealed partial class ChangeTable : UserControl
{
    public static readonly DependencyProperty ChangesProperty = DependencyProperty.Register(
        nameof(Changes), typeof(IReadOnlyList<GitConfigChange>), typeof(ChangeTable),
        new PropertyMetadata(null, (d, _) => ((ChangeTable)d).Reload()));

    public ChangeTable()
    {
        InitializeComponent();
    }

    /// <summary>变更列表（应用 Profile dryRun 的 changes 原样呈现）。</summary>
    public IReadOnlyList<GitConfigChange>? Changes
    {
        get => (IReadOnlyList<GitConfigChange>?)GetValue(ChangesProperty);
        set => SetValue(ChangesProperty, value);
    }

    private void Reload()
    {
        RowsList.ItemsSource = Changes ?? new List<GitConfigChange>();
    }
}
