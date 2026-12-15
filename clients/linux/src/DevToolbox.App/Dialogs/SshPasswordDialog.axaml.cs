using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DevToolbox.App.Dialogs;

/// <summary>保存或清除口令。对话框只出现别名，不出现地址。</summary>
public partial class SshPasswordDialog : Window
{
    private readonly bool _clear;
    private string _password = string.Empty;

    public bool Confirmed { get; private set; }

    public SshPasswordDialog(string alias, bool clear)
    {
        _clear = clear;
        InitializeComponent();
        Title = clear ? "清除口令" : "设置口令";
        Prompt.Text = clear ? $"清除「{alias}」的口令？" : $"为「{alias}」保存口令。";
        PasswordBox.IsVisible = !clear;
        PrimaryButton.Content = clear ? "清除口令" : "保存口令";
    }

    public string TakePassword()
    {
        var value = _password;
        _password = string.Empty;
        return value;
    }

    private void OnPrimaryClick(object? sender, RoutedEventArgs e)
    {
        if (!_clear)
        {
            var text = PasswordBox.Text ?? string.Empty;
            if (text.Length == 0)
            {
                FormError.Text = "请填写口令。";
                FormError.IsVisible = true;
                return;
            }
            _password = text;
            PasswordBox.Text = string.Empty;
        }
        Confirmed = true;
        Close();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        PasswordBox.Text = string.Empty;
        _password = string.Empty;
        Confirmed = false;
        Close();
    }
}
