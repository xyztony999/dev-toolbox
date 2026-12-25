using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using DevToolbox.Client.Core.Theme;
using DevToolbox.App.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 壳层状态（D4 §3）：接入握手（连接中/失败可重试/版本不配对阻断）、断线重连 InfoBar、
/// event.settings 订阅（其他出口改了设置这里跟着变）、主题偏好应用、
/// 自动检查更新（握手后延迟 5s、trigger=auto、每次运行至多一次、失败静默）与 rail「关于」红点状态。
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private readonly RpcService _rpc = RpcService.Instance;
    private readonly DispatcherQueue _dispatcher;
    private ClientSettingsView? _settings;

    public InstallTaskStore TaskStore { get; } = new();

    public Microsoft.UI.Xaml.Visibility NotIsConnectedPhase => IsConnectedPhase ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    public Microsoft.UI.Xaml.Visibility WhenIsConnectingPhase => IsConnectingPhase ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility HasTextPhaseDetail => string.IsNullOrWhiteSpace(PhaseDetail) ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    public Microsoft.UI.Xaml.Visibility WhenIsFailedPhase => IsFailedPhase ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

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

    /// <summary>
    /// rail「关于」项红点状态（D4 §3 v1.5）：本次运行内任一检查结果 status=updateAvailable（自动或手动）点亮；
    /// status=upToDate 或关闭「启动后自动检查更新」开关时熄灭。rail 按钮绑定计算属性 AboutBadgeVisible。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AboutBadgeVisible))]
    private bool _hasUpdateAvailable;

    public Microsoft.UI.Xaml.Visibility AboutBadgeVisible => HasUpdateAvailable
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;

    /// <summary>自动检查触发标记：每次运行至多一次，断线重连不重复触发（D4 §3）。</summary>
    private bool _autoUpdateCheckScheduled;

    /// <summary>上一次同步到的「启动后自动检查更新」开关值（null = 本次运行尚未同步过）；只用来识别「开→关」这一次迁移。</summary>
    private bool? _autoCheckKnown;

    public ShellViewModel()
    {
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _rpc.Client.ConnectionStateChanged += OnConnectionStateChanged;
        _rpc.Client.InstallEvent += OnInstallEvent;
        _rpc.Client.SettingsChanged += OnSettingsChanged;
        _rpc.Client.BlockingError += OnBlockingError;
        UpdateCheckStore.Instance.Changed += OnUpdateStoreChanged;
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
        _dispatcher.TryEnqueue(async () =>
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
        => _dispatcher.TryEnqueue(() => TaskStore.ApplyEvent(e));

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
        => _dispatcher.TryEnqueue(async () =>
        {
            await ReloadSettingsAsync().ConfigureAwait(true);
        });

    private void OnBlockingError(object? sender, RpcException ex)
        => _dispatcher.TryEnqueue(async () =>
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
                // 只有「开→关」这一次迁移才清除红点与提示条：清除是「关闭开关」这个动作的语义（D4 §3 v1.7、D0 §6）。
                // 不能按「开关当前为关」来清——否则关闭期间手动检查点亮的红点，会被之后任何一次设置同步（如改主题）抹掉。
                // 本出口与其他出口的关闭动作都会到达这里（后者经 event.settings 重拉）。
                var autoCheck = _settings.AutoCheckUpdates;
                if (_autoCheckKnown == true && !autoCheck)
                {
                    UpdateCheckStore.Instance.Clear();
                }
                _autoCheckKnown = autoCheck;
            }
        }
        catch (RpcException)
        {
            // 设置读取失败不阻断壳层；页面自会呈现各自错误
        }
    }

    /// <summary>
    /// 握手成功后延迟 5 秒发起一次 app.checkUpdate（trigger=auto；D4 §3 v1.5）。
    /// 不阻塞界面（后台异步）；每次运行至多一次，断线重连不重复触发；结果只驱动壳层红点，
    /// 其余状态（含 failed/unknown）静默。窗口与开关门禁在服务端，客户端照常调用。
    /// </summary>
    private void ScheduleAutoUpdateCheck()
    {
        if (_autoUpdateCheckScheduled)
        {
            return;
        }
        _autoUpdateCheckScheduled = true;
        _ = RunAutoUpdateCheckAsync();
    }

    private async Task RunAutoUpdateCheckAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            var result = await _rpc.Client.InvokeAsync<CheckUpdateResult>(Op.AppCheckUpdate, new { trigger = "auto" });
            if (result is not null)
            {
                // updateAvailable 点亮红点（若在关于页则同显提示条）；upToDate 清除；failed/unknown 静默
                UpdateCheckStore.Instance.Apply(result);
            }
        }
        catch (Exception)
        {
            // 自动检查失败静默（D0 规则 4）：不弹提示、不改界面
        }
    }

    private void OnUpdateStoreChanged(object? sender, EventArgs e)
        => _dispatcher.TryEnqueue(() => HasUpdateAvailable = UpdateCheckStore.Instance.HasUpdate);

    /// <summary>页面级设置读取（复用壳层最近一次 settings.get 结果的 revision 基线）。</summary>
    public ClientSettingsView? CurrentSettings => _settings;

    public void Dispose()
    {
        _rpc.Client.ConnectionStateChanged -= OnConnectionStateChanged;
        _rpc.Client.InstallEvent -= OnInstallEvent;
        _rpc.Client.SettingsChanged -= OnSettingsChanged;
        _rpc.Client.BlockingError -= OnBlockingError;
        UpdateCheckStore.Instance.Changed -= OnUpdateStoreChanged;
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
