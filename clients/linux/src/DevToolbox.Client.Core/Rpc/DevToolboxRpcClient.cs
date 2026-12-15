using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text.Json;

namespace DevToolbox.Client.Core.Rpc;

/// <summary>通道连接状态（ipc.connectionState 的客户端呈现：connected / disconnected；重连中单独标注）。</summary>
public enum RpcConnectionState
{
    Disconnected,
    Connecting,
    Connected,
    Reconnecting,
}

/// <summary>连接状态变化参数。</summary>
public sealed class RpcConnectionEventArgs : EventArgs
{
    public RpcConnectionState State { get; }
    public string? Message { get; }

    public RpcConnectionEventArgs(RpcConnectionState state, string? message = null)
    {
        State = state;
        Message = message;
    }
}

/// <summary>event.install 通知参数（D3 §4.5：params 与 runtimeinstall.Event 逐一等价）。</summary>
public sealed class InstallEventArgs : EventArgs
{
    public ulong Sequence { get; }
    public string TaskId { get; }
    public Models.InstallTask Task { get; }

    public InstallEventArgs(ulong sequence, string taskId, Models.InstallTask task)
    {
        Sequence = sequence;
        TaskId = taskId;
        Task = task;
    }
}

/// <summary>event.settings 通知参数（提示重拉 settings.get）。</summary>
public sealed class SettingsChangedEventArgs : EventArgs
{
    public ulong Revision { get; }

    public SettingsChangedEventArgs(ulong revision) => Revision = revision;
}

/// <summary>event.sshConfirm 通知参数。只有别名、操作和命令或路径，没有地址、口令、私钥。</summary>
public sealed class SshConfirmEventArgs : EventArgs
{
    public Models.SshConfirmNotice Notice { get; }

    public SshConfirmEventArgs(Models.SshConfirmNotice notice) => Notice = notice;
}

/// <summary>
/// Unix domain socket JSON-RPC 客户端（F4；与 Windows 侧命名管道客户端在 D3 契约层平行，差异仅传输）。
/// 接入序列（D3 §5.1）：connect → service.hello（版本配对，第一帧）→ 业务方法 / channel.subscribe
/// → service.ping 保活（≤15s）→ 断开；断线自动重连并重握手、重订阅（事件不补发，
/// 重连后以 runtime.install.status 对齐）。
/// </summary>
public sealed class DevToolboxRpcClient : IAsyncDisposable
{
    private readonly RpcClientOptions _options;
    private readonly Func<CancellationToken, Task>? _launchService;

    private readonly object _gate = new();
    private readonly Dictionary<string, TaskCompletionSource<JsonElement>> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _subscriptions = new(StringComparer.Ordinal); // eventType -> subscriptionId

    private NetworkStream? _pipe;
    private FrameReader? _reader;
    private FrameWriter? _writer;
    private readonly CancellationTokenSource _masterCts = new();
    private CancellationTokenSource? _connCts;
    private Task[]? _connLoops;
    private int _connected;
    private int _reconnectRunning;
    private int _disposed;
    private SynchronizationContext? _uiContext;

    /// <summary>连接状态变化（壳层据此显示“连接断了，正在重连…”InfoBar）。</summary>
    public event EventHandler<RpcConnectionEventArgs>? ConnectionStateChanged;

    /// <summary>event.install 通知（安装进度推送，语义与旧 runtime.install.events 一致）。</summary>
    public event EventHandler<InstallEventArgs>? InstallEvent;

    /// <summary>event.settings 通知（设置变更提示，收到即重拉 settings.get）。</summary>
    public event EventHandler<SettingsChangedEventArgs>? SettingsChanged;

    /// <summary>event.sshConfirm 通知（代执行等待本机确认）。</summary>
    public event EventHandler<SshConfirmEventArgs>? SshConfirmReceived;

    /// <summary>版本不配对等阻断性错误（UI 呈现阻断页，不再自动重连）。</summary>
    public event EventHandler<RpcException>? BlockingError;

