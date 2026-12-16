using CommunityToolkit.Mvvm.ComponentModel;
using DevToolbox.App.Services;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;

namespace DevToolbox.App.ViewModels;

/// <summary>关于页（D4 §13）：版本/这台机器/来源三区块（旧 AboutView.vue 等价）。</summary>
public sealed partial class AboutViewModel : PageViewModelBase
{
    private readonly DevToolboxRpcClient _rpc = RpcService.Instance.Client;

    public const string RepoUrl = "https://github.com/xyztony999/dev-toolbox";

    [ObservableProperty]
    private ClientInfo? _info;

    public string VersionText => Info is null ? "正在读取…" : $"DevToolbox {Info.Version}";

    public string ClientVersionText => string.IsNullOrEmpty(Info?.Version) ? "正在读取…" : Info.Version;

    public string ScannerText => string.IsNullOrEmpty(Info?.ScanToolVersion) ? "正在读取…" : $"第 {Info.ScanToolVersion} 版";

    public string OsArch => FormatOs(Info?.Os, Info?.Arch);

    partial void OnInfoChanged(ClientInfo? value)
    {
        OnPropertyChanged(nameof(VersionText));
        OnPropertyChanged(nameof(ClientVersionText));
        OnPropertyChanged(nameof(ScannerText));
        OnPropertyChanged(nameof(OsArch));
        OnPropertyChanged(nameof(ServiceText));
    }

    /// <summary>服务进程信息（握手结果；未连接时为空）。</summary>
    public string ServiceText
    {
        get
        {
            var hello = RpcService.Instance.Client.LastHello;
            return hello is null ? "未连接" : $"dev-toolbox serve（v{hello.ServiceVersion}，pid {hello.Instance?.Pid}）";
        }
    }

    /// <summary>宿主行：按运行平台如实标注（WinUI3 侧为 Windows App SDK，本侧为 Avalonia）。</summary>
    public string HostText =>
        System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Linux)
            ? "Avalonia 原生客户端（Linux，X11/Wayland）"
            : "Avalonia 原生客户端";

    private static string FormatOs(string? os, string? arch)
    {
        if (string.IsNullOrEmpty(os) && string.IsNullOrEmpty(arch))
        {
            return "正在读取…";
        }
        var osName = os switch
        {
            "windows" => "Windows",
            "linux" => "Linux",
            "darwin" => "macOS",
            null or "" => "未知系统",
            _ => os,
        };
        var archName = arch switch
        {
            "amd64" => "x64",
            "386" => "x86",
            "arm64" => "ARM64",
            null or "" => "",
            _ => arch,
        };
        return string.IsNullOrEmpty(archName) ? osName : $"{osName} · {archName}";
    }

    public Task LoadAsync() => RunExclusiveAsync(async () =>
    {
        Info = await _rpc.InvokeAsync<ClientInfo>(Op.AppInfo);
    });

    /// <summary>查看项目主页（app.open kind=repo；白名单外会被服务端拒绝，错误直显）。</summary>
    public Task OpenRepoAsync(string target) => RunExclusiveAsync(async () =>
    {
        await _rpc.InvokeAsync(Op.AppOpen, new { kind = "repo", target });
    });
}
