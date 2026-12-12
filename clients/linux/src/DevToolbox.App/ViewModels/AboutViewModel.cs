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

    public string VersionText => Info is null ? string.Empty : $"DevToolbox {Info.Version}";

    public string OsArch => Info is null ? string.Empty : $"{Info.Os} / {Info.Arch}";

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
