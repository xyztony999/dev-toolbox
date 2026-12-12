using System.Text.Json;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;

namespace DevToolbox.Smoke;

/// <summary>
/// 真实 Go 服务 RPC 往返冒烟（D4 specs 验收清单第 3 项）。
/// 连真实 `dev-toolbox serve`（Unix domain socket），逐域调用只读方法。
/// 退出码：0=全部 PASS；1=有 FAIL；2=连接/握手失败（服务未起）。
/// </summary>
internal static class Program
{
    private static int _pass;
    private static int _fail;

    private static async Task<int> Main(string[] args)
    {
        var endpoint = Environment.GetEnvironmentVariable("DT_SMOKE_ENDPOINT");
        var options = new RpcClientOptions { PipeName = endpoint ?? string.Empty };
        Console.WriteLine($"endpoint: {(string.IsNullOrEmpty(endpoint) ? "(XDG 回退链默认)" : endpoint)}");

        // 与 RpcService 同样的拉起策略：先连既有端点，失败拉起 dev-toolbox serve 再轮询就绪
        await using var client = new DevToolboxRpcClient(options,
            _ => Task.Run(() => ServiceLauncher.LaunchServe(_)));
        try
        {
            var hello = await client.ConnectAsync();
            Step("service.hello", $"service={hello.ServiceVersion} frame={hello.FrameProtocol} compat={hello.Compat}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FATAL 连接/握手失败: {ex.Message}");
            return 2;
        }

        // ---- 只读方法集合（逐域）----
        await Call(client, Op.AppInfo, new { });
        await Call(client, Op.SettingsGet, new { });
        await Call(client, Op.SettingsToolStatuses, new { });
        await Call(client, Op.ProjectList, new { });
        await Call(client, Op.RuntimeGetUserState, new { });
        await Call(client, Op.GitListProfiles, new { });
        await Call(client, Op.GitKeyList, new { });
        await Call(client, Op.GitBootstrap, new { });
        await Call(client, Op.GitScanRepos, new { root = ".", depth = 1 });
        await Call(client, Op.RuntimeDiscover, new { tool = "golang" });
        await Call(client, Op.RuntimeInstallOptions, new { tool = "golang" });

        // 事件订阅 + 一条通知（channel.subscribe/unsubscribe）
        try
        {
            var subId = await client.SubscribeAsync("install");
            Step("channel.subscribe", $"subscriptionId={subId}");
            await client.UnsubscribeAsync(subId);
            Step("channel.unsubscribe", "ok");
        }
        catch (Exception ex)
        {
            Fail("channel.subscribe/unsubscribe", ex.Message);
        }

        Console.WriteLine();
        Console.WriteLine($"RESULT pass={_pass} fail={_fail}");
        return _fail == 0 ? 0 : 1;
    }

    private static async Task Call(DevToolboxRpcClient client, string op, object param)
    {
        try
        {
            var r = await client.InvokeAsync(op, param);   // 非泛型重载返回 JsonElement
            var text = r.ToString();
            Step(op, text.Length > 96 ? text[..96] + "…" : text);
        }
        catch (RpcException ex)
        {
            // 稳定业务错误也是有效往返（证明错误形态在链路上正确传达）
            Step(op + $" [{ex.Code}]", ex.Message.Length > 96 ? ex.Message[..96] + "…" : ex.Message);
        }
        catch (Exception ex)
        {
            Fail(op, ex.Message);
        }
    }

    private static void Step(string name, string detail)
    {
        _pass++;
        Console.WriteLine($"PASS {name,-34} {detail}");
    }

    private static void Fail(string name, string detail)
    {
        _fail++;
        Console.WriteLine($"FAIL {name,-34} {detail}");
    }
}
