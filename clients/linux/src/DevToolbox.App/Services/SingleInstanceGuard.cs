using System.Threading;

namespace DevToolbox.App.Services;

/// <summary>
/// 客户端进程互斥（D4 §3：同客户端重复启动时唤起已有窗口，不开新实例）。
/// Linux 侧用命名 Mutex（与 Windows 的 Local\ 语义不同：Linux 上命名互斥在
/// 会话内可见，重新登录后自然释放——符合"开新会话即可再启动"的预期）。
/// </summary>
public static class SingleInstanceGuard
{
    private const string MutexName = "DevToolbox.Avalonia.Client.SingleInstance";
    private const string ActivateEventName = "DevToolbox.Avalonia.Client.Activate";

    private static Mutex? _mutex;

    /// <summary>获取单实例互斥；已有实例在运行时返回 false。</summary>
    public static bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (createdNew)
        {
            return true;
        }
        _mutex.Dispose();
        _mutex = null;
        return false;
    }

    /// <summary>通知既有实例前置其窗口。</summary>
    public static void SignalExistingWindow()
    {
        try
        {
            using var evt = EventWaitHandle.OpenExisting(ActivateEventName);
            evt.Set();
        }
        catch
        {
            // 既有实例可能已退出
        }
    }

    /// <summary>监听唤起信号（在收到时把主窗口前置）。</summary>
    public static void ListenForActivation(Avalonia.Threading.Dispatcher dispatcher, Action activate)
    {
        _ = Task.Run(() =>
        {
            try
            {
                using var evt = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
                while (evt.WaitOne())
                {
                    dispatcher.Invoke(activate);
                }
            }
            catch
            {
                // 事件对象被释放等，监听结束
            }
        });
    }
}
