using DevToolbox.App.Services;
using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DevToolbox.App.Dialogs;

/// <summary>远程访问的短表单。主按钮写动作。私钥和口令只在控件里，确认后随请求发出。</summary>
public static class SshDialogs
{
    public static Task ShowGenerateAsync(SshAccessViewModel vm)
    {
        var purpose = PurposeBox();
        var algorithm = new ComboBox { Header = "算法", HorizontalAlignment = HorizontalAlignment.Stretch };
        algorithm.Items.Add(new Choice(SshCode.AlgorithmEd25519, "Ed25519"));
        algorithm.Items.Add(new Choice(SshCode.AlgorithmRsa, "RSA"));
        algorithm.SelectedIndex = 0;
        var error = ErrorLine();
        var dialog = Form("生成密钥", "生成", purpose, algorithm, error);
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                if (purpose.SelectedItem is not Choice pickedPurpose)
                {
                    Deny(args, error, "请选择用途。");
                    return;
                }
                var pickedAlgorithm = (algorithm.SelectedItem as Choice)?.Id ?? SshCode.AlgorithmEd25519;
                await vm.GenerateKeyAsync(pickedPurpose.Id, pickedAlgorithm);
            }
            catch (RpcException ex)
            {
                Deny(args, error, SshErrorTexts.Friendly(ex));
            }
            catch (Exception)
            {
                Deny(args, error, "没有完成。再试一次。");
            }
            finally
            {
                deferral.Complete();
            }
        };
        return DialogService.ShowAsync(dialog);
    }

    public static Task ShowImportAsync(SshAccessViewModel vm)
    {
        var purpose = PurposeBox();
        var keyBox = new TextBox
        {
            Header = "私钥",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 140,
            IsSpellCheckEnabled = false,
            PlaceholderText = "PEM 或 OpenSSH 私钥文本",
            FontFamily = new FontFamily("Consolas"),
        };
        var pick = new Button { Content = "选择文件", HorizontalAlignment = HorizontalAlignment.Left };
        var error = ErrorLine();
        pick.Click += async (_, _) =>
        {
            try
            {
                var text = await FilePickerService.OpenTextFileAsync("*");
                if (text is null)
                {
                    return;
                }
                if (text.Length > 256 * 1024)
                {
                    error.Text = "这个文件太大，不像私钥。换一个文件，或直接粘贴。";
                    error.Visibility = Visibility.Visible;
                    return;
                }
                keyBox.Text = text.Trim();
                error.Visibility = Visibility.Collapsed;
            }
            catch (Exception)
            {
                error.Text = "这个文件读不出来。换一个私钥文件，或直接粘贴。";
                error.Visibility = Visibility.Visible;
            }
        };
        var dialog = Form("导入密钥", "导入", purpose, keyBox, pick, error);
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                if (purpose.SelectedItem is not Choice pickedPurpose)
                {
                    Deny(args, error, "请选择用途。");
                    return;
                }
                var privateKey = keyBox.Text ?? string.Empty;
                if (string.IsNullOrWhiteSpace(privateKey))
                {
                    Deny(args, error, "请粘贴私钥，或选择一个私钥文件。");
                    return;
                }
                await vm.ImportKeyAsync(pickedPurpose.Id, privateKey.Trim());
                keyBox.Text = string.Empty;
            }
            catch (RpcException ex)
            {
                Deny(args, error, SshErrorTexts.Friendly(ex));
            }
            catch (Exception)
            {
                Deny(args, error, "没有完成。再试一次。");
            }
            finally
            {
                deferral.Complete();
            }
        };
        return DialogService.ShowAsync(dialog);
    }

    public static Task ShowHostAsync(SshAccessViewModel vm, SshHostRow? editing)
    {
        var alias = new TextBox { Header = "别名", Text = editing?.Alias ?? string.Empty };
        var address = new TextBox { Header = "地址", Text = editing?.Address ?? string.Empty };
        var port = new NumberBox
        {
            Header = "端口",
            Value = editing is { Port: > 0 } ? editing.Port : 22,
            Minimum = 1,
            Maximum = 65535,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            SmallChange = 1,
        };
        var login = new TextBox { Header = "登录用户", Text = editing?.LoginUser ?? string.Empty };
        var keys = KeyBox(vm.ActiveHostKeys, editing?.KeyId);
        var error = ErrorLine();
        var hint = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Style = HintStyle(),
            Text = keys.Items.Count == 0
                ? "还没有可用的主机登录密钥。先在「密钥」里生成或导入一把。"
                : string.Empty,
            Visibility = keys.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed,
        };
        if (editing is not null && keys.SelectedItem is null && !string.IsNullOrEmpty(editing.KeyId))
        {
            hint.Text = "原来的密钥已停用或不存在。改选一把可用的主机登录密钥。";
            hint.Visibility = Visibility.Visible;
        }
        var dialog = Form(editing is null ? "登记主机" : "修改主机", "保存", alias, address, port, login, keys, hint, error);
        dialog.IsPrimaryButtonEnabled = keys.Items.Count > 0;
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var aliasText = (alias.Text ?? string.Empty).Trim();
                if (!ValidAlias(aliasText, out var aliasError))
                {
                    Deny(args, error, aliasError);
                    return;
                }
                var addressText = (address.Text ?? string.Empty).Trim();
                if (addressText.Length == 0)
                {
                    Deny(args, error, "请填写地址。");
                    return;
                }
                var userText = (login.Text ?? string.Empty).Trim();
                if (userText.Length == 0)
                {
                    Deny(args, error, "请填写登录用户。");
                    return;
                }
                var portValue = (int)Math.Round(port.Value);
                if (portValue is < 1 or > 65535)
                {
                    Deny(args, error, "端口要在 1 到 65535 之间。");
                    return;
                }
                if (keys.SelectedItem is not Choice key)
                {
                    Deny(args, error, "请选择一把可用的主机登录密钥。");
                    return;
                }
                await vm.SaveHostAsync(editing?.Id, aliasText, addressText, portValue, userText, key.Id);
            }
            catch (RpcException ex)
            {
                Deny(args, error, SshErrorTexts.Friendly(ex));
            }
            catch (Exception)
            {
                Deny(args, error, "没有完成。再试一次。");
            }
            finally
            {
                deferral.Complete();
            }
        };
        return DialogService.ShowAsync(dialog);
    }

    public static Task ShowPasswordAsync(SshAccessViewModel vm, SshHostRow host)
    {
        var box = new PasswordBox { Header = "口令", PlaceholderText = "只发给服务，不会出现在列表里" };
        var error = ErrorLine();
        var dialog = Form($"保存「{host.Alias}」的口令", "保存口令", box, error);
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var password = box.Password ?? string.Empty;
                if (password.Length == 0)
                {
                    Deny(args, error, "请填写口令。");
                    return;
                }
                await vm.SetPasswordAsync(host.Id, password);
                box.Password = string.Empty;
            }
            catch (RpcException ex)
            {
                Deny(args, error, SshErrorTexts.Friendly(ex));
            }
            catch (Exception)
            {
                Deny(args, error, "没有完成。再试一次。");
            }
            finally
            {
                deferral.Complete();
            }
        };
        return DialogService.ShowAsync(dialog);
    }

    public static Task ShowRepoAsync(SshAccessViewModel vm, SshRepoRow? editing)
    {
        var platform = new TextBox { Header = "平台", Text = editing?.Platform ?? string.Empty };
        var account = new TextBox { Header = "账号或仓库", Text = editing?.AccountOrRepo ?? string.Empty };
        var keys = KeyBox(vm.ActiveRepoKeys, editing?.KeyId);
        var error = ErrorLine();
        var hint = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Style = HintStyle(),
            Text = "这里只记录本机对应关系，不会登录 GitHub。",
        };
        var missing = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Style = HintStyle(),
            Text = keys.Items.Count == 0 ? "还没有可用的仓库密钥。先在「密钥」里生成或导入一把。" : string.Empty,
            Visibility = keys.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed,
        };
        var dialog = Form(editing is null ? "登记仓库目标" : "修改仓库目标", "保存", hint, platform, account, keys, missing, error);
        dialog.IsPrimaryButtonEnabled = keys.Items.Count > 0;
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var platformText = (platform.Text ?? string.Empty).Trim();
                var accountText = (account.Text ?? string.Empty).Trim();
                if (platformText.Length == 0 || accountText.Length == 0)
                {
                    Deny(args, error, "请填写平台，以及账号或仓库。");
                    return;
                }
                if (keys.SelectedItem is not Choice key)
                {
                    Deny(args, error, "请选择一把可用的仓库密钥。");
                    return;
                }
                await vm.SaveRepoAsync(editing?.Id, platformText, accountText, key.Id);
            }
            catch (RpcException ex)
            {
                Deny(args, error, SshErrorTexts.Friendly(ex));
            }
            catch (Exception)
            {
                Deny(args, error, "没有完成。再试一次。");
            }
            finally
            {
                deferral.Complete();
            }
        };
        return DialogService.ShowAsync(dialog);
    }

    public static Task ShowGrantAsync(SshAccessViewModel vm, SshGrantRow? editing)
    {
        var hosts = new ComboBox { Header = "主机别名", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var host in vm.EnabledHosts)
        {
            hosts.Items.Add(new Choice(host.Alias, host.Alias));
        }
        if (editing is not null)
        {
            hosts.Items.Clear();
            hosts.Items.Add(new Choice(editing.HostAlias, editing.HostAlias));
            hosts.SelectedIndex = 0;
            hosts.IsEnabled = false;
        }
        else if (hosts.Items.Count > 0)
        {
            hosts.SelectedIndex = 0;
        }
        var probe = OpBox("测试连通", SshCode.OpProbe, editing);
        var exec = OpBox("执行命令", SshCode.OpExec, editing);
        var upload = OpBox("上传文件", SshCode.OpUpload, editing);
        var download = OpBox("下载文件", SshCode.OpDownload, editing);
        var error = ErrorLine();
        var missing = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Style = HintStyle(),
            Text = hosts.Items.Count == 0 ? "还没有启用的主机。先在「主机」里登记。" : string.Empty,
            Visibility = hosts.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed,
        };
        var dialog = Form(editing is null ? "新增授权" : "修改授权范围", editing is null ? "新增" : "保存", hosts, missing, probe, exec, upload, download, error);
        dialog.IsPrimaryButtonEnabled = hosts.Items.Count > 0;
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                if (hosts.SelectedItem is not Choice host)
                {
                    Deny(args, error, "请选择一台启用的主机。");
                    return;
                }
                var ops = new List<string>();
                if (probe.IsChecked == true) ops.Add(SshCode.OpProbe);
                if (exec.IsChecked == true) ops.Add(SshCode.OpExec);
                if (upload.IsChecked == true) ops.Add(SshCode.OpUpload);
                if (download.IsChecked == true) ops.Add(SshCode.OpDownload);
                if (ops.Count == 0)
                {
                    Deny(args, error, "至少勾一项。");
                    return;
                }
                if (editing is null)
                {
                    await vm.CreateGrantAsync(host.Id, ops);
                }
                else
                {
                    await vm.UpdateGrantAsync(editing.Id, ops);
                }
            }
            catch (RpcException ex)
            {
                Deny(args, error, SshErrorTexts.Friendly(ex));
            }
            catch (Exception)
            {
                Deny(args, error, "没有完成。再试一次。");
            }
            finally
            {
                deferral.Complete();
            }
        };
        return DialogService.ShowAsync(dialog);
    }

    private static ComboBox PurposeBox()
    {
        var box = new ComboBox { Header = "用途", HorizontalAlignment = HorizontalAlignment.Stretch };
        box.Items.Add(new Choice(SshCode.PurposeHostLogin, "主机登录"));
        box.Items.Add(new Choice(SshCode.PurposeRepo, "仓库"));
        box.SelectedIndex = 0;
        return box;
    }

    private static ComboBox KeyBox(IReadOnlyList<SshKey> keys, string? selectedId)
    {
        var box = new ComboBox { Header = "密钥", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var key in keys)
        {
            var choice = new Choice(key.Id, $"{SshText.Algorithm(key.Algorithm)} · {SshText.KeyPrefix(key.PublicKey)}");
            box.Items.Add(choice);
            if (!string.IsNullOrEmpty(selectedId) && key.Id == selectedId)
            {
                box.SelectedItem = choice;
            }
        }
        if (box.SelectedItem is null && box.Items.Count > 0)
        {
            box.SelectedIndex = 0;
        }
        return box;
    }

    private static CheckBox OpBox(string label, string code, SshGrantRow? editing)
        => new()
        {
            Content = label,
            IsChecked = editing?.Ops.Contains(code) == true,
        };

    private static ContentDialog Form(string title, string action, params UIElement[] fields)
    {
        var panel = new StackPanel { Spacing = 10, MinWidth = 420 };
        foreach (var field in fields)
        {
            panel.Children.Add(field);
        }
        return new ContentDialog
        {
            Title = title,
            Content = panel,
            PrimaryButtonText = action,
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
        };
    }

    private static TextBlock ErrorLine() => new()
    {
        TextWrapping = TextWrapping.Wrap,
        Visibility = Visibility.Collapsed,
        Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xC4, 0x2B, 0x1C)),
    };

    private static Style HintStyle()
    {
        if (Application.Current.Resources.TryGetValue("DtMutedText", out var style) && style is Style found)
        {
            return found;
        }
        return new Style(typeof(TextBlock));
    }

    private static void Deny(ContentDialogButtonClickEventArgs args, TextBlock error, string message)
    {
        args.Cancel = true;
        error.Text = message;
        error.Visibility = Visibility.Visible;
    }

    private static bool ValidAlias(string alias, out string error)
    {
        if (alias.Length == 0)
        {
            error = "请填写别名。";
            return false;
        }
        if (alias.Length > 64 || !IsAliasChar(alias[0], first: true))
        {
            error = "别名要用字母或数字开头，后面只含字母、数字、下划线和连字符，最长 64 位。";
            return false;
        }
        for (var i = 1; i < alias.Length; i++)
        {
            if (!IsAliasChar(alias[i], first: false))
            {
                error = "别名要用字母或数字开头，后面只含字母、数字、下划线和连字符，最长 64 位。";
                return false;
            }
        }
        error = string.Empty;
        return true;
    }

    private static bool IsAliasChar(char value, bool first)
    {
        var letterOrDigit = value is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9';
        return first ? letterOrDigit : letterOrDigit || value is '_' or '-';
    }

    private sealed class Choice
    {
        public Choice(string id, string label)
        {
            Id = id;
            Label = label;
        }

        public string Id { get; }
        public string Label { get; }
        public override string ToString() => Label;
    }
}
