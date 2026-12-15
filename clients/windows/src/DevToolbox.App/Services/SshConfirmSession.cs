using DevToolbox.App.ViewModels;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.Services;

/// <summary>
/// 代执行确认。进入远程页后订阅 sshConfirm，之后一直保持订阅：
/// 离开页面也不断开，否则代理会因为没有桌面订阅而被拒绝。
/// 断线后通道会按已订阅类型重订阅；这里再用 listPending 把仍在等待的记录补开。
/// 确认调用 ssh.execution.confirm，不带 confirm:true。不调用 start / wait。
/// </summary>
public sealed class SshConfirmSession
{
    private static readonly Lazy<SshConfirmSession> Lazy = new(() => new SshConfirmSession());
    public static SshConfirmSession Instance => Lazy.Value;

    private readonly DevToolboxRpcClient _client = RpcService.Instance.Client;
    private readonly Queue<SshExecutionSummary> _queue = new();
    private readonly HashSet<string> _queued = new(StringComparer.Ordinal);
    private readonly HashSet<string> _openIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OpenConfirm> _opens = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> _watches = new(StringComparer.Ordinal);
    private readonly HashSet<string> _busy = new(StringComparer.Ordinal);

    private int _hooked;
    private int _subscribed;
    private int _pumping;
    private int _confirmTimeoutSec = 60;

    public event EventHandler? PendingChanged;
    public event EventHandler<SshNoticeEventArgs>? Notice;

    public int ConfirmTimeoutSec
    {
        get => _confirmTimeoutSec;
        set
        {
            if (value > 0)
            {
                _confirmTimeoutSec = value;
            }
        }
    }

    private SshConfirmSession()
    {
    }

    public async Task EnsureSubscribedAsync()
    {
        if (Interlocked.Exchange(ref _hooked, 1) == 0)
        {
            _client.SshConfirm += OnSshConfirm;
            _client.ConnectionStateChanged += OnConnection;
        }
        if (Volatile.Read(ref _subscribed) == 1)
        {
            return;
        }
        await _client.SubscribeAsync("sshConfirm").ConfigureAwait(true);
        Volatile.Write(ref _subscribed, 1);
    }

    public Task AllowAsync(string id) => DecideFromListAsync(id, accept: true);

    public Task RejectAsync(string id) => DecideFromListAsync(id, accept: false);

    private void OnSshConfirm(object? sender, SshConfirmEventArgs e)
    {
        var notice = e.Notice;
        RunOnUi(() =>
        {
            Enqueue(new[]
            {
                new SshExecutionSummary
                {
                    Id = notice.Id,
                    HostAlias = notice.HostAlias,
                    Op = notice.Op,
                    Command = notice.Command,
                    LocalPath = notice.LocalPath,
                    RemotePath = notice.RemotePath,
                    Deadline = notice.Deadline,
                    Status = "pending_confirm",
                },
            });
            PendingChanged?.Invoke(this, EventArgs.Empty);
            return Task.CompletedTask;
        });
    }

    private void OnConnection(object? sender, RpcConnectionEventArgs e)
    {
        if (e.State != RpcConnectionState.Connected || Volatile.Read(ref _subscribed) != 1)
        {
            return;
        }
        RunOnUi(ReplenishAsync);
    }

