using Avalonia.Threading;
using DevToolbox.App.Dialogs;
using DevToolbox.App.Services;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 桌面确认订阅。进入远程页后订阅 sshConfirm，离开页面不退订：
/// 没有订阅的桌面时，服务会直接拒绝代执行。断线重连由 RPC 客户端重订阅，这里再用 listPending 补开确认窗。
/// </summary>
internal static class SshDesktopSession
{
    private static readonly object Gate = new();
    private static readonly HashSet<string> Decided = new(StringComparer.Ordinal);
    private static readonly HashSet<string> TimeoutNotified = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, SshExecutionConfirmWindow> Windows = new(StringComparer.Ordinal);
    private static readonly SemaphoreSlim RefreshGate = new(1, 1);

    private static List<SshExecutionSummary> _watched = new();
    private static int _confirmTimeoutSec = 60;
    private static int _hooked;
    private static int _subscribed;
    private static Task? _subscribing;
    private static DispatcherTimer? _timer;

    public static event Action<IReadOnlyList<SshExecutionSummary>>? PendingUpdated;
    public static event Action<string>? Failed;
    public static event Action<string>? Notice;

    private static DevToolboxRpcClient Rpc => RpcService.Instance.Client;

    public static Task EnsureAsync()
    {
        Hook();
        lock (Gate)
        {
            if (Volatile.Read(ref _subscribed) == 1)
            {
                return Task.CompletedTask;
            }
            _subscribing ??= SubscribeCoreAsync();
            return _subscribing;
        }
    }

    public static void Sync(IReadOnlyList<SshExecutionSummary> items, int confirmTimeoutSec)
    {
        RunOnUi(() => ApplyPending(items, confirmTimeoutSec, notify: false));
    }

