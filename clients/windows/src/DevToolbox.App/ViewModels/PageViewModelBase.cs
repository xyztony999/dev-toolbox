using CommunityToolkit.Mvvm.ComponentModel;
using DevToolbox.Client.Core.Rpc;

namespace DevToolbox.App.ViewModels;

/// <summary>页面 VM 公共基座：忙碌互斥 + 错误文案。</summary>
public abstract partial class PageViewModelBase : ObservableObject
{
    [ObservableProperty]
    private string _errorText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private bool _busy;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorText);

    partial void OnErrorTextChanged(string value) => OnPropertyChanged(nameof(HasError));

    /// <summary>同一时刻只允许一个请求（沿承旧视图 pending 语义：其余按钮置灰）。</summary>
    public async Task RunExclusiveAsync(Func<Task> action, bool clearError = true)
    {
        if (Busy)
        {
            return;
        }
        Busy = true;
        if (clearError)
        {
            ErrorText = string.Empty;
        }
        try
        {
            await action();
        }
        catch (RpcException ex)
        {
            ErrorText = ErrorTexts.Friendly(ex);
        }
        catch (Exception ex)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }
}

/// <summary>
/// 服务端错误文案（GitIdentity.vue friendlyError 迁移）：错误码是「码: 英文说明」形态，
/// 能落到具体做法的几条翻成人话，其余原样显示。
/// </summary>
public static class ErrorTexts
{
    public static string Friendly(RpcException ex)
    {
        var raw = ex.DisplayText;
        return raw switch
        {
            var s when s.Contains("GIT_DIRECTORY_BOUND", StringComparison.Ordinal) => $"这个目录已经绑定了「{ExtractBound(s)}」。要换身份，先解绑它。",
            var s when s.Contains("GIT_NOT_A_REPOSITORY", StringComparison.Ordinal) => "这个路径不是 Git 仓库",
            var s when s.Contains("GIT_REPO_NOT_FOUND", StringComparison.Ordinal) => "找不到这个仓库，请确认路径",
            var s when s.Contains("GIT_PROFILE_NOT_FOUND", StringComparison.Ordinal) => "找不到这个档案，请重新选择",
            var s when s.Contains("GIT_PROFILE_INVALID", StringComparison.Ordinal) => "档案需要姓名和邮箱才能生成 OpenPGP 密钥",
            var s when s.Contains("GIT_KEYGEN_TOOL_MISSING", StringComparison.Ordinal) => "本机没有检测到密钥工具（gpg / ssh-keygen），请安装后再试",
            var s when s.Contains("GIT_KEYGEN_TOOL_FAILED", StringComparison.Ordinal) => "本机密钥工具执行失败，请查看详情后重试",
            var s when s.Contains("GIT_KEYGEN_PARAMS_INVALID", StringComparison.Ordinal) => "密钥参数不合法，请检查类型、算法和路径",
            var s when s.Contains("GIT_KEYGEN_PASSPHRASE_REJECTED", StringComparison.Ordinal) => "口令不符合工具要求，请换一组后再试",
            var s when s.Contains("GIT_KEY_NOT_FOUND", StringComparison.Ordinal) => "找不到这把密钥，请刷新列表",
            var s when s.Contains("GIT_KEY_EXPORT_PATH_INVALID", StringComparison.Ordinal) => "导出路径无效，或父目录不存在",
            var s when s.Contains("GIT_KEY_EXPORT_EXISTS", StringComparison.Ordinal) => "目标文件已存在",
            var s when s.Contains("GIT_KEYGEN_PROFILE_WRITE_FAILED", StringComparison.Ordinal) => "密钥已生成，但档案签名字段未能写入",
            var s when s.Contains("GIT_DIR_INVALID", StringComparison.Ordinal) => "请先填写要绑定的目录",
            var s when s.Contains("GIT_CREDENTIAL_REJECTED", StringComparison.Ordinal)
                => "凭据没有被接受：请检查 host、用户名、令牌是否填写正确，然后重试",
            var s when s.Contains("GIT_CREDENTIAL_HELPER_UNAVAILABLE", StringComparison.Ordinal)
                => "本机还没有配置凭据 helper（git config credential.helper），请配置一个（如 Git for Windows 自带的 manager）再试",
            var s when s.Contains("CONFIRMATION_REQUIRED", StringComparison.Ordinal) => "这个操作需要确认后才能执行",
            _ => raw,
        };
    }

    private static string ExtractBound(string raw)
    {
        // "GIT_DIRECTORY_BOUND: ... bound to <id>"
        const string marker = "bound to ";
        var index = raw.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0)
        {
            return "?";
        }
        var rest = raw[(index + marker.Length)..].TrimEnd('.', ' ');
        return rest.Split(' ')[0];
    }
}
