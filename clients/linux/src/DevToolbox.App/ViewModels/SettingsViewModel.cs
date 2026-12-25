using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevToolbox.App.Services;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using DevToolbox.Client.Core.Theme;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// 设置页（D4 §12，旧 SettingsView.vue 五区块等价）：外观 / 源项目清单 / 运行时工具状态 / 会话快照 / 本机数据；
/// v1.2 增量第 6 区块：更新检查开关（settings.setUpdateCheck）。
/// 主题偏好真值在服务端；改动即 settings.setTheme（expectedRevision 乐观锁）；event.settings 到达自动重拉。
/// </summary>
public sealed partial class SettingsViewModel : PageViewModelBase
{
    /// <summary>既有设置写方法家族的乐观锁冲突稳定码（沿承，非新增）。</summary>
    private const string SettingsRevisionConflict = "CLIENT_SETTINGS_REVISION_CONFLICT";

    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;

    public ObservableCollection<SourceProject> SourceProjects { get; } = new();
    public ObservableCollection<ToolStatus> ToolStatuses { get; } = new();
    public ObservableCollection<SnapshotRecord> Snapshots { get; } = new();

    [ObservableProperty]
    private ClientSettingsView? _settings;

    [ObservableProperty]
    private ClientInfo? _info;

    [ObservableProperty]
    private string _accentDraft = AccentPalette.DefaultAccent;

    [ObservableProperty]
    private string _snapshotImportPayload = string.Empty;

    public ThemePref ThemePref => Settings is null ? ThemePref.System : ThemePrefExtensions.FromWire(Settings.Theme);

    // RadioButtons TwoWay（theme 预选状态由服务端真值推导；勾选经命令写回）
    public bool IsThemeSystem
    {
        get => ThemePref == ThemePref.System || ThemePref == ThemePref.Custom;
        set { if (value) { _ = ChangeThemeAsync(ThemePref.System); } }
    }

    public bool IsThemeLight
    {
        get => ThemePref == ThemePref.Light;
        set { if (value) { _ = ChangeThemeAsync(ThemePref.Light); } }
    }

    public bool IsThemeDark
    {
        get => ThemePref == ThemePref.Dark;
        set { if (value) { _ = ChangeThemeAsync(ThemePref.Dark); } }
    }

    [RelayCommand]
    private Task ExportSharedAsync() => ExportSnapshotAsync(includeLocal: false);

    [RelayCommand]
    private Task ExportWithLocalAsync() => ExportSnapshotAsync(includeLocal: true);

    [RelayCommand]
    private Task PickImportAsync() => PickImportSnapshotAsync();

    public bool AccentInvalid => !string.IsNullOrWhiteSpace(AccentDraft) && !AccentPalette.ValidAccent(AccentDraft);

    public string AccentDisplay => AccentPalette.NormalizeAccent(AccentDraft) is { Length: > 0 } normalized ? normalized : AccentPalette.DefaultAccent;

    public int LocalProjectCount => SourceProjects.Count(p => p.Binding == "local");
    public int SharedProjectCount => SourceProjects.Count(p => p.Binding == "shared");

    partial void OnAccentDraftChanged(string value)
    {
        OnPropertyChanged(nameof(AccentInvalid));
        OnPropertyChanged(nameof(AccentDisplay));
    }

    public string ConfigDir => Info?.ConfigDir ?? string.Empty;

    /// <summary>首屏：app.info + settings.get + toolStatuses。</summary>
    public Task LoadAsync() => RunExclusiveAsync(async () =>
    {
        var infoTask = _rpc.InvokeAsync<ClientInfo>(Op.AppInfo);
        var settingsTask = _rpc.InvokeAsync<ClientSettingsView>(Op.SettingsGet);
        var toolsTask = _rpc.InvokeAsync<List<ToolStatus>>(Op.SettingsToolStatuses);
        Info = await infoTask;
        ApplySettings(await settingsTask);
        ToolStatuses.Clear();
        foreach (var tool in await toolsTask ?? new List<ToolStatus>())
        {
            ToolStatuses.Add(tool);
        }
    });

    private void ApplySettings(ClientSettingsView? settings)
    {
        Settings = settings;
        SourceProjects.Clear();
        Snapshots.Clear();
        if (settings is not null)
        {
            foreach (var project in settings.SourceProjects)
            {
                SourceProjects.Add(project);
            }
            foreach (var snapshot in settings.Snapshots)
            {
                Snapshots.Add(snapshot);
            }
            AccentDraft = string.IsNullOrWhiteSpace(settings.CustomAccent) ? AccentDraft : settings.CustomAccent;
            ThemeService.Instance.Apply(settings.Theme, settings.CustomAccent);
            // 自动检查开关真值同步到壳层红点/提示条（本出口写 setUpdateCheck 成功后立即清除——D4 §12 v1.2）
            UpdateCheckStore.Instance.ApplyAutoCheckEnabled(settings.AutoCheckUpdates);
        }
        OnPropertyChanged(nameof(LocalProjectCount));
        OnPropertyChanged(nameof(SharedProjectCount));
        OnPropertyChanged(nameof(ThemePref));
        OnPropertyChanged(nameof(AutoCheckUpdates));
    }

