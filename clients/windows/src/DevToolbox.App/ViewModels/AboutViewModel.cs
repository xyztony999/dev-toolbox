using CommunityToolkit.Mvvm.ComponentModel;
using DevToolbox.App.Services;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 关于页（D4 §13）：版本/这台机器/来源三区块（旧 AboutView.vue 等价）+ 检查更新（v1.5）——
/// 顶部提示条、检查按钮（进行中禁用 + ProgressRing）、各状态结果行、「打开发布页」（有新版本时才出现）。
/// 服务端 message 直显不包装（ER-04 / Gate 1 W-2）；提示条与壳层红点共用 UpdateCheckStore。
/// 界面只绑计算属性（WU-04：DTO 不进 XAML，可空深路径在此扁平化）。
/// </summary>
public sealed partial class AboutViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;

    public const string RepoUrl = "https://github.com/xyztony999/dev-toolbox";

    [ObservableProperty]
    private ClientInfo? _info;

    /// <summary>检查进行中（按钮禁用 + ProgressRing；重复点击经 Busy 互斥无效）。</summary>
    [ObservableProperty]
    private bool _isChecking;

    /// <summary>本页最近一次手动检查结果（结果行与失败提示条的数据源；DTO 不进 XAML）。</summary>
    [ObservableProperty]
    private CheckUpdateResult? _updateResult;

    public AboutViewModel()
    {
        // 共享状态变化（壳层自动检查 / 关闭开关 / 其他出口同步）→ 刷新提示条相关绑定
        UpdateCheckStore.Instance.Changed += OnUpdateStoreChanged;
    }

    /// <summary>页面卸载时解除共享状态订阅（页面随导航重建，避免旧 VM 泄漏回调）。</summary>
    public void Detach() => UpdateCheckStore.Instance.Changed -= OnUpdateStoreChanged;

    private void OnUpdateStoreChanged(object? sender, EventArgs e) => NotifyUpdateCheckChanged();

    public string VersionText => Info is null ? "正在读取…" : $"DevToolbox {Info.Version}";

    public string ClientVersionText => string.IsNullOrEmpty(Info?.Version) ? "正在读取…" : Info.Version;

    /// <summary>项目扫描规则的版本。变了就说明识别仓库和版本要求的办法更新过，旧扫描结果建议重扫。</summary>
    public string ScannerText => string.IsNullOrEmpty(Info?.ScanToolVersion) ? "正在读取…" : $"第 {Info.ScanToolVersion} 版";

    public string OsArch => FormatOs(Info?.Os, Info?.Arch);

    partial void OnInfoChanged(ClientInfo? value)
    {
        OnPropertyChanged(nameof(VersionText));
        OnPropertyChanged(nameof(ClientVersionText));
        OnPropertyChanged(nameof(ScannerText));
        OnPropertyChanged(nameof(OsArch));
        OnPropertyChanged(nameof(ServiceText));
    }

    /// <summary>服务进程信息（握手结果；未连接时为空）。</summary>
    public string ServiceText
    {
        get
        {
            var hello = RpcService.Instance.Client.LastHello;
            return hello is null ? "未连接" : $"dev-toolbox serve（v{hello.ServiceVersion}，pid {hello.Instance?.Pid}）";
        }
    }

    /// <summary>宿主行：旧客户端是「Go WebView」，WinUI3 客户端如实标注。</summary>
    public string HostText => "WinUI3 原生客户端（Windows App SDK）";

    private static string FormatOs(string? os, string? arch)
    {
        if (string.IsNullOrEmpty(os) && string.IsNullOrEmpty(arch))
        {
            return "正在读取…";
        }
        var osName = os switch
        {
            "windows" => "Windows",
            "linux" => "Linux",
            "darwin" => "macOS",
            null or "" => "未知系统",
            _ => os,
        };
        var archName = arch switch
        {
            "amd64" => "x64",
            "386" => "x86",
            "arm64" => "ARM64",
            null or "" => "",
            _ => arch,
        };
        return string.IsNullOrEmpty(archName) ? osName : $"{osName} · {archName}";
    }

    public Task LoadAsync() => RunExclusiveAsync(async () =>
    {
        Info = await _rpc.InvokeAsync<ClientInfo>(Op.AppInfo);
    });

    /// <summary>查看项目主页（app.open kind=repo；白名单外会被服务端拒绝，错误直显）。</summary>
    public Task OpenRepoAsync(string target) => RunExclusiveAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.AppOpen, new { kind = "repo", target });
    });

    // ---- 检查更新（D4 §13 v1.5） ----

    /// <summary>检查状态字符串（app.updateCheckStatus：upToDate/updateAvailable/unknown/failed；未检查为空）。</summary>
    public string UpdateCheckStatus => UpdateResult?.Status ?? string.Empty;

    /// <summary>结果里的当下服务版本（「已是最新版本（x.y.z）」插值用）。</summary>
    public string CurrentVersionText => UpdateResult?.CurrentVersion ?? string.Empty;

    /// <summary>服务端 message 直显（failed/unknown 的人话原因与下一步；表外 message 同样直显原文，不包装）。</summary>
    public string UpdateMessage => UpdateResult?.Message ?? string.Empty;

    /// <summary>具体版本发布页（app.open kind=repo 白名单内）。</summary>
    public string ReleaseUrl => UpdateResult?.ReleaseUrl ?? string.Empty;

    /// <summary>检查失败（failed）→ 失败 InfoBar 直显服务端 message，保留检查按钮供重试。</summary>
    public bool HasFailure => UpdateCheckStatus == "failed";

    /// <summary>
    /// 结果行的「打开发布页」只在有新版本时出现（D4 §13 五态表：按钮属于 updateAvailable 一行）。
    /// 不能只看 releaseUrl 非空——upToDate 的结果同样带着当前版本的发布页（契约 §4.4.2b）。
    /// </summary>
    public bool HasReleaseUrl => UpdateCheckStatus == "updateAvailable" && !string.IsNullOrWhiteSpace(ReleaseUrl);

    /// <summary>结果行文案：检查中/已是最新/发现新版本；unknown 直显服务端 message；failed 走失败 InfoBar 不占这行。</summary>
    public string UpdateStatusText
    {
        get
        {
            if (IsChecking)
            {
                return "正在检查更新…";
            }
            return UpdateCheckStatus switch
            {
                "upToDate" => string.IsNullOrWhiteSpace(CurrentVersionText)
                    ? "已是最新版本。"
                    : $"已是最新版本（{CurrentVersionText}）。",
                "updateAvailable" => DescribeUpdate(UpdateResult),
                "unknown" => UpdateMessage,
                _ => string.Empty,
            };
        }
    }

    public bool HasStatusLine => !string.IsNullOrWhiteSpace(UpdateStatusText);

    /// <summary>检查进行中禁用按钮（防抖：重复点击另经 Busy 互斥兜底）。</summary>
    public bool CanCheckNow => !IsChecking;

    public Microsoft.UI.Xaml.Visibility CheckingVis => IsChecking
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;

    /// <summary>顶部提示条：本次运行内检查结果为 updateAvailable 且未被用户点掉时显示（重启恢复）。</summary>
    public bool UpdateBannerOpen => UpdateCheckStore.Instance.HasUpdate && !UpdateCheckStore.Instance.BannerDismissed;

    /// <summary>提示条文案（共享状态里最近一次 updateAvailable 结果；含壳层自动检查）。</summary>
    public string UpdateBannerText => DescribeUpdate(UpdateCheckStore.Instance.Update);

    /// <summary>用户点掉提示条：本次运行内不再出现（红点保留，PageSpec §3）。</summary>
    public void DismissBanner() => UpdateCheckStore.Instance.DismissBanner();

    partial void OnIsCheckingChanged(bool value) => NotifyUpdateCheckChanged();

    partial void OnUpdateResultChanged(CheckUpdateResult? value) => NotifyUpdateCheckChanged();

    private void NotifyUpdateCheckChanged()
    {
        OnPropertyChanged(nameof(UpdateCheckStatus));
        OnPropertyChanged(nameof(CurrentVersionText));
        OnPropertyChanged(nameof(UpdateMessage));
        OnPropertyChanged(nameof(ReleaseUrl));
        OnPropertyChanged(nameof(HasFailure));
        OnPropertyChanged(nameof(HasReleaseUrl));
        OnPropertyChanged(nameof(UpdateStatusText));
        OnPropertyChanged(nameof(HasStatusLine));
        OnPropertyChanged(nameof(CanCheckNow));
        OnPropertyChanged(nameof(CheckingVis));
        OnPropertyChanged(nameof(UpdateBannerOpen));
        OnPropertyChanged(nameof(UpdateBannerText));
    }

    /// <summary>「发现新版本 {version}，发布于 {日期}。」（publishedAt 解析不出时省略日期段，契约保证有值、仅兜底）。</summary>
    private static string DescribeUpdate(CheckUpdateResult? result)
    {
        if (result is null)
        {
            return string.Empty;
        }
        var head = string.IsNullOrWhiteSpace(result.LatestVersion) ? "发现新版本" : $"发现新版本 {result.LatestVersion}";
        var date = FormatDate(result.PublishedAt);
        return string.IsNullOrWhiteSpace(date) ? $"{head}。" : $"{head}，发布于 {date}。";
    }

    private static string FormatDate(string? publishedAt)
    {
        if (string.IsNullOrWhiteSpace(publishedAt))
        {
            return string.Empty;
        }
        return DateTimeOffset.TryParse(publishedAt, out var parsed)
            ? parsed.ToLocalTime().ToString("yyyy-MM-dd")
            : string.Empty;
    }

    /// <summary>
    /// 手动检查更新（trigger=manual 恒实时请求；窗口与开关门禁在服务端，客户端只触发与展示）。
    /// 结果同步进 UpdateCheckStore：updateAvailable 点亮壳层红点与提示条，upToDate 清除。
    /// </summary>
    public Task CheckUpdateAsync() => RunExclusiveAsync(async () =>
    {
        IsChecking = true;
        try
        {
            var result = await _rpc.InvokeAsync<CheckUpdateResult>(Op.AppCheckUpdate, new { trigger = "manual" });
            if (result is not null)
            {
                UpdateResult = result;
                UpdateCheckStore.Instance.Apply(result);
            }
        }
        finally
        {
            IsChecking = false;
        }
    });

    /// <summary>
    /// 打开发布页（app.open kind=repo，复用既有白名单通道）。页面随导航重建，本页的 UpdateResult 可能还是空的，
    /// 而顶部提示条显示的是共享状态里的结果（多半来自壳层自动检查）——提示条上的按钮要打开的是那一版，
    /// 所以先取共享状态里的新版本页，没有再取本页手动检查的结果页；两处都没有就不动作。
    /// </summary>
    public Task OpenReleasePageAsync() => RunExclusiveAsync(async () =>
    {
        var target = UpdateCheckStore.Instance.Update?.ReleaseUrl;
        if (string.IsNullOrWhiteSpace(target))
        {
            target = ReleaseUrl;
        }
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }
        await _rpc.InvokeAsync(Op.AppOpen, new { kind = "repo", target });
    });
}
