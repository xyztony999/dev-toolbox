using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevToolbox.App.Services;
using DevToolbox.App.Views;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 获取运行时页（D4 §6）：三段流（选择→计划卡→任务卡）；进度源为 event.install 订阅推送
/// （语义与旧 runtime.install.events 一致，仅载体变更）；取消幂等；部分失败如实呈现；
/// 断线重连后以 runtime.install.status 对齐（不补发历史事件）。
/// </summary>
public sealed partial class RuntimeInstallViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;

    public ObservableCollection<InstallOption> Options { get; } = new();

    public Microsoft.UI.Xaml.Visibility HasTextUnsupportedReason => string.IsNullOrWhiteSpace(UnsupportedReason) ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    public Microsoft.UI.Xaml.Visibility WhenHasPlan => HasPlan ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility WhenPlanTargetExists => PlanTargetExists ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility WhenHasTask => HasTask ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility WhenTaskActive => TaskActive ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility WhenCanRetry => CanRetry ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility WhenShowProgress => ShowProgress ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility HasTextProgressText => string.IsNullOrWhiteSpace(ProgressText) ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    [ObservableProperty]
    private InstallOption? _currentOption;

    [ObservableProperty]
    private string _tool = "node";

    [ObservableProperty]
    private string _selector = "latest";

    [ObservableProperty]
    private string _mirror = "official";

    [ObservableProperty]
    private InstallPlan? _plan;

    [ObservableProperty]
    private InstallTask? _task;

    [ObservableProperty]
    private bool _subscribed;

    private ulong _lastSequence;
    private string? _subscriptionId;

    public RuntimeInstallViewModel()
    {
        // Busy 变化影响按钮可用性（基类已生成 OnBusyChanged 实现，经订阅联动派生属性）
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Busy))
            {
                OnPropertyChanged(nameof(CanPreview));
            }
        };
    }

    /// <summary>phase 直出文案（值沿用运行时上下文，不翻译改义）。</summary>
    public static IReadOnlyDictionary<string, string> PhaseLabels { get; } = new Dictionary<string, string>
    {
        ["confirmed"] = "等待开始",
        ["downloading"] = "下载中",
        ["verifying"] = "校验中",
        ["extracting"] = "解包中",
        ["registering"] = "登记清单",
        ["complete"] = "完成",
        ["failed"] = "失败",
        ["cancelled"] = "已取消",
        ["partial"] = "部分成功",
    };

    /// <summary>任务错误建议（旧 adviceByCode 直迁）。</summary>
    public static IReadOnlyDictionary<string, string> AdviceByCode { get; } = new Dictionary<string, string>
    {
        ["RUNTIME_PROVIDER_UNSUPPORTED"] = "该工具/镜像在本机平台没有已验证的发行包，请更换工具或镜像。",
        ["RUNTIME_PROVIDER_UNAVAILABLE"] = "无法读取 provider 元数据，请检查网络后重试。",
        ["RUNTIME_VERSION_UNAVAILABLE"] = "所选版本系列在来源上不可用，请尝试其他系列或镜像。",
        ["RUNTIME_PLAN_EXPIRED"] = "计划已过期，请重新预览后再安装。",
        ["RUNTIME_PLAN_STALE"] = "计划与预览结果不一致，请重新预览。",
        ["RUNTIME_REVISION_CONFLICT"] = "运行时清单已被其他操作修改，请刷新后重试。",
        ["RUNTIME_TARGET_CONFLICT"] = "目标目录已存在；本产品不会覆盖未知目录，请先处理或更换版本。",
        ["RUNTIME_CHECKSUM_MISSING"] = "来源未提供可验证的校验值，按安全规则拒绝安装。",
        ["RUNTIME_CHECKSUM_MISMATCH"] = "下载内容与校验值不一致，已丢弃；可重试或更换镜像。",
        ["RUNTIME_ARCHIVE_UNSAFE"] = "压缩包未通过安全检查（路径/链接/体积），已中止。",
        ["RUNTIME_DOWNLOAD_FAILED"] = "下载失败，请检查网络后重试。",
        ["RUNTIME_DISK_SPACE_INSUFFICIENT"] = "目标磁盘空间不足，请先清理空间。",
        ["RUNTIME_INSTALL_CANCELLED"] = "已取消；临时文件已清理，已有安装与默认选择不受影响。",
    };

    partial void OnToolChanged(string value)
    {
        CurrentOption = Options.FirstOrDefault(o => o.Tool == value);
        if (CurrentOption is not null && !CurrentOption.Mirrors.Any(m => m.Id == Mirror))
        {
            Mirror = CurrentOption.Mirrors.FirstOrDefault()?.Id ?? "official";
        }
        Plan = null;
    }

    // x:Bind 辅助（展开的计算属性/集合）
    public IReadOnlyList<InstallMirror> MirrorItems => CurrentOption?.Mirrors ?? new List<InstallMirror>();
    public string UnsupportedReason => CurrentOption?.Unsupported ?? string.Empty;
    public bool HasUnsupported => !string.IsNullOrWhiteSpace(UnsupportedReason);
    public bool HasPlan => Plan is not null;
    public bool HasTask => Task is not null;
    public bool CanRetry => HasTask && !TaskActive;
    public bool CanPreview => !TaskActive && !HasUnsupported && CurrentOption is not null && !Busy;
    public bool ShowProgress => HasTask && (TaskActive || HasDeterminiteProgress);

    public string ProgressText
    {
        get
        {
            var progress = Task?.Progress;
            if (progress is null || progress.Phase != "downloading")
            {
                return string.Empty;
            }
            if (progress.TotalBytes is > 0)
            {
                return $"已下载 {Ui.Bytes(progress.ReceivedBytes)} / {Ui.Bytes(progress.TotalBytes)}";
            }
            return string.Empty;
        }
    }

    public string PlanMeta
    {
        get
        {
            var plan = Plan;
            return plan is null ? string.Empty : $"provider {plan.ProviderId}，镜像 {plan.Mirror}，{plan.Os}/{plan.Arch}";
        }
    }

    public bool PlanTargetExists => Plan?.TargetExists ?? false;

    public string PlanTitleText => Plan is null ? string.Empty : $"{Plan.Tool} {Plan.ResolvedVersion}";

    public string PlanTool => Plan?.Tool ?? string.Empty;
    public string TaskTitleText => Task is null ? string.Empty : $"安装任务 {Task.TaskId}";

    public string TaskErrorCode => Task?.Error?.Code ?? string.Empty;

    public System.Collections.Generic.IReadOnlyList<InstallPackageResult> TaskPackages => Task?.Packages ?? new List<InstallPackageResult>();

    public bool HasPartialText => !string.IsNullOrWhiteSpace(PartialText);

    public System.Collections.Generic.IReadOnlyList<InstallPackageInfo> PlanPackages => Plan?.Packages ?? new List<InstallPackageInfo>();

    public string PlanTargetText
    {
        get
        {
            var plan = Plan;
            if (plan is null)
            {
                return string.Empty;
            }
            var estimate = plan.EstimatedBytes is > 0 ? $"，预计 {Ui.Bytes(plan.EstimatedBytes)}" : string.Empty;
            return $"目标目录：{plan.TargetHome}{estimate}";
        }
    }

    partial void OnCurrentOptionChanged(InstallOption? value)
    {
        OnPropertyChanged(nameof(MirrorItems));
        OnPropertyChanged(nameof(UnsupportedReason));
        OnPropertyChanged(nameof(HasUnsupported));
        OnPropertyChanged(nameof(CanPreview));
    }

    partial void OnPlanChanged(InstallPlan? value)
    {
        OnPropertyChanged(nameof(HasPlan));
        OnPropertyChanged(nameof(PlanMeta));
        OnPropertyChanged(nameof(PlanTargetExists));
        OnPropertyChanged(nameof(PlanTargetText));
        OnPropertyChanged(nameof(PlanPackages));
        OnPropertyChanged(nameof(PlanTitleText));
        OnPropertyChanged(nameof(PlanTool));
    }

    public bool TaskActive => Task?.IsActive ?? false;

    public string TaskStateText => Task is null
        ? string.Empty
        : (PhaseLabels.TryGetValue(Task.State, out var label) ? label : Task.State)
          + (string.IsNullOrEmpty(Task.Progress?.Package) ? string.Empty : $" · {Task.Progress.Package}");

    public string AdviceText
        => Task?.Error is null
            ? string.Empty
            : AdviceByCode.TryGetValue(Task.Error.Code, out var advice) ? advice : Task.Error.Message;

    public bool HasTaskError => Task?.Error is not null;

    /// <summary>部分失败如实呈现（如「两个包装好了，一个被取消」）。</summary>
    public string PartialText
    {
        get
        {
            var task = Task;
            if (task is null || task.State != "partial")
            {
                return string.Empty;
            }
            int done = task.Packages.Count(p => p.State is "done" or "reused");
            int failed = task.Packages.Count(p => p.State == "failed");
            return $"部分包已安装：{done} 个就绪，{failed} 个未完成；处理后可重新预览重试，已完成的包会被复用，不会重复下载。";
        }
    }

    public string ProgressPercentText
    {
        get
        {
            var progress = Task?.Progress;
            if (progress is null || progress.Phase != "downloading" || progress.TotalBytes is not > 0)
            {
                return string.Empty;
            }
            return Ui.Percent(progress.ReceivedBytes, progress.TotalBytes);
        }
    }

    public double ProgressPercent
    {
        get
        {
            var progress = Task?.Progress;
            if (progress is null || progress.Phase != "downloading" || progress.TotalBytes is not > 0)
            {
                return 0;
            }
            return Math.Min(100, (double)(progress.ReceivedBytes ?? 0) * 100 / progress.TotalBytes!.Value);
        }
    }

    public bool HasDeterminiteProgress => ProgressPercent > 0;

    partial void OnTaskChanged(InstallTask? value)
    {
        OnPropertyChanged(nameof(TaskActive));
        OnPropertyChanged(nameof(TaskStateText));
        OnPropertyChanged(nameof(AdviceText));
        OnPropertyChanged(nameof(HasTaskError));
        OnPropertyChanged(nameof(PartialText));
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(ProgressPercentText));
        OnPropertyChanged(nameof(HasDeterminiteProgress));
        OnPropertyChanged(nameof(TaskPackages));
        OnPropertyChanged(nameof(TaskTitleText));
        OnPropertyChanged(nameof(TaskErrorCode));
        OnPropertyChanged(nameof(HasPartialText));
    }

    /// <summary>进入页面：加载选项 + 订阅 event.install（F3）。</summary>
    public async Task EnterAsync()
    {
        await RunExclusiveAsync(async () =>
        {
            var options = await _rpc.InvokeAsync<List<InstallOption>>(Op.RuntimeInstallOptions) ?? new List<InstallOption>();
            Options.Clear();
            foreach (var option in options)
            {
                Options.Add(option);
            }
            if (CurrentOption is null && Options.Count > 0)
            {
                CurrentOption = Options.FirstOrDefault(o => o.Tool == Tool) ?? Options[0];
            }
        }, clearError: true);

        if (!Subscribed)
        {
            try
            {
                _subscriptionId = await _rpc.SubscribeAsync("install");
                Subscribed = true;
            }
            catch (RpcException ex)
            {
                ErrorText = ErrorTexts.Friendly(ex);
            }
        }
        _rpc.InstallEvent += OnInstallEvent;
        _rpc.ConnectionStateChanged += OnConnectionChanged;
    }

    /// <summary>离开页面：退订（F3 离开页面即 unsubscribe）。</summary>
    public async Task LeaveAsync()
    {
        _rpc.InstallEvent -= OnInstallEvent;
        _rpc.ConnectionStateChanged -= OnConnectionChanged;
        if (Subscribed && _subscriptionId is not null)
        {
            try
            {
                await _rpc.UnsubscribeAsync(_subscriptionId);
            }
            catch
            {
                // 通道已断开等场景：静默
            }
            _subscriptionId = null;
            Subscribed = false;
        }
    }

    private void OnInstallEvent(object? sender, InstallEventArgs e)
    {
        if (Task is null || e.TaskId != Task.TaskId)
        {
            return; // 只渲染当前任务（沿承旧 onHostEvent 过滤）
        }
        if (e.Sequence <= _lastSequence)
        {
            return; // sequence 降序去重
        }
        _lastSequence = e.Sequence;
        Task = e.Task;
        if (!Task.IsActive)
        {
            // 终态：刷新清单状态（安装完成后可在运行时页设为默认）
            _ = _rpc.InvokeAsync(Op.RuntimeGetUserState);
        }
    }

    private void OnConnectionChanged(object? sender, RpcConnectionEventArgs e)
    {
        if (e.State == RpcConnectionState.Connected && Task is { } task)
        {
            // 断线对齐：不补发历史事件，以 status 拉取当前终态/进度
            _ = RunExclusiveAsync(async () =>
            {
                var latest = await _rpc.InvokeAsync<InstallTask>(Op.RuntimeInstallStatus, new { taskId = task.TaskId });
                if (latest is not null)
                {
                    Task = latest;
                }
            }, clearError: false);
        }
    }

    [RelayCommand]
    private Task PreviewPlanAsync() => RunExclusiveAsync(async () =>
    {
        Plan = null;
        Plan = await _rpc.InvokeAsync<InstallPlan>(Op.RuntimeInstallPreview, new
        {
            tool = Tool,
            selector = string.IsNullOrWhiteSpace(Selector) ? "latest" : Selector.Trim(),
            mirror = Mirror,
            expectedRevision = 0UL,
        });
    });

    /// <summary>开始安装（两步确认 → confirm:true；防抖：进行中隐藏入口）。</summary>
    [RelayCommand]
    private async Task StartAsync()
    {
        var snapshot = Plan;
        if (snapshot is null)
        {
            return;
        }
        var result = await DialogService.ConfirmAsync(
            $"安装 {snapshot.Tool} {snapshot.ResolvedVersion}？",
            $"将下载并解压到 {snapshot.TargetHome}。安装只登记到本机清单，不会切换全局默认，也不修改 PATH、注册表或已打开的终端。",
            "确认安装");
        if (result != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            var plan = Plan;
            if (plan is null)
            {
                return;
            }
            var task = await _rpc.InvokeAsync<InstallTask>(Op.RuntimeInstallStart, new
            {
                planId = plan.PlanId,
                planDigest = plan.PlanDigest,
                expectedRevision = 0UL,
                confirm = true,
            });
            _lastSequence = 0;
            Plan = null;
            Task = task;
        });
    }

    /// <summary>放弃当前计划。</summary>
    [RelayCommand]
    private void DropPlan() => Plan = null;

    /// <summary>取消（幂等：已终态再点返回当前终态不报错）。</summary>
    [RelayCommand]
    private Task CancelAsync() => RunExclusiveAsync(async () =>
    {
        var task = Task ?? throw new InvalidOperationException("没有进行中的安装任务。");
        var latest = await _rpc.InvokeAsync<InstallTask>(Op.RuntimeInstallCancel, new { taskId = task.TaskId });
        Task = latest ?? task;
    });

    /// <summary>失败终态重试：重新预览（旧「重新预览」语义）。</summary>
    [RelayCommand]
    private Task RetryPreviewAsync() => PreviewPlanAsync();
}