    /// <summary>外观切换（乐观锁 expectedRevision；冲突时刷新重试提示）。</summary>
    private Task ChangeThemeAsync(ThemePref pref) => RunExclusiveAsync(async () =>
    {
        var current = Settings ?? throw new RpcException(RpcErrorCodes.InvalidRequest, "设置尚未加载。");
        var updated = await _rpc.InvokeAsync<ClientSettingsView>(Op.SettingsSetTheme, new
        {
            mode = pref.ToWire(),
            accent = pref == ThemePref.Custom ? AccentPalette.NormalizeAccent(AccentDraft) : string.Empty,
            expectedRevision = current.Revision,
        });
        ApplySettings(updated);
        InfoMessage = "外观已保存";
    });

    [RelayCommand]
    private Task SetThemeSystemAsync() => ChangeThemeAsync(ThemePref.System);

    [RelayCommand]
    private Task SetThemeLightAsync() => ChangeThemeAsync(ThemePref.Light);

    [RelayCommand]
    private Task SetThemeDarkAsync() => ChangeThemeAsync(ThemePref.Dark);

    /// <summary>自定义强调色：客户端同一校验规则（AccentPalette）通过后写服务端。</summary>
    [RelayCommand]
    private Task ApplyAccentAsync() => RunExclusiveAsync(async () =>
    {
        var accent = AccentPalette.NormalizeAccent(AccentDraft);
        if (accent.Length == 0)
        {
            ErrorText = "颜色格式应为 #rgb 或 #rrggbb";
            return;
        }
        await ChangeThemeAsync(ThemePref.Custom);
    });

    // ---- 更新检查区块（D4 §12 v1.2 增量，等价 WinUI3 §12 第 6 条）----

    /// <summary>
    /// 「启动后自动检查更新」开关（ToggleSwitch TwoWay）：初值取 settings.get 的 autoCheckUpdates
    /// （缺省按开）；切换即 settings.setUpdateCheck（expectedRevision 乐观锁）。
    /// </summary>
    public bool AutoCheckUpdates
    {
        get => Settings?.AutoCheckUpdates ?? true;
        set
        {
            if (Busy)
            {
                // 请求已在进行：开关弹回服务端真值，避免显示未落库的状态
                OnPropertyChanged(nameof(AutoCheckUpdates));
                return;
            }
            if (Settings is null || value == Settings.AutoCheckUpdates)
            {
                OnPropertyChanged(nameof(AutoCheckUpdates));
                return;
            }
            _ = SetUpdateCheckAsync(value);
        }
    }

    /// <summary>开关写（乐观锁；冲突时重新拉取设置让开关回到服务端真值并提示重试）。</summary>
    private async Task SetUpdateCheckAsync(bool enabled)
    {
        await RunExclusiveAsync(async () =>
        {
            try
            {
                var updated = await _rpc.InvokeAsync<ClientSettingsView>(Op.SettingsSetUpdateCheck, new
                {
                    enabled,
                    expectedRevision = Settings?.Revision ?? 0UL,
                });
                ApplySettings(updated);
                InfoMessage = enabled ? "已开启自动检查更新。" : "已关闭自动检查更新。";
            }
            catch (RpcException ex) when (ex.Code == SettingsRevisionConflict)
            {
                // 设置刚被其他出口改动：重新拉取，开关复位到服务端真值后提示重试
                try
                {
                    ApplySettings(await _rpc.InvokeAsync<ClientSettingsView>(Op.SettingsGet));
                }
                catch (RpcException)
                {
                }
                ErrorText = "设置刚在其他窗口被改动，开关已按最新状态复位，请重新拨动。";
            }
            finally
            {
                // 写失败（网络/断连等）时开关弹回当前服务端真值
                OnPropertyChanged(nameof(AutoCheckUpdates));
            }
        }, clearError: true);
    }

