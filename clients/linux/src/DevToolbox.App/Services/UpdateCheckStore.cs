using System.ComponentModel;
using DevToolbox.Client.Core.Models;

namespace DevToolbox.App.Services;

/// <summary>
/// 检查更新的运行期共享状态（D4 §3/§13 v1.2）：最近一次检查结果、红点/提示条的点亮状态、
/// 提示条本次运行内是否已被关闭。壳层自动检查（trigger=auto）与关于页手动检查（trigger=manual）
/// 都写入这里；rail「关于」项红点（ShellViewModel.AboutBadgeVisible）与关于页顶部提示条由此驱动。
/// 进程单例、非持久化：重启后按服务端窗口判定重新呈现（关闭标记是 UI 过程数据，D0 规则 7）。
/// </summary>
public sealed class UpdateCheckStore : INotifyPropertyChanged
{
    public static UpdateCheckStore Instance { get; } = new();

    private UpdateCheckStore()
    {
    }

    /// <summary>最近一次检查结果（关于页进入时回显；各状态呈现按其 Status 计算）。</summary>
    public CheckUpdateResult? Latest { get; private set; }

    /// <summary>
    /// 提示条文案来源：本次运行内最近一次 updateAvailable 的结果（粘性）。后续 unknown/failed
    /// 结果不覆盖它（提示条不能只剩壳没有话），upToDate 或关闭开关时一并清空。
    /// </summary>
    public CheckUpdateResult? UpdateSource { get; private set; }

    private bool _hasUpdate;

    /// <summary>
    /// 本次运行内是否存在未了结的新版本提示（粘性）：updateAvailable 置位；
    /// upToDate 检查结果或关闭自动检查开关清零；unknown/failed 保持不变（其余状态静默）。
    /// </summary>
    public bool HasUpdate => _hasUpdate;

    private bool _badgeVisible;

    /// <summary>
    /// rail「关于」项红点：任一检查结果 updateAvailable 时点亮；upToDate 结果或
    /// 设置页关闭自动检查（enabled=false，本出口立即、其他出口经 event.settings）时清除；
    /// 无手动清除，服务断连时保留最后已知状态（D4 §3）。
    /// </summary>
    public bool BadgeVisible => _badgeVisible;

    private bool _bannerDismissed;

    /// <summary>
    /// 关于页顶部提示条：仅本次运行内检查结果 updateAvailable 时显示；
    /// 本次运行内关闭后不再出现，重启后若仍有新版本继续显示（D4 §13）。
    /// </summary>
    public bool BannerVisible => _hasUpdate && !_bannerDismissed;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>写入一次检查结果并按状态推进红点/提示条（auto 与 manual 共用）。</summary>
    public void ApplyResult(CheckUpdateResult result)
    {
        Latest = result;
        if (string.Equals(result.Status, UpdateCheckStatus.UpdateAvailable, StringComparison.Ordinal))
        {
            _hasUpdate = true;
            _badgeVisible = true;
            UpdateSource = result;
        }
        else if (string.Equals(result.Status, UpdateCheckStatus.UpToDate, StringComparison.Ordinal))
        {
            _hasUpdate = false;
            _badgeVisible = false;
            UpdateSource = null;
        }
        // unknown / failed：红点与提示条保持此前状态（D0 规则 4：其余状态静默）
        Raise();
    }

    /// <summary>用户关闭关于页提示条：本次运行内不再出现。</summary>
    public void DismissBanner()
    {
        _bannerDismissed = true;
        Raise();
    }

    /// <summary>上一次同步到的自动检查开关值（null = 本次运行尚未同步过）；只用来识别「开→关」这一次迁移。</summary>
    private bool? _autoCheckKnown;

    /// <summary>
    /// 同步自动检查开关（settings.get 的 autoCheckUpdates 真值；壳层与设置页 ApplySettings 调用）。
    /// 只有「开→关」这一次迁移才清除红点与提示条：清除是「关闭开关」这个动作的语义（D4 §3 v1.5、D0 §6）。
    /// 不能按「开关当前为关」来清——否则关闭期间手动检查点亮的红点，会被之后任何一次设置同步（如改主题）抹掉；
    /// 那盏红点保留到下一次 upToDate。重新开启不恢复旧提示（下次检查结果才推进状态）。
    /// </summary>
    public void ApplyAutoCheckEnabled(bool enabled)
    {
        if (_autoCheckKnown == true && !enabled)
        {
            _hasUpdate = false;
            _badgeVisible = false;
            UpdateSource = null;
        }
        _autoCheckKnown = enabled;
        Raise();
    }

    private void Raise()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Latest)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UpdateSource)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasUpdate)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BadgeVisible)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BannerVisible)));
    }
}
