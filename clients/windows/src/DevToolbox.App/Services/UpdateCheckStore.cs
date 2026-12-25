using DevToolbox.Client.Core.Models;

namespace DevToolbox.App.Services;

/// <summary>
/// 本次运行内的更新检查共享状态（D4 §3/§13，v1.5）：壳层自动检查与关于页手动检查的结果都落在这里，
/// 驱动 rail「关于」项红点与关于页顶部提示条。
/// 落结果语义（红点出现/消失时机，PageSpec §3）：updateAvailable 点亮；upToDate 清除；
/// unknown/failed 不改变既有状态（保留最后已知，静默）；关闭自动检查开关时经 Clear() 立即清除。
/// 关闭提示条的标记是 UI 过程数据，不持久化（本次运行内不再出现，重启恢复）。
/// 仅 UI 线程调用（壳层事件已投递回 UI 线程），不加锁。
/// </summary>
public sealed class UpdateCheckStore
{
    private CheckUpdateResult? _update;

    public static UpdateCheckStore Instance { get; } = new();

    private UpdateCheckStore()
    {
    }

    /// <summary>本次运行内是否已有检查结果判定「有新版本」（红点与提示条的总开关）。</summary>
    public bool HasUpdate { get; private set; }

    /// <summary>最近的 updateAvailable 结果（提示条文案来源；无更新时为 null）。</summary>
    public CheckUpdateResult? Update => HasUpdate ? _update : null;

    /// <summary>用户点掉提示条后本次运行内不再出现。</summary>
    public bool BannerDismissed { get; private set; }

    /// <summary>状态变化通知（红点/提示条绑定方据此刷新）。</summary>
    public event EventHandler? Changed;

    /// <summary>落一次检查结果：updateAvailable 点亮并记文案；upToDate 清除；其余状态保留现状（静默）。</summary>
    public void Apply(CheckUpdateResult result)
    {
        switch (result.Status)
        {
            case "updateAvailable":
                HasUpdate = true;
                _update = result;
                break;
            case "upToDate":
                HasUpdate = false;
                _update = null;
                break;
            default:
                // unknown / failed：如实落显示结果但不推翻既有红点状态
                break;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>关闭「启动后自动检查更新」等场景：立即清除红点与提示条（D0 检查更新报告 §6）。</summary>
    public void Clear()
    {
        if (!HasUpdate && _update is null)
        {
            return;
        }
        HasUpdate = false;
        _update = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>用户关闭提示条：本次运行内不再出现，红点保留（PageSpec §3）。</summary>
    public void DismissBanner()
    {
        if (BannerDismissed)
        {
            return;
        }
        BannerDismissed = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