    /// <summary>登记源项目（FolderPicker + 备注；内部=scan+register+binding）。</summary>
    [RelayCommand]
    private async Task AddSourceProjectAsync()
    {
        var path = await FilePickerService.PickFolderAsync(WindowHost.Owner);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            var label = System.IO.Path.GetFileName(path.TrimEnd('\\', '/'));
            var updated = await _rpc.InvokeAsync<ClientSettingsView>(Op.SettingsAddSourceProject, new
            {
                path,
                label,
                binding = "local",
                expectedRevision = Settings?.Revision ?? 0UL,
            });
            ApplySettings(updated);
            InfoMessage = "源项目已登记";
        });
    }

    /// <summary>移除源项目（confirm → removed 幂等）。</summary>
    public async Task RemoveSourceProjectAsync(SourceProject project)
    {
        var confirm = await DialogService.ConfirmAsync(
            "移除这个源项目？",
            $"只会从本机设置中移除 {project.Path}；不会删除磁盘上的任何文件。",
            "移除");
        if (confirm != ConfirmResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            var result = await _rpc.InvokeAsync<SettingsResult>(Op.SettingsRemoveSourceProject, new
            {
                path = project.Path,
                expectedRevision = Settings?.Revision ?? 0UL,
            });
            ApplySettings(result?.Settings);
            InfoMessage = result?.Removed == true ? "源项目已移除" : "该源项目已不存在";
        });
    }

    /// <summary>导出快照（含共享项目可选）→ FileSavePicker 落盘。</summary>
    public async Task ExportSnapshotAsync(bool includeLocal)
    {
        await RunExclusiveAsync(async () =>
        {
            var result = await _rpc.InvokeAsync<SnapshotPayload>(Op.SettingsExportSnapshot, new
            {
                label = "dev-toolbox-settings",
                includeSharedProjects = includeLocal,
            });
            if (result is null)
            {
                return;
            }
            var path = await FilePickerService.SaveFileAsync(WindowHost.Owner,
                $"dev-toolbox-snapshot-{Digest(result.Snapshot.Digest, 12)}",
                new Dictionary<string, IReadOnlyList<string>> { ["JSON"] = new[] { ".json" } });
            if (string.IsNullOrEmpty(path))
            {
                return; // 用户取消
            }
            await System.IO.File.WriteAllTextAsync(path, result.Payload);
            InfoMessage = $"快照已导出：{path}";
        });
    }

    /// <summary>导入快照：选文件 → 预览（payload 展示）→ 确认对话框 → confirm:true + confirmBackup:true（备份无条件，无开关）。</summary>
    public async Task PickImportSnapshotAsync()
    {
        var payload = await FilePickerService.OpenTextFileAsync(WindowHost.Owner, ".json");
        if (string.IsNullOrWhiteSpace(payload))
        {
            return;
        }
        SnapshotImportPayload = payload;
        OnPropertyChanged(nameof(HasImportPayload));
    }

    public bool HasImportPayload => !string.IsNullOrWhiteSpace(SnapshotImportPayload);

    public string ImportDigestPreview
    {
        get
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(SnapshotImportPayload);
                if (doc.RootElement.TryGetProperty("digest", out var digest))
                {
                    return Digest(digest.GetString() ?? string.Empty, 12);
                }
            }
            catch
            {
            }
            return "（不是有效的 JSON 快照文件或缺少摘要，导入会被拒绝）";
        }
    }

    partial void OnSnapshotImportPayloadChanged(string value) => OnPropertyChanged(nameof(ImportDigestPreview));

    /// <summary>执行快照导入（两步确认；沿承 record 备份记录）。</summary>
    [RelayCommand]
    public async Task ConfirmImportSnapshotAsync()
    {
        if (string.IsNullOrWhiteSpace(SnapshotImportPayload))
        {
            return;
        }
        var confirm = await DialogService.ConfirmAsync(
            "导入会话快照？",
            $"摘要 {ImportDigestPreview}；导入会写入本机设置并备份原始文件。相同摘要重复导入不会产生新记录。",
            "确认导入");
        if (confirm != ConfirmResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            var result = await _rpc.InvokeAsync<SettingsResult>(Op.SettingsImportSnapshot, new
            {
                payload = SnapshotImportPayload,
                confirm = true,
                // 备份在服务端 ImportSnapshot 内无条件执行（clientsettings/snapshot.go:111），
                // 客户端恒发 confirmBackup=true；实现裁定见 D4 §8 偏差备案。
                confirmBackup = true,
                expectedRevision = Settings?.Revision ?? 0UL,
            });
            ApplySettings(result?.Settings);
            SnapshotImportPayload = string.Empty;
            var record = result?.Record;
            InfoMessage = record is { Applied: > 0 }
                ? $"已应用 {record.Applied} 项，备份 {record.Skipped} 项，备份在 {record.BackupPath}。"
                : "该快照此前已导入";
        });
    }

    private static string Digest(string digest, int length) => digest.Length <= length ? digest : digest[..length];

    /// <summary>打开数据目录（app.open kind=config 白名单）。</summary>
    [RelayCommand]
    private Task OpenConfigDirAsync() => RunExclusiveAsync(async () =>
    {
        if (Info is not null)
        {
            await _rpc.InvokeAsync(Op.AppOpen, new { kind = "config", target = Info.ConfigDir });
        }
    });

    [ObservableProperty]
    private string _infoMessage = string.Empty;

    public bool HasInfoMessage => !string.IsNullOrWhiteSpace(InfoMessage);
}