    private async Task ReplenishAsync()
    {
        try
        {
            var settings = await _client.InvokeAsync<SshSettings>(Op.SshSettingsGet).ConfigureAwait(true);
            if (settings is { ConfirmTimeoutSec: > 0 })
            {
                _confirmTimeoutSec = settings.ConfirmTimeoutSec;
            }
            var pending = await _client.InvokeAsync<SshItemList<SshExecutionSummary>>(Op.SshExecutionListPending).ConfigureAwait(true);
            Enqueue(pending?.Items);
            PendingChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (RpcException)
        {
            // 页面在前台时会自己显示错误；这里不关掉已经打开的确认窗。
        }
    }

    private void Enqueue(IEnumerable<SshExecutionSummary>? items)
    {
        if (items is null)
        {
            return;
        }
        foreach (var item in items)
        {
            if (string.IsNullOrEmpty(item.Id) || _openIds.Contains(item.Id) || _queued.Contains(item.Id))
            {
                continue;
            }
            _queued.Add(item.Id);
            _queue.Enqueue(item);
        }
        _ = PumpAsync();
    }

    private async Task PumpAsync()
    {
        if (Interlocked.CompareExchange(ref _pumping, 1, 0) != 0)
        {
            return;
        }
        try
        {
            while (_queue.Count > 0)
            {
                var item = _queue.Dequeue();
                _queued.Remove(item.Id);
                try
                {
                    await ShowDialogAsync(item).ConfigureAwait(true);
                }
                catch (Exception)
                {
                    // 单个确认窗失败不挡住队列里的下一条。
                }
            }
        }
        finally
        {
            Interlocked.Exchange(ref _pumping, 0);
        }
        if (_queue.Count > 0)
        {
            await PumpAsync().ConfigureAwait(true);
        }
    }

    private async Task ShowDialogAsync(SshExecutionSummary item)
    {
        if (!_openIds.Add(item.Id))
        {
            return;
        }
        var error = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xC4, 0x2B, 0x1C)),
        };
        var body = new TextBlock
        {
            Text = SshText.ConfirmBody(item.HostAlias, item.Op, item.Command, item.LocalPath, item.RemotePath),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
        };
        var dialog = new ContentDialog
        {
            Title = "确认远程操作",
            Content = new StackPanel
            {
                Spacing = 8,
                MinWidth = 420,
                Children = { body, error },
            },
            PrimaryButtonText = "允许",
            CloseButtonText = "拒绝",
            DefaultButton = ContentDialogButton.None,
        };
        var open = new OpenConfirm { Dialog = dialog };
        _opens[item.Id] = open;
        ArmWatch(item);

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            if (open.Suppress)
            {
                return;
            }
            var deferral = args.GetDeferral();
            try
            {
                await DecideCoreAsync(item.Id, accept: true, releaseOnSuccess: false).ConfigureAwait(true);
            }
            catch (RpcException ex)
            {
                args.Cancel = true;
                error.Text = SshErrorTexts.Friendly(ex);
                error.Visibility = Visibility.Visible;
            }
            catch (Exception)
            {
                args.Cancel = true;
                error.Text = "没有完成。再试一次。";
                error.Visibility = Visibility.Visible;
            }
            finally
            {
                deferral.Complete();
            }
        };
        dialog.CloseButtonClick += async (_, args) =>
        {
            if (open.Suppress)
            {
                return;
            }
            var deferral = args.GetDeferral();
            try
            {
                await DecideCoreAsync(item.Id, accept: false, releaseOnSuccess: false).ConfigureAwait(true);
            }
            catch (RpcException ex)
            {
                args.Cancel = true;
                error.Text = SshErrorTexts.Friendly(ex);
                error.Visibility = Visibility.Visible;
            }
            catch (Exception)
            {
                args.Cancel = true;
                error.Text = "没有完成。再试一次。";
                error.Visibility = Visibility.Visible;
            }
            finally
            {
                deferral.Complete();
            }
        };

        try
        {
            await DialogService.ShowAsync(dialog).ConfigureAwait(true);
        }
        finally
        {
            _openIds.Remove(item.Id);
            _opens.Remove(item.Id);
            _busy.Remove(item.Id);
            CancelWatch(item.Id);
        }
    }

    private async Task DecideFromListAsync(string id, bool accept)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }
        var did = await DecideCoreAsync(id, accept, releaseOnSuccess: true).ConfigureAwait(true);
        if (!did)
        {
            return;
        }
        if (_opens.TryGetValue(id, out var open))
        {
            open.Suppress = true;
            open.Dialog.Hide();
        }
    }

    /// <summary>ssh.execution.confirm。不传 confirm。对话框路径在窗口关闭时再放开锁，避免连点两次。</summary>
    private async Task<bool> DecideCoreAsync(string id, bool accept, bool releaseOnSuccess = false)
    {
        if (!_busy.Add(id))
        {
            return false;
        }
        CancelWatch(id);
        try
        {
            await _client.InvokeAsync(Op.SshExecutionConfirm, new { id, accept }).ConfigureAwait(true);
            Notice?.Invoke(this, new SshNoticeEventArgs(accept ? "已允许。" : "已拒绝。"));
            PendingChanged?.Invoke(this, EventArgs.Empty);
            if (releaseOnSuccess)
            {
                _busy.Remove(id);
            }
            return true;
        }
        catch (RpcException ex)
        {
            _busy.Remove(id);
            if (ex.Code == "SSH_EXECUTION_TIMEOUT")
            {
                Notice?.Invoke(this, new SshNoticeEventArgs(SshText.TimeoutNotice));
                PendingChanged?.Invoke(this, EventArgs.Empty);
            }
            throw;
        }
    }

    private void ArmWatch(SshExecutionSummary item)
    {
        CancelWatch(item.Id);
        var cts = new CancellationTokenSource();
        _watches[item.Id] = cts;
        var deadline = SshText.ResolveDeadline(item.Deadline, item.CreatedAt, _confirmTimeoutSec);
        _ = WatchAsync(item.Id, deadline, cts.Token);
    }

    private async Task WatchAsync(string id, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        var delay = deadline - DateTimeOffset.Now;
        if (delay < TimeSpan.FromSeconds(1))
        {
            delay = TimeSpan.FromSeconds(1);
        }
        try
        {
            await Task.Delay(delay, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        RunOnUi(() => AfterDeadlineAsync(id, cancellationToken));
    }

    private async Task AfterDeadlineAsync(string id, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || !_openIds.Contains(id))
        {
            return;
        }
        try
        {
            var pending = await _client.InvokeAsync<SshItemList<SshExecutionSummary>>(Op.SshExecutionListPending).ConfigureAwait(true);
            var still = pending?.Items?.Any(item => item.Id == id) == true;
            if (still)
            {
                if (_openIds.Contains(id))
                {
                    var again = new SshExecutionSummary
                    {
                        Id = id,
                        Deadline = DateTimeOffset.Now.AddSeconds(5).ToString("O"),
                    };
                    ArmWatch(again);
                }
                return;
            }
            CloseAsTimeout(id);
        }
        catch (RpcException)
        {
            if (_openIds.Contains(id))
            {
                ArmWatch(new SshExecutionSummary
                {
                    Id = id,
                    Deadline = DateTimeOffset.Now.AddSeconds(5).ToString("O"),
                });
            }
        }
    }

    private void CloseAsTimeout(string id)
    {
        if (_opens.TryGetValue(id, out var open))
        {
            open.Suppress = true;
            open.Dialog.Hide();
        }
        Notice?.Invoke(this, new SshNoticeEventArgs(SshText.TimeoutNotice));
        PendingChanged?.Invoke(this, EventArgs.Empty);
    }

    private void CancelWatch(string id)
    {
        if (_watches.Remove(id, out var cts))
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    private static void RunOnUi(Func<Task> work)
    {
        var queue = App.Current?.MainWindow?.DispatcherQueue;
        if (queue is null)
        {
            return;
        }
        if (queue.HasThreadAccess)
        {
            _ = work();
            return;
        }
        queue.TryEnqueue(() => { _ = work(); });
    }

    private sealed class OpenConfirm
    {
        public ContentDialog Dialog { get; set; } = null!;
        public bool Suppress { get; set; }
    }
}

public sealed class SshNoticeEventArgs : EventArgs
{
    public string Message { get; }

    public SshNoticeEventArgs(string message) => Message = message;
}
