using DevToolbox.Client.Core.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DevToolbox.App.Controls;

/// <summary>变更预览表（ChangeTable.vue 复刻）：展示服务端 dry-run 的 ConfigChange 列表。</summary>
public sealed partial class ChangeTable : UserControl
{
    // 同上：变更响应走 OnPropertyChanged（Avalonia 11.2.3 无 notifying 回调重载）。
    public static readonly StyledProperty<IReadOnlyList<GitConfigChange>?> ChangesProperty =
        AvaloniaProperty.Register<ChangeTable, IReadOnlyList<GitConfigChange>?>(nameof(Changes));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ChangesProperty)
        {
            Reload();
        }
    }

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
