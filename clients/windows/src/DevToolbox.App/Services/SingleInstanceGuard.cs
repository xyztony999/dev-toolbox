using System.Threading;

namespace DevToolbox.App.Services;

/// <summary>
/// 客户端进程互斥（D4 §3：同客户端重复启动时唤起已有窗口，不开新实例）。
/// </summary>
public static class SingleInstanceGuard
{
    private const string MutexName = @"Local\DevToolbox.WinUI.Client.SingleInstance";
    private const string ActivateEventName = @"Local\DevToolbox.WinUI.Client.Activate";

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
            using var evt = System.Threading.EventWaitHandle.OpenExisting(ActivateEventName);
            evt.Set();
        }
        catch
        {
            // 既有实例可能已退出
        }
    }

    /// <summary>监听唤起信号（在收到时把主窗口前置）。</summary>
    public static void ListenForActivation(object dispatcherQueue, Action activate)
    {
        _ = System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                using var evt = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, ActivateEventName);
                while (evt.WaitOne())
                {
                    var queue = (Microsoft.UI.Dispatching.DispatcherQueue)dispatcherQueue;
                    queue.TryEnqueue(() => activate());
                }
            }
            catch
            {
                // 事件对象被释放等，监听结束
            }
        });
    }
}
