using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using DevToolbox.Client.Core.Theme;
using DevToolbox.App.Services;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 壳层状态（D4 §3）：接入握手（连接中/失败可重试/版本不配对阻断）、断线重连 InfoBar、
/// event.settings 订阅（其他出口改了设置这里跟着变）、主题偏好应用；
/// v1.2 增量：握手后延迟 5 秒自动检查更新（每次运行至多一次）与 rail「关于」项红点。
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private readonly RpcService _rpc = RpcService.Instance;
    private readonly Avalonia.Threading.Dispatcher _dispatcher;
    private ClientSettingsView? _settings;

    /// <summary>自动检查触发守卫：每次运行至多一次，重连/重试不重复触发（D4 §3 v1.2）。</summary>
    private bool _autoCheckScheduled;
    private CancellationTokenSource? _autoCheckCts;

    public InstallTaskStore TaskStore { get; } = new();

    public bool NotIsConnectedPhase => !(IsConnectedPhase);
    public bool WhenIsConnectingPhase => IsConnectingPhase;
    public bool HasTextPhaseDetail => !(string.IsNullOrWhiteSpace(PhaseDetail));
    public bool WhenIsFailedPhase => IsFailedPhase;
    [ObservableProperty]
    private ShellPhase _phase = ShellPhase.Connecting;

    [ObservableProperty]
    private string _phaseText = "正在连接 DevToolbox 服务…";

    [ObservableProperty]
    private string _phaseDetail = string.Empty;

    [ObservableProperty]
    private string _versionMismatch = string.Empty;

    /// <summary>断线重连提示（D4 §3：连接断了 InfoBar，重连成功自动消失）。</summary>
    [ObservableProperty]
    private bool _isReconnecting;

    [ObservableProperty]
    private string _reconnectText = "与服务的连接断了。正在重连…";

    [ObservableProperty]
    private string _pageTitle = "项目";

    public ShellViewModel()
    {
        _dispatcher = Avalonia.Threading.Dispatcher.UIThread;
        _rpc.Client.ConnectionStateChanged += OnConnectionStateChanged;
        _rpc.Client.InstallEvent += OnInstallEvent;
        _rpc.Client.SettingsChanged += OnSettingsChanged;
        _rpc.Client.BlockingError += OnBlockingError;
        UpdateCheckStore.Instance.PropertyChanged += OnUpdateCheckStoreChanged;
    }

    /// <summary>rail「关于」项红点（8px Ellipse 承载，差异备案 A-11）由共享检查状态驱动。</summary>
    public bool AboutBadgeVisible => UpdateCheckStore.Instance.BadgeVisible;

    private void OnUpdateCheckStoreChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(UpdateCheckStore.BadgeVisible) or null)
        {
            OnPropertyChanged(nameof(AboutBadgeVisible));
        }
    }

    // 壳层呈现阶段（接入层三态 + 连接成功隐藏接入层）
    public bool IsConnectingPhase => Phase == ShellPhase.Connecting;
    public bool IsFailedPhase => Phase == ShellPhase.Failed;
    public bool IsConnectedPhase => Phase == ShellPhase.Connected;

    partial void OnPhaseChanged(ShellPhase value)
    {
        OnPropertyChanged(nameof(IsConnectingPhase));
        OnPropertyChanged(nameof(IsFailedPhase));
        OnPropertyChanged(nameof(IsConnectedPhase));
    }

    /// <summary>启动接入：连接 + 首次设置读取 + 订阅。</summary>
    public async Task InitializeAsync()
    {
        try
        {
            await _rpc.ConnectAsync();
            await ReloadSettingsAsync();
            await _rpc.Client.SubscribeAsync("install");
            await _rpc.Client.SubscribeAsync("settings");
            Phase = ShellPhase.Connected;
            PhaseText = string.Empty;
            ScheduleAutoUpdateCheck();
        }
        catch (RpcException ex)
        {
            await HandleConnectFailureAsync(ex);
        }
        catch (Exception ex)
        {
            // 管道/取消等非契约异常同样落到失败态（带重试入口），不能停在连接中
            Phase = ShellPhase.Failed;
            PhaseText = "DevToolbox 服务没有启动起来。点重试再连接一次。";
            PhaseDetail = ex.Message;
        }
    }

    [RelayCommand]
    private async Task RetryAsync()
    {
        Phase = ShellPhase.Connecting;
        PhaseText = "正在连接 DevToolbox 服务…";
        VersionMismatch = string.Empty;
        await InitializeAsync();
    }

    private async Task HandleConnectFailureAsync(RpcException ex)
    {
        if (ex.Code == RpcErrorCodes.VersionMismatch)
        {
            VersionMismatch = ex.Message;
            Phase = ShellPhase.Blocked;
            PhaseText = "版本不配对，无法接入服务。";
            return;
        }
        Phase = ShellPhase.Failed;
        PhaseText = "DevToolbox 服务没有启动起来。点重试再连接一次。";
        PhaseDetail = ex.Message;
    }

    private void OnConnectionStateChanged(object? sender, RpcConnectionEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            switch (e.State)
            {
                case RpcConnectionState.Reconnecting:
                    IsReconnecting = true;
                    break;
                case RpcConnectionState.Connected:
                    IsReconnecting = false;
                    // 重连后对齐设置真值（其他出口可能已改）
                    await ReloadSettingsAsync().ConfigureAwait(true);
                    break;
                case RpcConnectionState.Disconnected:
                    IsReconnecting = false;
                    break;
            }
        });
    }

    private void OnInstallEvent(object? sender, InstallEventArgs e)
        => Avalonia.Threading.Dispatcher.UIThread.Post(() => TaskStore.ApplyEvent(e));

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
        => Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            await ReloadSettingsAsync().ConfigureAwait(true);
        });

    private void OnBlockingError(object? sender, RpcException ex)
        => Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            await HandleConnectFailureAsync(ex).ConfigureAwait(true);
            Phase = ShellPhase.Blocked;
        });

    private async Task ReloadSettingsAsync()
    {
        try
        {
            _settings = await _rpc.Client.InvokeAsync<ClientSettingsView>(Op.SettingsGet).ConfigureAwait(true);
            if (_settings is not null)
            {
                ThemeService.Instance.Apply(_settings.Theme, _settings.CustomAccent);
                // 自动检查开关真值同步（event.settings 到达或重连后重拉即走此路，
                // 其他出口关闭开关时本出口红点/提示条随之清除——D4 §3 v1.2）
                UpdateCheckStore.Instance.ApplyAutoCheckEnabled(_settings.AutoCheckUpdates);
            }
        }
        catch (RpcException)
        {
            // 设置读取失败不阻断壳层；页面自会呈现各自错误
        }
    }

    /// <summary>页面级设置读取（复用壳层最近一次 settings.get 结果的 revision 基线）。</summary>
    public ClientSettingsView? CurrentSettings => _settings;

    /// <summary>
    /// 自动检查更新（D4 §3 v1.2）：握手成功后延迟 5 秒发起一次 app.checkUpdate（trigger=auto），
    /// 后台异步不阻塞界面；每次运行至多一次、重连不重复触发；窗口判定与开关门禁在服务端；
    /// 失败静默（D0 规则 4），只有 updateAvailable 点亮红点。
    /// </summary>
    private void ScheduleAutoUpdateCheck()
    {
        if (_autoCheckScheduled)
        {
            return;
        }
        _autoCheckScheduled = true;
        _autoCheckCts = new CancellationTokenSource();
        _ = RunAutoUpdateCheckAsync(_autoCheckCts.Token);
    }

    private async Task RunAutoUpdateCheckAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        try
        {
            var result = await _rpc.Client.InvokeAsync<CheckUpdateResult>(
                Op.AppCheckUpdate, new { trigger = UpdateCheckTrigger.Auto }, token).ConfigureAwait(true);
            if (result is not null)
            {
                UpdateCheckStore.Instance.ApplyResult(result);
            }
        }
        catch (Exception)
        {
            // 自动检查失败静默：不弹提示、不点亮红点（D0 规则 4）；重连后也不补触发
        }
    }

    public void Dispose()
    {
        _rpc.Client.ConnectionStateChanged -= OnConnectionStateChanged;
        _rpc.Client.InstallEvent -= OnInstallEvent;
        _rpc.Client.SettingsChanged -= OnSettingsChanged;
        _rpc.Client.BlockingError -= OnBlockingError;
        UpdateCheckStore.Instance.PropertyChanged -= OnUpdateCheckStoreChanged;
        try
        {
            _autoCheckCts?.Cancel();
            _autoCheckCts?.Dispose();
        }
        catch
        {
        }
        _rpc.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
    }
}

public enum ShellPhase
{
    Connecting,
    Connected,
    Failed,
    Blocked,
}
