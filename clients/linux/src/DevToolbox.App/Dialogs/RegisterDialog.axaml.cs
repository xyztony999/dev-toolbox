using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DevToolbox.App.Dialogs;

/// <summary>登记对话框的展示数据（DisplayName 双向绑定）。</summary>
public partial class RegisterDialogModel : ObservableObject
{
    private string _displayName = string.Empty;

    /// <summary>项目显示名称（可改；默认取扫描候选名）。</summary>
    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }
}

/// <summary>
/// 项目登记对话框（D4 §4 扫描登记流；WinUI 侧为页内 ContentDialog，Avalonia 侧为
/// 独立 Window——差异备案 D4 §0 A-2）。宽度按 v1.2 裁定收窄（默认窗口下完整可用）。
/// </summary>
public partial class RegisterDialog : Window
{
    public RegisterDialogModel Model { get; } = new();

    /// <summary>用户点了「登记」为 true；取消/关闭为 false。</summary>
    public bool Confirmed { get; private set; }

    public RegisterDialog()
    {
        InitializeComponent();
        DataContext = Model;
    }

    private void OnPrimaryClick(object? sender, RoutedEventArgs e)
    {
        Confirmed = true;
        Close();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Confirmed = false;
        Close();
    }
}
