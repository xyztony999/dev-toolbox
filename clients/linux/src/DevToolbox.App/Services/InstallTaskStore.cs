using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;

namespace DevToolbox.App.Services;

/// <summary>
/// 安装任务状态仓库（F3）：event.install 推送的最新任务快照按 taskId 缓存，
/// 断线重连后由页面以 runtime.install.status 对齐（不补发历史事件）。
/// </summary>
public sealed class InstallTaskStore : ObservableObject
{
    private readonly Dictionary<string, InstallTask> _latest = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    /// <summary>sequence 降序去重（沿承 Event.Sequence 单调递增语义）。</summary>
    public void ApplyEvent(InstallEventArgs e)
    {
        lock (_gate)
        {
            if (_latest.TryGetValue(e.TaskId, out var existing) && e.Sequence <= 0)
            {
                return;
            }
            _latest[e.TaskId] = e.Task;
        }
        OnPropertyChanged(nameof(HasActiveTask));
    }

    public InstallTask? GetLatest(string taskId)
    {
        lock (_gate)
        {
            return _latest.TryGetValue(taskId, out var task) ? task : null;
        }
    }

    public void Replace(InstallTask task)
    {
        lock (_gate)
        {
            _latest[task.TaskId] = task;
        }
        OnPropertyChanged(nameof(HasActiveTask));
    }

    public bool HasActiveTask
    {
        get
        {
            lock (_gate)
            {
                return _latest.Values.Any(t => t.IsActive);
            }
        }
    }
}