    private CancellationToken MasterToken => _masterCts.Token;

    public DevToolboxRpcClient(RpcClientOptions? options = null, Func<CancellationToken, Task>? launchService = null)
    {
        _options = options ?? new RpcClientOptions();
        _launchService = launchService;
    }

    public RpcClientOptions Options => _options;
    public bool IsConnected => Volatile.Read(ref _connected) == 1;

    /// <summary>最近一次握手结果（服务版本/pid；关于页与服务状态呈现用）。</summary>
    public Models.HelloResult? LastHello { get; private set; }

    private void RaiseState(RpcConnectionState state, string? message = null)
    {
        Post(() => ConnectionStateChanged?.Invoke(this, new RpcConnectionEventArgs(state, message)));
    }

    private void Post(Action action)
    {
        var context = _uiContext;
        if (context is not null && !SynchronizationContext.Current?.Equals(context) == true)
        {
            context.Post(_ => action(), null);
        }
        else if (context is not null)
        {
            action();
        }
        else
        {
            Task.Run(action);
        }
    }

    /// <summary>捕获 UI 线程上下文：事件回调将投递回 UI 线程。须在 UI 线程首次调用。</summary>
    public void CaptureUiContext()
    {
        var context = UiContextFromCurrent();
        if (context is not null)
        {
            _uiContext = context;
        }
    }

    /// <summary>
    /// 仅捕获 WinUI DispatcherQueue 同步上下文（App 事件需回 UI 线程）；
    /// 测试宿主的同步上下文（如 xunit AsyncTestSyncContext）不捕获，事件走线程池投递。
    /// </summary>
    private static SynchronizationContext? UiContextFromCurrent()
    {
        var context = SynchronizationContext.Current;
        if (context is not null && context.GetType().Name.Contains("DispatcherQueue", StringComparison.Ordinal))
        {
            return context;
        }
        return null;
    }

    // ---- 连接与握手 ----

    /// <summary>
    /// 连接服务：先连既有端点（失败可拉起服务进程再轮询就绪），随后发送 service.hello。
    /// VERSION_MISMATCH 视为阻断（抛出并触发 BlockingError）。
    /// </summary>
    public async Task<Models.HelloResult> ConnectAsync(CancellationToken cancellationToken = default, bool launchIfNeeded = true)
    {
        RaiseState(RpcConnectionState.Connecting);
        var pipe = await TryConnectAsync(cancellationToken, launchIfNeeded).ConfigureAwait(false)
            ?? throw new RpcException(RpcErrorCodes.ServiceUnavailable, "DevToolbox 服务没有启动起来。请重试；若仍失败，先运行 dev-toolbox serve 再打开本客户端。");

        _uiContext ??= UiContextFromCurrent();
        var writer = new FrameWriter(pipe, _options.MaxFrameBytes);
        var reader = new FrameReader(pipe, _options.MaxFrameBytes);

        var hello = await HelloAsync(writer, reader, cancellationToken).ConfigureAwait(false);

        StartConnectionLoops(pipe, writer, reader);

        LastHello = hello;
        RaiseState(RpcConnectionState.Connected);
        return hello;
    }

    private void StartConnectionLoops(NetworkStream pipe, FrameWriter writer, FrameReader reader)
    {
        lock (_gate)
        {
            _pipe = pipe;
            _writer = writer;
            _reader = reader;
            Volatile.Write(ref _connected, 1);
        }
        _connCts = CancellationTokenSource.CreateLinkedTokenSource(_masterCts.Token);
        _connLoops = new[]
        {
            Task.Run(() => ReadLoopAsync(_connCts.Token), CancellationToken.None),
            Task.Run(() => KeepAliveLoopAsync(_connCts.Token), CancellationToken.None),
        };
    }

