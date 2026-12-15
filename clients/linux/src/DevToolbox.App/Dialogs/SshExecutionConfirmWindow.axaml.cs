using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DevToolbox.App.Dialogs;

/// <summary>
/// 代执行确认窗。正文只有别名、操作、命令或路径。
/// 允许 accept=true，拒绝 accept=false，不再套 confirm:true。
/// </summary>
public partial class SshExecutionConfirmWindow : Window
{
    public string ExecutionId { get; }
    public string Alias { get; }
    public string OpText { get; }
    public string CommandOrPath { get; }

    /// <summary>true 允许，false 拒绝，null 表示直接关掉、尚未决定。</summary>
    public bool? Accept { get; private set; }

    /// <summary>列表里已经处理过时关掉窗口，不再发一次确认。</summary>
    public bool Suppress { get; set; }

    public SshExecutionConfirmWindow(string executionId, string alias, string opText, string commandOrPath)
    {
        ExecutionId = executionId;
        Alias = alias;
        OpText = opText;
        CommandOrPath = string.IsNullOrWhiteSpace(commandOrPath) ? "—" : commandOrPath;
        InitializeComponent();
        DataContext = this;
    }

    private void OnAcceptClick(object? sender, RoutedEventArgs e)
    {
        Accept = true;
        Close();
    }

    private void OnRejectClick(object? sender, RoutedEventArgs e)
    {
        Accept = false;
        Close();
    }
}
