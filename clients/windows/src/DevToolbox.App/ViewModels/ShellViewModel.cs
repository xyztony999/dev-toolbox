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
/// event.settings 订阅（其他出口改了设置这里跟着变）、主题偏好应用。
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

    public ShellViewModel()
    {
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _rpc.Client.ConnectionStateChanged += OnConnectionStateChanged;
        _rpc.Client.InstallEvent += OnInstallEvent;
        _rpc.Client.SettingsChanged += OnSettingsChanged;
        _rpc.Client.BlockingError += OnBlockingError;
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
            }
        }
        catch (RpcException)
        {
            // 设置读取失败不阻断壳层；页面自会呈现各自错误
        }
    }

    /// <summary>页面级设置读取（复用壳层最近一次 settings.get 结果的 revision 基线）。</summary>
    public ClientSettingsView? CurrentSettings => _settings;

    public void Dispose()
    {
        _rpc.Client.ConnectionStateChanged -= OnConnectionStateChanged;
        _rpc.Client.InstallEvent -= OnInstallEvent;
        _rpc.Client.SettingsChanged -= OnSettingsChanged;
        _rpc.Client.BlockingError -= OnBlockingError;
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