    private async Task<NetworkStream?> TryConnectAsync(CancellationToken ct, bool launchIfNeeded)
    {
        var deadline = DateTime.UtcNow + _options.ConnectTimeout;
        bool launched = !launchIfNeeded;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            // Unix domain socket 拨号（D-LNX-1）：端点路径由 D-LNX-2 回退链解析；
            // 单次拨号给 2s 超时，整体受 _options.ConnectTimeout 约束（轮询 + 拉起）。
            var endpoint = UnixTransport.ResolveEndpointPath(_options.PipeName);
            try
            {
                return await UnixTransport.ConnectAsync(endpoint, TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or SocketException or RpcException or ObjectDisposedException)
            {
                // UnixTransport.ConnectAsync 失败路径已自行释放 socket；此处只做
                // 轮询/拉起推进，不重复 Dispose（重复释放会抛 ObjectDisposedException）。
                if (!launched && _launchService is not null)
                {
                    launched = true;
                    try
                    {
                        await _launchService(ct).ConfigureAwait(false);
                    }
                    catch (Exception launchEx)
                    {
                        throw new RpcException(
                            RpcErrorCodes.ServiceUnavailable,
                            $"DevToolbox 服务拉起失败（{launchEx.Message}）。请先运行 dev-toolbox serve，再点重试。",
                            -32000);
                    }
                }
                if (DateTime.UtcNow >= deadline)
                {
                    return null;
                }
                await Task.Delay(300, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task<Models.HelloResult> HelloAsync(FrameWriter writer, FrameReader reader, CancellationToken ct)
    {
        // 第一帧必须是 service.hello（D-IPC-5）
        var request = new
        {
            jsonrpc = "2.0",
            id = Guid.NewGuid().ToString("N"),
            method = Op.ServiceHello,
            @params = new { clientKind = _options.ClientKind, clientVersion = _options.ClientVersion },
        };
        await writer.WriteFrameAsync(JsonSerializer.SerializeToElement(request, RpcJson.Options), ct).ConfigureAwait(false);

        while (true)
        {
            using var doc = await reader.ReadFrameAsync(ct).ConfigureAwait(false)
                ?? throw new IOException("服务在握手阶段关闭了连接。");
            var root = doc.RootElement;
            if (root.TryGetProperty("method", out _))
            {
                continue; // 通知不可能是握手响应
            }
            if (root.TryGetProperty("error", out var error))
            {
                var (code, message, _, partial) = ParseError(error);
                throw new RpcException(code, message, -32000, partial);
            }
            var result = root.GetProperty("result");
            var hello = result.Deserialize<Models.HelloResult>(RpcJson.Options)
                ?? throw new RpcException(RpcErrorCodes.OperationFailed, "握手响应无法解析。");
            if (string.Equals(hello.Compat, "mismatch", StringComparison.OrdinalIgnoreCase))
            {
                throw new RpcException(
                    RpcErrorCodes.VersionMismatch,
                    $"客户端与服务版本不配对（服务 {hello.ServiceVersion}）。请升级客户端或服务后重试。",
                    -32000);
            }
            return hello;
        }
    }

    // ---- 请求 ----

    /// <summary>调用 RPC 方法；payload 以 camelCase 序列化（与 Go 服务字段对齐）。</summary>
    public async Task<JsonElement> InvokeAsync(string method, object? payload = null, CancellationToken cancellationToken = default)
    {
        if (!IsConnected || _writer is null)
        {
            throw new RpcException(RpcErrorCodes.ServiceUnavailable, "还没有连接上 DevToolbox 服务。等连接恢复后再试一次。");
        }
        string id = Guid.NewGuid().ToString("N");
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new
        {
            jsonrpc = "2.0",
            id,
            method,
            @params = payload ?? (object)new { },
        };
        var element = JsonSerializer.SerializeToElement(request, RpcJson.Options);

        lock (_gate)
        {
            _pending[id] = tcs;
        }

        var registration = cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
        try
        {
            await _writer.WriteFrameAsync(element, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lock (_gate)
            {
                _pending.Remove(id);
            }
            HandleDisconnect("请求发送失败，正在重连…");
            throw;
        }

        try
        {
            return await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            registration.Dispose();
            lock (_gate)
            {
                _pending.Remove(id);
            }
        }
    }

    public async Task<T?> InvokeAsync<T>(string method, object? payload = null, CancellationToken cancellationToken = default)
        where T : class
    {
        var element = await InvokeAsync(method, payload, cancellationToken).ConfigureAwait(false);
        return RpcJson.Deserialize<T>(element);
    }

    // ---- 订阅 ----

    /// <summary>订阅事件通知（eventType: install|settings；topic 可空，预留按 taskId 过滤）。</summary>
    public async Task<string> SubscribeAsync(string eventType, string? topic = null, CancellationToken cancellationToken = default)
    {
        var result = await InvokeAsync<Models.SubscribeResult>(
            Op.ChannelSubscribe, new { eventType, topic }, cancellationToken).ConfigureAwait(false)
            ?? throw new RpcException(RpcErrorCodes.OperationFailed, "订阅请求没有返回结果。");
        lock (_gate)
        {
            _subscriptions[eventType] = result.SubscriptionId;
        }
        return result.SubscriptionId;
    }

    /// <summary>退订（SUBSCRIPTION_NOT_FOUND 幂等友好，可安全重试）。</summary>
    public async Task UnsubscribeAsync(string subscriptionId, CancellationToken cancellationToken = default)
    {
        await InvokeAsync(Op.ChannelUnsubscribe, new { subscriptionId }, cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            var entry = _subscriptions.FirstOrDefault(kvp => kvp.Value == subscriptionId);
            if (entry.Key is not null)
            {
                _subscriptions.Remove(entry.Key);
            }
        }
    }

    /// <summary>退订某类型当前订阅（无订阅时静默返回）。</summary>
    public async Task UnsubscribeKindAsync(string eventType, CancellationToken cancellationToken = default)
    {
        string? id;
        lock (_gate)
        {
            _subscriptions.TryGetValue(eventType, out id);
            if (id is not null)
            {
                _subscriptions.Remove(eventType);
            }
        }
        if (id is not null)
        {
            await UnsubscribeAsync(id, cancellationToken).ConfigureAwait(false);
        }
    }

    // ---- 读循环 / 保活 / 重连 ----

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        try
        {
            var reader = _reader!;
            while (!ct.IsCancellationRequested)
            {
                using var doc = await reader.ReadFrameAsync(ct).ConfigureAwait(false);
                if (doc is null)
                {
                    break; // 对端关闭
                }
                Dispatch(doc.RootElement);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception)
        {
            // 读异常按断线处理
        }
        finally
        {
            if (!ct.IsCancellationRequested && !_masterCts.IsCancellationRequested)
            {
                HandleDisconnect("与服务的连接断了。正在重连…");
                _ = RunReconnectLoopAsync(MasterToken);
            }
        }
    }

    private void Dispatch(JsonElement root)
    {
        if (root.TryGetProperty("method", out var methodEl))
        {
            string method = methodEl.GetString() ?? string.Empty;
            root.TryGetProperty("params", out var paramsEl);
            switch (method)
            {
                case Op.EventInstall:
                    var evt = paramsEl.ValueKind == JsonValueKind.Object
                        ? paramsEl.Deserialize<Models.InstallEventEnvelope>(RpcJson.Options)
                        : null;
                    if (evt is not null && evt.Task is not null)
                    {
                        Post(() => InstallEvent?.Invoke(this, new InstallEventArgs(evt.Sequence, evt.TaskId, evt.Task)));
                    }
                    return;
                case Op.EventSettings:
                    ulong revision = 0;
                    if (paramsEl.ValueKind == JsonValueKind.Object && paramsEl.TryGetProperty("revision", out var revEl))
                    {
                        revision = revEl.ValueKind == JsonValueKind.Number && revEl.TryGetUInt64(out var r) ? r : 0;
                    }
                    Post(() => SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(revision)));
                    return;
                case Op.EventSshConfirm:
                    try
                    {
                        var notice = paramsEl.ValueKind == JsonValueKind.Object
                            ? paramsEl.Deserialize<Models.SshConfirmNotice>(RpcJson.Options)
                            : null;
                        if (notice is not null && !string.IsNullOrWhiteSpace(notice.Id))
                        {
                            Post(() => SshConfirmReceived?.Invoke(this, new SshConfirmEventArgs(notice)));
                        }
                    }
                    catch (JsonException)
                    {
                        // 坏的确认帧不打断读循环
                    }
                    return;
                default:
                    return;
            }
        }

        if (root.TryGetProperty("id", out var idEl))
        {
            string id = idEl.GetString() ?? string.Empty;
            TaskCompletionSource<JsonElement>? waiter;
            lock (_gate)
            {
                _pending.TryGetValue(id, out waiter);
                _pending.Remove(id);
            }
            if (waiter is null)
            {
                return; // 已被取消或过期的请求
            }
            if (root.TryGetProperty("error", out var error))
            {
                var (code, message, protocolCode, partial) = ParseError(error);
                waiter.TrySetException(new RpcException(code, message, protocolCode, partial));
            }
            else if (root.TryGetProperty("result", out var result))
            {
                waiter.TrySetResult(result.Clone());
            }
            else
            {
                waiter.TrySetException(new RpcException(RpcErrorCodes.InvalidRequest, "响应帧缺少 result/error。"));
            }
        }
    }

    private static (string Code, string Message, int ProtocolCode, JsonElement? Partial) ParseError(JsonElement error)
    {
        int protocolCode = -32000;
        if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var codeEl)
            && codeEl.ValueKind == JsonValueKind.Number && codeEl.TryGetInt32(out var c))
        {
            protocolCode = c;
        }
        string message = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var msgEl) && msgEl.ValueKind == JsonValueKind.String
            ? msgEl.GetString() ?? "操作失败"
            : "操作失败";
        string code = string.Empty;
        JsonElement? partial = null;
        if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
        {
            if (data.TryGetProperty("code", out var stable) && stable.ValueKind == JsonValueKind.String)
            {
                code = stable.GetString() ?? string.Empty;
            }
            if (data.TryGetProperty("partial", out var p) && p.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            {
                partial = p.Clone();
            }
        }
        if (string.IsNullOrEmpty(code))
        {
            // 沿承首 token 机制：message 首段即稳定码
            var fields = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length > 0 && fields[0].IndexOf('_') >= 0)
            {
                code = fields[0];
            }
        }
        return (code, message, protocolCode, partial);
    }

    private async Task KeepAliveLoopAsync(CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(_options.KeepAliveInterval);
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                var writer = _writer;
                if (writer is null)
                {
                    continue;
                }
                try
                {
                    var ping = new { jsonrpc = "2.0", id = Guid.NewGuid().ToString("N"), method = Op.ServicePing, @params = new { } };
                    await writer.WriteFrameAsync(JsonSerializer.SerializeToElement(ping, RpcJson.Options), ct).ConfigureAwait(false);
                }
                catch (Exception) when (!ct.IsCancellationRequested && !_masterCts.IsCancellationRequested)
                {
                    HandleDisconnect("与服务的连接断了。正在重连…");
                    _ = RunReconnectLoopAsync(MasterToken);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void CleanupConnection(bool keepSubscriptions) => _ = CleanupConnectionAsync(keepSubscriptions);

    private void HandleDisconnect(string message)
    {
        int wasConnected = Interlocked.Exchange(ref _connected, 0);
        TaskCompletionSource<JsonElement>[] waiters;
        lock (_gate)
        {
            waiters = _pending.Values.ToArray();
            _pending.Clear();
        }
        foreach (var waiter in waiters)
        {
            waiter.TrySetException(new RpcException(RpcErrorCodes.ServiceUnavailable, message));
        }
        CleanupConnection(keepSubscriptions: true);
        if (wasConnected == 1)
        {
            RaiseState(RpcConnectionState.Reconnecting, message);
        }
    }

    private async Task RunReconnectLoopAsync(CancellationToken masterCt)
    {
        // 读循环与保活循环可能同时触发断线处理：仅允许一个重连循环
        if (Interlocked.CompareExchange(ref _reconnectRunning, 1, 0) != 0)
        {
            return;
        }
        try
        {
            await RunReconnectLoopCoreAsync(masterCt).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _reconnectRunning, 0);
        }
    }

    private async Task RunReconnectLoopCoreAsync(CancellationToken masterCt)
    {
        var backoff = _options.ReconnectBackoffInitial;
        while (!masterCt.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(backoff, masterCt).ConfigureAwait(false);
                backoff = TimeSpan.FromMilliseconds(Math.Min(backoff.TotalMilliseconds * 2, _options.ReconnectBackoffMax.TotalMilliseconds));

                var pipe = await TryConnectAsync(masterCt, launchIfNeeded: false).ConfigureAwait(false);
                if (pipe is null)
                {
                    continue;
                }
                var writer = new FrameWriter(pipe, _options.MaxFrameBytes);
                var reader = new FrameReader(pipe, _options.MaxFrameBytes);
                var hello = await HelloAsync(writer, reader, masterCt).ConfigureAwait(false);

                string[] eventTypes;
                lock (_gate)
                {
                    eventTypes = _subscriptions.Keys.ToArray();
                }
                StartConnectionLoops(pipe, writer, reader);
                LastHello = hello;

                // 重订阅（断线不补发，重连后由页面以 runtime.install.status 对齐）
                foreach (var eventType in eventTypes)
                {
                    var result = await InvokeAsync<Models.SubscribeResult>(
                        Op.ChannelSubscribe, new { eventType, topic = (string?)null }, CancellationToken.None).ConfigureAwait(false);
                    if (result is null)
                    {
                        throw new RpcException(RpcErrorCodes.OperationFailed, "订阅请求没有返回结果。");
                    }
                    lock (_gate)
                    {
                        _subscriptions[eventType] = result.SubscriptionId;
                    }
                }
                RaiseState(RpcConnectionState.Connected);
                return;
            }
            catch (RpcException ex) when (ex.Code == RpcErrorCodes.VersionMismatch)
            {
                RaiseState(RpcConnectionState.Disconnected, ex.Message);
                Post(() => BlockingError?.Invoke(this, ex));
                return; // 版本不配对不再自动重连
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception)
            {
                // 继续退避重试
            }
        }
    }

    private async Task CleanupConnectionAsync(bool keepSubscriptions)
    {
        Task[]? loops;
        NetworkStream? pipe;
        lock (_gate)
        {
            pipe = _pipe;
            _pipe = null;
            _writer = null;
            _reader = null;
            loops = _connLoops;
            _connLoops = null;
        }
        try
        {
            _connCts?.Cancel();
        }
        catch
        {
        }
        // W-5 根因修复：先取消并等读/保活循环退出，再显式收尾连接。此前连接从不
        // 显式 Dispose、留给 GC finalizer 兜底——finalizer 线程关闭仍挂有重叠 IO
        // 会被取消循环抢先 Dispose，pending IO 以 AccessViolation 崩掉宿主进程
        // （Windows 侧 testhost 收尾崩溃，W-5；本侧同构）。
        if (loops is { Length: > 0 })
        {
            try
            {
                await Task.WhenAll(Task.WhenAll(loops).WaitAsync(TimeSpan.FromSeconds(2))).ConfigureAwait(false);
            }
            catch
            {
                // 循环未按预期退出：仍尝试收尾（2s 兜底防死锁）
            }
        }
        try
        {
            _connCts?.Dispose();
        }
        catch
        {
        }
        _connCts = null;
        if (pipe is not null)
        {
            try
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
            }
        }
        if (!keepSubscriptions)
        {
            lock (_gate)
            {
                _subscriptions.Clear();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }
        Volatile.Write(ref _connected, 0);
        await CleanupConnectionAsync(keepSubscriptions: false).ConfigureAwait(false);
        try
        {
            _masterCts.Cancel();
            _masterCts.Dispose();
        }
        catch
        {
        }
    }
}

