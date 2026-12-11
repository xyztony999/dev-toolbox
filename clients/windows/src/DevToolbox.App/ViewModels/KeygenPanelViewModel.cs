using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevToolbox.App.Services;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Microsoft.UI.Xaml.Controls;

namespace DevToolbox.App.ViewModels;

/// <summary>
/// KeygenPanel 内嵌区（D4 §10，旧 KeygenPanel.vue 等价）：能力探测 → 生成（预览/确认）→
/// KeygenResult 卡；部分失败 GIT_KEYGEN_PROFILE_WRITE_FAILED 呈现 partial + 重试写档案；
/// 选用本机密钥 + 导出（FileSavePicker）。
/// </summary>
public sealed partial class KeygenPanelViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;

    public ObservableCollection<LocalKeySummary> Keys { get; } = new();

    [ObservableProperty]
    private KeygenOptions? _options;

    [ObservableProperty]
    private string _profileId = string.Empty;

    [ObservableProperty]
    private string _profileName = string.Empty;

    [ObservableProperty]
    private string _profileEmail = string.Empty;

    [ObservableProperty]
    private string _keyType = "openpgp";

    [ObservableProperty]
    private string _algorithm = "ed25519";

    [ObservableProperty]
    private string _expiry = "never";

    [ObservableProperty]
    private string _passphrase = string.Empty;

    [ObservableProperty]
    private string _comment = string.Empty;

    [ObservableProperty]
    private string _outputPath = string.Empty;

    [ObservableProperty]
    private bool _enableGpgSign = true;

    [ObservableProperty]
    private KeygenPlan? _plan;

    [ObservableProperty]
    private KeygenResult? _result;

    [ObservableProperty]
    private KeygenResult? _partialResult;

    [ObservableProperty]
    private string _selectKeyType = "openpgp";

    /// <summary>目标档案（页签宿主形态：用户从档案清单选择；档案编辑对话框注入时跳过此入口）。</summary>
    [ObservableProperty]
    private GitProfile? _selectedProfile;

    public IReadOnlyList<string> KeyTypeChoices { get; } = new[] { "openpgp", "ssh" };

    public ObservableCollection<GitProfile> Profiles { get; } = new();

    public KeygenPanelViewModel()
    {
        // Busy 变化影响按钮可用性（基类已生成 OnBusyChanged 实现，经订阅联动派生属性）
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Busy))
            {
                OnPropertyChanged(nameof(CanGenerate));
                OnPropertyChanged(nameof(GenerateNotBusy));
            }
            if (e.PropertyName == nameof(ProfileName) || e.PropertyName == nameof(ProfileEmail))
            {
                OnPropertyChanged(nameof(ShowOpenpgpNameHint));
            }
            if (e.PropertyName == nameof(Passphrase))
            {
                OnPropertyChanged(nameof(PassphraseText));
            }
        };
    }

    /// <summary>页签宿主形态：拉取档案清单（git.profileList）。</summary>
    public Task LoadProfilesAsync() => RunExclusiveAsync(async () =>
    {
        var result = await _rpc.InvokeAsync<GitProfilesResult>(Op.GitListProfiles);
        var profiles = result?.Profiles ?? new List<GitProfile>();
        Profiles.Clear();
        foreach (var profile in profiles)
        {
            Profiles.Add(profile);
        }
    });

    partial void OnSelectedProfileChanged(GitProfile? value)
    {
        ProfileId = value?.Id ?? string.Empty;
        ProfileName = value?.Name ?? string.Empty;
        ProfileEmail = value?.Email ?? string.Empty;
    }

    partial void OnOptionsChanged(KeygenOptions? value)
    {
        ApplyDefaults(KeyType);
        OnPropertyChanged(nameof(CurrentTool));
        OnPropertyChanged(nameof(GenerateToolMissing));
        OnPropertyChanged(nameof(GenerateToolMissingText));
        OnPropertyChanged(nameof(SelectTool));
        OnPropertyChanged(nameof(SelectToolMissing));
        OnPropertyChanged(nameof(SelectToolMissingText));
        OnPropertyChanged(nameof(ShowKeyEmpty));
    }

    partial void OnKeyTypeChanged(string value)
    {
        ApplyDefaults(value);
        Plan = null;
        Result = null;
        OnPropertyChanged(nameof(IsSsh));
        OnPropertyChanged(nameof(NotIsSsh));
        OnPropertyChanged(nameof(GenerateToolMissingText));
        OnPropertyChanged(nameof(GenerateToolMissing));
        OnPropertyChanged(nameof(ShowOpenpgpNameHint));
    }

    partial void OnSelectKeyTypeChanged(string value)
    {
        _ = LoadKeysAsync();
        OnPropertyChanged(nameof(SelectTool));
        OnPropertyChanged(nameof(SelectToolMissing));
        OnPropertyChanged(nameof(SelectToolMissingText));
    }

    partial void OnPlanChanged(KeygenPlan? value)
    {
        OnPropertyChanged(nameof(CanGenerate));
        OnPropertyChanged(nameof(HasPlan));
        OnPropertyChanged(nameof(PlanToolPath));
        OnPropertyChanged(nameof(PlanSteps));
        OnPropertyChanged(nameof(PlanGpgFormat));
        OnPropertyChanged(nameof(PlanGpgSignText));
        OnPropertyChanged(nameof(HasPlanWarnings));
        OnPropertyChanged(nameof(PlanWarnings));
        OnPropertyChanged(nameof(PlanWouldFail));
        OnPropertyChanged(nameof(HasPlanWouldFail));
    }

    partial void OnResultChanged(KeygenResult? value)
    {
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(ResultFingerprint));
        OnPropertyChanged(nameof(ResultPublicKeyPath));
        OnPropertyChanged(nameof(ResultSigningKey));
        OnPropertyChanged(nameof(ResultWarning));
        OnPropertyChanged(nameof(ResultHasWarning));
        OnPropertyChanged(nameof(ResultWarningText));
    }

    partial void OnPartialResultChanged(KeygenResult? value)
    {
        OnPropertyChanged(nameof(HasPartialResult));
        OnPropertyChanged(nameof(HasPartialFailure));
        OnPropertyChanged(nameof(PartialFingerprint));
        OnPropertyChanged(nameof(PartialSigningKey));
    }

    public KeygenToolStatus? CurrentTool => (Options?.Tools ?? new List<KeygenToolStatus>())
        .FirstOrDefault(t => t.KeyType == KeyType);

    public bool OpenpgpReady => !string.IsNullOrWhiteSpace(ProfileName) && !string.IsNullOrWhiteSpace(ProfileEmail);

    public bool CanGenerate
    {
        get
        {
            if (string.IsNullOrWhiteSpace(ProfileId))
            {
                return false;
            }
            if (CurrentTool?.Available != true)
            {
                return false;
            }
            if (KeyType == "openpgp" && !OpenpgpReady)
            {
                return false;
            }
            if (!string.IsNullOrEmpty(Plan?.WouldFail))
            {
                return false;
            }
            return !Busy;
        }
    }

    public IReadOnlyList<string> AlgorithmChoices
    {
        get
        {
            var values = Options?.Algorithms.FirstOrDefault(a => a.KeyType == KeyType)?.Values
                         ?? new List<string>();
            return values;
        }
    }

    public IReadOnlyList<string> ExpiryChoices
    {
        get
        {
            var values = Options?.Expiries.FirstOrDefault(e => e.KeyType == KeyType)?.Values ?? new List<string> { "never" };
            return values;
        }
    }

    public string SshPathHint => Options?.SshDefaultPathHint ?? $"~/.ssh/devtoolbox_{ProfileId}";

    public bool SshExpiryLocked => KeyType == "ssh";

    public string PlanWouldFail => Plan?.WouldFail ?? string.Empty;

    public string ResultSigningKey => Result?.SigningKey ?? string.Empty;
    public string ResultFingerprint => Result?.Fingerprint ?? string.Empty;
    public string ResultPublicKeyPath => Result?.PublicKeyPath ?? string.Empty;
    public string ResultWarning => Result?.Warning ?? string.Empty;

    public string ExpiryLabel(string expiry) => expiry switch
    {
        "never" => "永不过期",
        "1y" => "1 年",
        "2y" => "2 年",
        "5y" => "5 年",
        _ => expiry,
    };

    public string AlgorithmLabel(string algorithm) => algorithm switch
    {
        "ed25519" => "Ed25519",
        "rsa4096" => "RSA 4096",
        "rsa3072" => "RSA 3072",
        "nistp256" => "NIST P-256",
        "ecdsa256" => "ECDSA P-256",
        _ => algorithm,
    };

    partial void OnProfileIdChanged(string value) => OnPropertyChanged(nameof(CanGenerate));
    partial void OnProfileNameChanged(string value) => OnPropertyChanged(nameof(OpenpgpReady));
    partial void OnProfileEmailChanged(string value) => OnPropertyChanged(nameof(OpenpgpReady));

    private void ApplyDefaults(string type)
    {
        var defaults = Options?.Defaults is null ? null : type switch
        {
            "openpgp" => Options.Defaults.OpenPgp,
            "ssh" => Options.Defaults.Ssh,
            _ => null,
        };
        if (defaults is not null)
        {
            Algorithm = defaults.Algorithm;
            Expiry = type == "ssh" ? "never" : defaults.Expiry;
        }
        else if (type == "ssh")
        {
            Expiry = "never";
        }
        var allowed = AlgorithmChoices;
        if (allowed.Count > 0 && !allowed.Contains(Algorithm))
        {
            Algorithm = allowed[0];
        }
        OnPropertyChanged(nameof(AlgorithmChoices));
        OnPropertyChanged(nameof(ExpiryChoices));
        OnPropertyChanged(nameof(SshExpiryLocked));
        OnPropertyChanged(nameof(SshPathHint));
    }

    // ---- 派生属性（x:Bind 纪律：可空链/可见性一律在此展开） ----

    public bool GenerateNotBusy => !Busy;

    public bool HasPlan => Plan is not null;

    public bool HasResult => Result is not null;

    public bool HasPartialResult => PartialResult is not null;

    public string PartialFingerprint => PartialResult?.Fingerprint ?? string.Empty;

    public string PartialSigningKey => PartialResult?.SigningKey ?? string.Empty;

    public bool GenerateToolMissing => CurrentTool is { Available: false };

    public string GenerateToolMissingText => KeyType == "ssh"
        ? "未检测到 ssh-keygen，请安装后再试"
        : "未检测到 gpg，请安装后再试";

    public bool ShowOpenpgpNameHint => KeyType == "openpgp" && !OpenpgpReady;

    public bool IsSsh => KeyType == "ssh";

    public bool NotIsSsh => KeyType != "ssh";

    public string PlanToolPath => Plan?.ToolPath ?? string.Empty;

    public IReadOnlyList<string> PlanSteps => Plan?.CommandSummary ?? new List<string>();

    public string PassphraseText => string.IsNullOrEmpty(Passphrase) ? "（未设置）" : "（已设置，不展示）";

    public string PlanGpgFormat => Plan?.ProfilePatch?.GpgFormat ?? string.Empty;

    public string PlanGpgSignText => Plan?.ProfilePatch?.GpgSign == true ? "true" : "false";

    public bool HasPlanWarnings => (Plan?.Warnings?.Count ?? 0) > 0;

    public bool HasPlanWouldFail => !string.IsNullOrEmpty(Plan?.WouldFail);



    public IReadOnlyList<string> PlanWarnings => Plan?.Warnings ?? new List<string>();

    /// <summary>选用区工具状态（按 SelectKeyType 展开，与生成区独立）。</summary>
    public KeygenToolStatus? SelectTool => (Options?.Tools ?? new List<KeygenToolStatus>())
        .FirstOrDefault(t => t.KeyType == SelectKeyType);

    public bool SelectToolMissing => SelectTool is { Available: false };

    public string SelectToolMissingText => SelectKeyType == "ssh"
        ? "未检测到 ssh-keygen，请安装后再试"
        : "未检测到 gpg，请安装后再试";

    public bool HasKeys => Keys.Count > 0;

    public bool ShowKeyEmpty => !HasKeys && !SelectToolMissing;

    public bool ResultHasWarning => !string.IsNullOrEmpty(ResultWarning)
        || (Result is { LocalKeyCreated: true, ProfileUpdated: false });

    public string ResultWarningText => string.IsNullOrEmpty(ResultWarning)
        ? "密钥已生成，档案签名字段尚未写入"
        : ResultWarning;

    public Task LoadOptionsAsync() => RunExclusiveAsync(async () =>
    {
        Options = await _rpc.InvokeAsync<KeygenOptions>(Op.GitKeygenOptions);
    });

    /// <summary>本机密钥清单（keyType 过滤；工具不可用时清空）。</summary>
    public Task LoadKeysAsync() => RunExclusiveAsync(async () =>
    {
        Keys.Clear();
        var tool = (Options?.Tools ?? new List<KeygenToolStatus>()).FirstOrDefault(t => t.KeyType == SelectKeyType);
        if (tool is { Available: false })
        {
            return;
        }
        if (Options is null)
        {
            Options = await _rpc.InvokeAsync<KeygenOptions>(Op.GitKeygenOptions);
        }
        var keys = await _rpc.InvokeAsync<List<LocalKeySummary>>(Op.GitKeyList, new { keyType = SelectKeyType }) ?? new List<LocalKeySummary>();
        foreach (var key in keys)
        {
            Keys.Add(key);
        }
        OnPropertyChanged(nameof(HasKeys));
        OnPropertyChanged(nameof(ShowKeyEmpty));
    });

    /// <summary>生成预览（dryRun=true；keygenPreview）。</summary>
    [RelayCommand]
    public Task PreviewAsync() => RunExclusiveAsync(async () =>
    {
        Plan = null;
        Plan = await _rpc.InvokeAsync<KeygenPlan>(Op.GitKeygenPreview, BuildRequest(dryRun: true));
        OnPropertyChanged(nameof(CanGenerate));
    });

    private KeygenCreateRequest BuildRequest(bool dryRun)
    {
        var request = new KeygenCreateRequest
        {
            ProfileId = ProfileId,
            KeyType = KeyType,
            Algorithm = Algorithm,
            Expiry = KeyType == "ssh" ? "never" : Expiry,
            EnableGpgSign = EnableGpgSign,
            DryRun = dryRun,
            Confirm = !dryRun,
        };
        // 凭据纪律：passphrase 仅进请求帧，不缓存
        if (!string.IsNullOrEmpty(Passphrase))
        {
            request.Passphrase = Passphrase;
        }
        if (!string.IsNullOrEmpty(Comment))
        {
            request.Comment = Comment;
        }
        if (KeyType == "ssh" && !string.IsNullOrWhiteSpace(OutputPath))
        {
            request.OutputPath = OutputPath.Trim();
        }
        return request;
    }

    /// <summary>生成（两步确认 → keygenCreate confirm:true）。</summary>
    public async Task CreateAsync()
    {
        if (!CanGenerate)
        {
            return;
        }
        var confirm = await DialogService.ConfirmAsync(
            "生成并写入档案",
            $"类型 {KeyType}，算法 {AlgorithmLabel(Algorithm)}，档案 {ProfileId}",
            "生成");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            var created = await _rpc.InvokeAsync<KeygenResult>(Op.GitKeygenCreate, BuildRequest(dryRun: false));
            Passphrase = string.Empty; // 一次性：处理即清零
            Result = created;
            if (created is not null && created.ProfileUpdated)
            {
                InfoMessage = "已更新档案的签名字段";
            }
        });
    }

    /// <summary>
    /// 部分失败呈现（GIT_KEYGEN_PROFILE_WRITE_FAILED + error.data.partial）：照常展示 KeygenResult，
    /// 并提供「重试写档案」入口（keySelect 路径）。旧版「部分成功不吞结果」行为沿承。
    /// </summary>
    public Task RetryProfileWriteAsync()
    {
        var partial = PartialResult;
        if (partial is null || partial.Profile is null)
        {
            return Task.CompletedTask;
        }
        return RunExclusiveAsync(async () =>
        {
            var result = await _rpc.InvokeAsync<KeygenResult>(Op.GitKeySelect, new
            {
                profileId = partial.Profile.Id,
                keyType = partial.KeyType,
                id = ExtractKeyId(partial.SigningKey),
                enableGpgSign = partial.Profile.GpgSign == true,
                confirm = true,
            });
            PartialResult = null;
            Result = result;
            InfoMessage = "档案签名字段已补写";
        });
    }

    private static string ExtractKeyId(string signingKey)
        => signingKey.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? signingKey;

    /// <summary>从 RPC 异常中提取部分失败结果（error.data.partial → KeygenResult）。</summary>
    public void CapturePartialFailure(RpcException ex)
    {
        if (ex.Partial is { } partial)
        {
            try
            {
                PartialResult = partial.Deserialize<KeygenResult>(RpcJson.Options);
            }
            catch
            {
                PartialResult = null;
            }
        }
        OnPropertyChanged(nameof(HasPartialFailure));
    }

    public bool HasPartialFailure => PartialResult is not null;

    /// <summary>选用本机密钥到档案（confirm）。</summary>
    public async Task SelectKeyAsync(LocalKeySummary key)
    {
        var confirm = await DialogService.ConfirmAsync(
            "选用并写入档案",
            $"将把 {key.Fingerprint} 写入档案 {ProfileId}",
            "选用");
        if (confirm != ContentDialogResult.Primary)
        {
            return;
        }
        await RunExclusiveAsync(async () =>
        {
            var result = await _rpc.InvokeAsync<KeygenResult>(Op.GitKeySelect, new
            {
                profileId = ProfileId,
                keyType = key.KeyType,
                id = key.Id,
                enableGpgSign = EnableGpgSign,
                confirm = true,
            });
            Result = result;
            InfoMessage = result?.ProfileUpdated == true ? "已更新档案的签名字段" : "已选用密钥";
        });
    }

    /// <summary>复制公钥到剪贴板（git.keyExport 不带 writePath → publicKeyPreview；凭据纪律：仅公钥，无隐私）。</summary>
    public async Task CopyPublicKeyAsync(LocalKeySummary key)
    {
        await RunExclusiveAsync(async () =>
        {
            var export = await _rpc.InvokeAsync<PublicKeyExport>(Op.GitKeyExport, new KeyExportRequest
            {
                KeyType = key.KeyType,
                Id = key.Id,
                Overwrite = false,
                Confirm = false,
            });
            var text = export?.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                InfoMessage = "这把密钥没有可复制的公钥文本";
                return;
            }
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(text);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
            InfoMessage = "公钥已复制到剪贴板";
        });
    }

    /// <summary>导出公钥（FileSavePicker 选 writePath；覆盖写需 confirm）。</summary>
    public async Task ExportKeyAsync(LocalKeySummary key)
    {
        await RunExclusiveAsync(async () =>
        {
            var path = await FilePickerService.SaveFileAsync(
                $"devtoolbox_{key.Id}",
                new Dictionary<string, IReadOnlyList<string>> { ["公钥"] = new[] { ".pub", ".asc" }, ["文本"] = new[] { ".txt" } });
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            var overwrite = System.IO.File.Exists(path);
            if (overwrite)
            {
                var confirm = await DialogService.ConfirmAsync("目标文件已存在", $"覆盖写入 {path}？", "覆盖");
                if (confirm != ContentDialogResult.Primary)
                {
                    return;
                }
            }
            var export = await _rpc.InvokeAsync<PublicKeyExport>(Op.GitKeyExport, new KeyExportRequest
            {
                KeyType = key.KeyType,
                Id = key.Id,
                WritePath = path,
                Overwrite = true,
                Confirm = true,
            });
            if (export is not null)
            {
                InfoMessage = string.IsNullOrEmpty(export.WrittenPath)
                    ? "公钥已生成（见预览）"
                    : $"公钥已写入 {export.WrittenPath}";
            }
        });
    }

    /// <summary>浏览输出目录（SSH 私钥路径可选指定）。</summary>
    public async Task BrowseOutputAsync()
    {
        var dir = await FilePickerService.PickFolderAsync();
        if (!string.IsNullOrWhiteSpace(dir))
        {
            var sep = dir.Contains('\\') ? '\\' : '/';
            OutputPath = $"{dir.TrimEnd('\\', '/')}{sep}devtoolbox_{ProfileId}";
        }
    }

    [ObservableProperty]
    private string _infoMessage = string.Empty;

    public bool HasInfoMessage => !string.IsNullOrWhiteSpace(InfoMessage);
}