    public static async Task DecideAsync(string id, bool accept)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }
        lock (Gate)
        {
            if (!Decided.Add(id))
            {
                return;
            }
        }
        CloseWindow(id);
        try
        {
            // 允许/拒绝本身就是确认，不再带 confirm:true。
            await Rpc.InvokeAsync(Op.SshExecutionConfirm, new { id, accept }).ConfigureAwait(false);
        }
        catch (RpcException ex)
        {
            lock (Gate)
            {
                Decided.Remove(id);
            }
            if (IsTimeout(ex))
            {
                RaiseNotice(id);
            }
            else
            {
                RaiseFailed(SshErrorTexts.Friendly(ex));
            }
        }
        await RefreshPendingAsync().ConfigureAwait(false);
    }

    private static void Hook()
    {
        if (Interlocked.Exchange(ref _hooked, 1) != 0)
        {
            return;
        }
        Rpc.SshConfirmReceived += OnSshConfirm;
        Rpc.ConnectionStateChanged += OnConnection;
    }

    private static async Task SubscribeCoreAsync()
    {
        try
        {
            await Rpc.SubscribeAsync("sshConfirm").ConfigureAwait(false);
            Volatile.Write(ref _subscribed, 1);
        }
        catch
        {
            lock (Gate)
            {
                _subscribing = null;
            }
            throw;
        }
    }

    private static void OnSshConfirm(object? sender, SshConfirmEventArgs e)
    {
        var notice = e.Notice;
        var id = notice.Id;
        var alias = notice.HostAlias ?? string.Empty;
        var opText = SshText.OpName(notice.Op);
        var commandOrPath = SshText.CommandOrPath(notice.Op, notice.Command, notice.LocalPath, notice.RemotePath);
        RunOnUi(() => OpenWindow(id, alias, opText, commandOrPath));
        _ = RefreshPendingAsync();
    }

    private static void OnConnection(object? sender, RpcConnectionEventArgs e)
    {
        if (e.State != RpcConnectionState.Connected || Volatile.Read(ref _subscribed) != 1)
        {
            return;
        }
        _ = RefreshPendingAsync();
    }

    private static async Task RefreshPendingAsync()
    {
        await RefreshGate.WaitAsync().ConfigureAwait(false);
        try
        {
            SshListResult<SshExecutionSummary>? result;
            try
            {
                result = await Rpc.InvokeAsync<SshListResult<SshExecutionSummary>>(Op.SshExecutionListPending).ConfigureAwait(false);
            }
            catch (RpcException ex)
            {
                RaiseFailed(SshErrorTexts.Friendly(ex));
                return;
            }
            var items = result?.Items ?? new List<SshExecutionSummary>();
            RunOnUi(() => ApplyPending(items, _confirmTimeoutSec, notify: true));
        }
        finally
        {
            RefreshGate.Release();
        }
    }

    private static void ApplyPending(IReadOnlyList<SshExecutionSummary> items, int confirmTimeoutSec, bool notify)
    {
        if (confirmTimeoutSec > 0)
        {
            _confirmTimeoutSec = confirmTimeoutSec;
        }
        var previous = _watched;
        var current = items.ToList();
        foreach (var item in current)
        {
            item.DeadlineText = SshText.FormatDeadline(item.Deadline, item.CreatedAt, _confirmTimeoutSec);
        }
        NoteGone(previous, current);
        _watched = current;
        var ids = current.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var item in current)
        {
            if (SshText.DeadlinePassed(item.Deadline, item.CreatedAt, _confirmTimeoutSec))
            {
                continue;
            }
            OpenWindow(item.Id, item.HostAlias, item.OpText, item.CommandOrPathText);
        }
        foreach (var id in Windows.Keys.ToList())
        {
            var wasWatched = previous.Any(item => item.Id == id);
            if (wasWatched && !ids.Contains(id))
            {
                CloseWindow(id);
            }
        }
        lock (Gate)
        {
            Decided.RemoveWhere(id => !ids.Contains(id));
        }
        ArmTimer();
        if (notify)
        {
            PendingUpdated?.Invoke(current);
        }
    }

    private static void NoteGone(IReadOnlyList<SshExecutionSummary> previous, IReadOnlyList<SshExecutionSummary> current)
    {
        var currentIds = current.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var item in previous)
        {
            if (currentIds.Contains(item.Id))
            {
                continue;
            }
            lock (Gate)
            {
                if (Decided.Contains(item.Id))
                {
                    continue;
                }
            }
            if (SshText.DeadlinePassed(item.Deadline, item.CreatedAt, _confirmTimeoutSec))
            {
                RaiseNotice(item.Id);
            }
        }
    }

    private static void OpenWindow(string id, string alias, string opText, string commandOrPath)
    {
        if (string.IsNullOrWhiteSpace(id) || Windows.ContainsKey(id))
        {
            return;
        }
        lock (Gate)
        {
            if (Decided.Contains(id))
            {
                return;
            }
        }
        var window = new SshExecutionConfirmWindow(id, alias, opText, commandOrPath);
        Windows[id] = window;
        window.Closed += (_, _) =>
        {
            Windows.Remove(id);
            if (window.Suppress || window.Accept is not bool accept)
            {
                return;
            }
            _ = DecideAsync(id, accept);
        };
        var owner = DialogService.Owner;
        if (owner is not null)
        {
            window.Show(owner);
        }
        else
        {
            window.Show();
        }
    }

    private static void CloseWindow(string id)
    {
        void Close()
        {
            if (!Windows.TryGetValue(id, out var window))
            {
                return;
            }
            window.Suppress = true;
            Windows.Remove(id);
            window.Close();
        }
        if (Dispatcher.UIThread.CheckAccess())
        {
            Close();
        }
        else
        {
            Dispatcher.UIThread.Post(Close);
        }
    }

    private static void ArmTimer()
    {
        _timer?.Stop();
        DateTimeOffset? soonest = null;
        foreach (var item in _watched)
        {
            if (!SshText.TryGetDeadline(item.Deadline, item.CreatedAt, _confirmTimeoutSec, out var deadline))
            {
                continue;
            }
            if (soonest is null || deadline < soonest)
            {
                soonest = deadline;
            }
        }
        if (soonest is null)
        {
            return;
        }
        var delay = soonest.Value - DateTimeOffset.Now + TimeSpan.FromMilliseconds(400);
        if (delay < TimeSpan.FromMilliseconds(200))
        {
            delay = TimeSpan.FromMilliseconds(200);
        }
        _timer ??= new DispatcherTimer();
        _timer.Interval = delay;
        _timer.Tick -= OnTimer;
        _timer.Tick += OnTimer;
        _timer.Start();
    }

    private static void OnTimer(object? sender, EventArgs e)
    {
        _timer?.Stop();
        _ = RefreshPendingAsync();
    }

    private static void RaiseNotice(string id)
    {
        lock (Gate)
        {
            if (!TimeoutNotified.Add(id))
            {
                return;
            }
        }
        void Raise() => Notice?.Invoke("确认超时，这次操作没有执行。");
        RunOnUi(Raise);
    }

    private static void RaiseFailed(string message)
    {
        RunOnUi(() => Failed?.Invoke(message));
    }

    private static void RunOnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

    private static bool IsTimeout(RpcException ex)
        => string.Equals(ex.Code, "SSH_EXECUTION_TIMEOUT", StringComparison.Ordinal)
           || (ex.Message?.Contains("SSH_EXECUTION_TIMEOUT", StringComparison.Ordinal) ?? false);
}
