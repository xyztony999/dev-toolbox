using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevToolbox.App.Services;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
// VM 计算属性 UpdateCheckStatus（D4 §13 要求的属性名）与 Core 常量类 UpdateCheckStatus 同名，
// 用别名保持常量单一来源
using UpdateStatus = DevToolbox.Client.Core.Models.UpdateCheckStatus;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 关于页（D4 §13）：版本/这台机器/来源三区块（旧 AboutView.vue 等价）；
/// v1.2 检查更新增量：检查按钮、五态结果呈现、顶部提示条与「打开发布页」。
/// 服务端 message 是界面直显的唯一文案来源，不二次包装（ER-04 / Gate 1 W-2）。
/// </summary>
public sealed partial class AboutViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;

    public const string RepoUrl = "https://github.com/xyztony999/dev-toolbox";

    [ObservableProperty]
    private ClientInfo? _info;

    [ObservableProperty]
    private CheckUpdateResult? _updateResult;

    [ObservableProperty]
    private bool _isChecking;

    public string VersionText => Info is null ? "正在读取…" : $"DevToolbox {Info.Version}";

    public string ClientVersionText => string.IsNullOrEmpty(Info?.Version) ? "正在读取…" : Info.Version;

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

    partial void OnUpdateResultChanged(CheckUpdateResult? value) => RaiseUpdateChanged();

    partial void OnIsCheckingChanged(bool value) => RaiseUpdateChanged();

    private void RaiseUpdateChanged()
    {
        OnPropertyChanged(nameof(UpdateCheckStatus));
        OnPropertyChanged(nameof(HasUpdate));
        OnPropertyChanged(nameof(IsCheckingUpdate));
        OnPropertyChanged(nameof(HasFailure));
        OnPropertyChanged(nameof(HasUnknownResult));
        OnPropertyChanged(nameof(UpdateStatusText));
        OnPropertyChanged(nameof(HasStatusText));
        OnPropertyChanged(nameof(ReleaseUrl));
        OnPropertyChanged(nameof(HasReleaseUrl));
        OnPropertyChanged(nameof(UpdateMessage));
        OnPropertyChanged(nameof(UpdateBannerText));
        OnPropertyChanged(nameof(ShowUpdateBanner));
    }

    private void OnUpdateStoreChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(UpdateCheckStore.BannerVisible)
            or nameof(UpdateCheckStore.UpdateSource)
            or nameof(UpdateCheckStore.Latest)
            or null)
        {
            OnPropertyChanged(nameof(ShowUpdateBanner));
            OnPropertyChanged(nameof(UpdateBannerText));
        }
    }

    // ---- 检查更新计算属性（D4 §13 v1.2，与 WinUI3 侧同名同语义）----

    /// <summary>app.updateCheckStatus 原始值（upToDate | updateAvailable | unknown | failed）。</summary>
    public string UpdateCheckStatus => UpdateResult?.Status ?? string.Empty;

    /// <summary>本次运行内（含自动检查）最新结果为 updateAvailable。</summary>
    public bool HasUpdate => UpdateCheckStatus == UpdateStatus.UpdateAvailable;

    /// <summary>检查进行中：按钮禁用并显示不确定进度条。</summary>
    public bool IsCheckingUpdate => IsChecking;

    /// <summary>检查失败（status=failed）：Warning 通知条直显服务端 message。</summary>
    public bool HasFailure => UpdateCheckStatus == UpdateStatus.Failed;

    /// <summary>无法判断（status=unknown）：按服务端 message 直显。</summary>
    public bool HasUnknownResult => UpdateCheckStatus == UpdateStatus.Unknown;

    /// <summary>
    /// 结果行文案（D4 §13 各状态呈现）：检查中/已是最新/有新版本按模板；无法判断直显服务端
    /// message（表外 message 同样直显原文不包装，Gate 1 W-2）；失败走 Warning 通知条，此处留空。
    /// </summary>
    public string UpdateStatusText => IsChecking
        ? "正在检查更新…"
        : UpdateResult?.Status switch
        {
            UpdateStatus.UpToDate => $"已是最新版本（{UpdateResult.CurrentVersion}）。",
            UpdateStatus.UpdateAvailable => $"发现新版本 {UpdateResult.LatestVersion}，发布于 {FormatDate(UpdateResult.PublishedAt)}。",
            UpdateStatus.Unknown => UpdateResult.Message ?? "暂时没法判断有没有更新。",
            _ => string.Empty,
        };

    public bool HasStatusText => !string.IsNullOrWhiteSpace(UpdateStatusText);

    /// <summary>具体版本发布页（仅 updateAvailable 保证有值；W-1 裁定：unknown/failed 时不出现按钮）。</summary>
    public string? ReleaseUrl => HasUpdate ? UpdateResult?.ReleaseUrl : null;

    public bool HasReleaseUrl => !string.IsNullOrWhiteSpace(ReleaseUrl);

    /// <summary>服务端人话原因（failed 状态经 Warning 通知条直显）。</summary>
    public string UpdateMessage => UpdateResult?.Message ?? string.Empty;

    /// <summary>顶部提示条（A-3 自定义通知条）：本次运行内检查结果 updateAvailable 时显示；关闭标记为 UI 过程数据。</summary>
    public bool ShowUpdateBanner => UpdateCheckStore.Instance.BannerVisible;

    /// <summary>提示条文案取粘性来源（UpdateSource）：后续手动检查 unknown/failed 不把提示条文案掏空。</summary>
    public string UpdateBannerText => UpdateCheckStore.Instance.UpdateSource is { } r
        && r.Status == UpdateStatus.UpdateAvailable
        ? $"发现新版本 {r.LatestVersion}，发布于 {FormatDate(r.PublishedAt)}。"
        : string.Empty;

    /// <summary>宿主行：按运行平台如实标注（WinUI3 侧为 Windows App SDK，本侧为 Avalonia）。</summary>
    public string HostText =>
        System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Linux)
            ? "Avalonia 原生客户端（Linux，X11/Wayland）"
            : "Avalonia 原生客户端";

    /// <summary>服务进程信息（握手结果；未连接时为空）。</summary>
    public string ServiceText
    {
        get
        {
            var hello = RpcService.Instance.Client.LastHello;
            return hello is null ? "未连接" : $"dev-toolbox serve（v{hello.ServiceVersion}，pid {hello.Instance?.Pid}）";
        }
    }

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

    /// <summary>发布时间 RFC3339 → 本地日期（D4 §13「发布于 {publishedAt 日期}」）。</summary>
    private static string FormatDate(string? rfc3339)
    {
        if (string.IsNullOrWhiteSpace(rfc3339))
        {
            return "未知日期";
        }
        if (DateTimeOffset.TryParse(rfc3339, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time))
        {
            return time.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        return rfc3339;
    }

    public AboutViewModel()
    {
        UpdateCheckStore.Instance.PropertyChanged += OnUpdateStoreChanged;
    }

    /// <summary>
    /// 页面离开时解除对共享更新状态的订阅。页面随导航重建，而 UpdateCheckStore 是进程单例——
    /// 不解除的话旧 VM 会一直被它持有并继续收到通知（每次进关于页泄漏一个实例）。
    /// </summary>
    public void Detach() => UpdateCheckStore.Instance.PropertyChanged -= OnUpdateStoreChanged;

    public Task LoadAsync() => RunExclusiveAsync(async () =>
    {
        Info = await _rpc.InvokeAsync<ClientInfo>(Op.AppInfo);
        // 回显本次运行内已有的检查结果（壳层自动检查先于进入本页时同样呈现）
        UpdateResult = UpdateCheckStore.Instance.Latest;
    });

    /// <summary>手动检查更新（app.checkUpdate trigger=manual：恒实时请求，不受自动开关影响）。</summary>
    [RelayCommand]
    private Task CheckUpdateAsync() => RunExclusiveAsync(async () =>
    {
        IsChecking = true;
        try
        {
            var result = await _rpc.InvokeAsync<CheckUpdateResult>(
                Op.AppCheckUpdate, new { trigger = UpdateCheckTrigger.Manual });
            if (result is not null)
            {
                UpdateResult = result;
                UpdateCheckStore.Instance.ApplyResult(result);
            }
        }
        finally
        {
            IsChecking = false;
        }
    });

    /// <summary>关闭顶部提示条：本次运行内不再出现（重启后若仍有新版本继续显示）。</summary>
    public void DismissBanner() => UpdateCheckStore.Instance.DismissBanner();

    /// <summary>查看项目主页（app.open kind=repo；白名单外会被服务端拒绝，错误直显）。</summary>
    public Task OpenRepoAsync(string target) => RunExclusiveAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.AppOpen, new { kind = "repo", target });
    });

    /// <summary>打开发布页（app.open kind=repo target=releaseUrl，复用既有白名单通道）。</summary>
    public Task OpenReleaseAsync() => HasReleaseUrl ? OpenRepoAsync(ReleaseUrl!) : Task.CompletedTask;
}
