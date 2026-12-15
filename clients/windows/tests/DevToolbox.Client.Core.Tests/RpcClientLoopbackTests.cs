using System.Text.Json;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Xunit;

namespace DevToolbox.Client.Core.Tests;

/// <summary>
/// RPC 客户端 ↔ mock 服务端 回环测试：握手门禁、请求匹配、稳定错误码、事件订阅、断线重连。
/// 注意：这是客户端协议层的本地验证（in-proc NamedPipe），不等于对真实 Go 服务的 RPC 往返验证。
/// </summary>
public sealed class RpcClientLoopbackTests : IAsyncLifetime
{
    private MockGoService? _service;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_service is not null)
        {
            await _service.DisposeAsync();
        }
    }

    private MockGoService StartService()
    {
        _service = new MockGoService(TestPipes.Next());
        _service.Start();
        return _service;
    }

    private static RpcClientOptions Options(string pipeName) => new()
    {
        PipeName = pipeName,
        ClientKind = "client",
        ClientVersion = "0.2.0",
        KeepAliveInterval = TimeSpan.FromMilliseconds(200), // 测试用短保活
        ConnectTimeout = TimeSpan.FromSeconds(3),
        ReconnectBackoffInitial = TimeSpan.FromMilliseconds(100),
        ReconnectBackoffMax = TimeSpan.FromMilliseconds(600),
    };

    [Fact]
    public async Task Connect_HelloIsFirstFrame_AndResultTyped()
    {
        var service = StartService();
        await using var client = new DevToolboxRpcClient(Options(service.PipeName));
        var hello = await client.ConnectAsync();

        Assert.True(service.SawHello(out var frame));
        Assert.Equal(Op.ServiceHello, frame.GetProperty("method").GetString());
        var helloParams = frame.GetProperty("params");
        Assert.Equal("client", helloParams.GetProperty("clientKind").GetString());
        Assert.Equal("0.2.0", helloParams.GetProperty("clientVersion").GetString());

        Assert.Equal("0.2.0", hello.ServiceVersion);
        Assert.Equal(1, hello.FrameProtocol);
        Assert.Equal("compatible", hello.Compat);
        Assert.True(hello.Instance!.Pid > 0);
        Assert.True(client.IsConnected);
    }

    [Fact]
    public async Task Invoke_TypedResultWithCamelCaseBinding()
    {
        var service = StartService();
        service.Handler = (method, _) => method == Op.ProjectList
            ? new[]
            {
                new
                {
                    id = "p1",
                    displayName = "示例项目",
                    rootPath = @"D:\code\demo",
                    repositories = Array.Empty<object>(),
                    modules = Array.Empty<object>(),
                    scanStatus = "complete",
                    createdAt = "2026-12-10T00:00:00Z",
                    lastScanAt = "2026-12-10T00:00:00Z",
                    revision = 3,
                },
            }
            : null;

        await using var client = new DevToolboxRpcClient(Options(service.PipeName));
        await client.ConnectAsync();
        var projects = await client.InvokeAsync<List<Project>>(Op.ProjectList);

        Assert.NotNull(projects);
        Assert.Single(projects);
        Assert.Equal("示例项目", projects[0].DisplayName);
        Assert.Equal("complete", projects[0].ScanStatus);
        Assert.Equal(3UL, projects[0].Revision);
    }

    [Fact]
    public async Task ErrorFrame_MapsStableCodeAndPartial()
    {
        var service = StartService();
        service.Handler = (method, _) =>
        {
            if (method != Op.GitKeygenCreate)
            {
                return null;
            }
            // D-IPC-4 部分失败：error.data.code + error.data.partial
            throw new RpcException(
                "GIT_KEYGEN_PROFILE_WRITE_FAILED",
                "GIT_KEYGEN_PROFILE_WRITE_FAILED: 密钥已生成但档案写入失败",
                -32000,
                JsonSerializer.SerializeToElement(new { keyType = "ssh", localKeyCreated = true, profileUpdated = false }));
        };

        await using var client = new DevToolboxRpcClient(Options(service.PipeName));
        await client.ConnectAsync();

        var ex = await Assert.ThrowsAsync<RpcException>(
            () => client.InvokeAsync(Op.GitKeygenCreate, new { profileId = "work", keyType = "ssh", confirm = true }));

        Assert.Equal("GIT_KEYGEN_PROFILE_WRITE_FAILED", ex.Code);
        Assert.NotNull(ex.Partial);
        Assert.True(ex.Partial!.Value.GetProperty("localKeyCreated").GetBoolean());
    }

    [Fact]
    public async Task OutOfOrderResponses_AreMatchedById()
    {
        var service = StartService();
        var delayGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Handler = (method, _) =>
        {
            if (method == "slow.op")
            {
                delayGate.Task.Wait(3000);
                return new { which = "slow" };
            }
            return new { which = "fast" };
        };

        await using var client = new DevToolboxRpcClient(Options(service.PipeName));
        await client.ConnectAsync();

        var slowTask = client.InvokeAsync("slow.op");
        await Task.Delay(150); // 确保 slow 先写出
        var fast = await client.InvokeAsync("fast.op");
        delayGate.TrySetResult();
        var slow = await slowTask;

        Assert.Equal("fast", fast.GetProperty("which").GetString());
        Assert.Equal("slow", slow.GetProperty("which").GetString());
    }

    [Fact]
    public async Task Subscribe_ThenNotification_DeliversTypedInstallEvent()
    {
        var service = StartService();
        await using var client = new DevToolboxRpcClient(Options(service.PipeName));
        await client.ConnectAsync();

        var received = new TaskCompletionSource<InstallEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.InstallEvent += (_, e) => received.TrySetResult(e);

        var subscriptionId = await client.SubscribeAsync("install");
        Assert.StartsWith("sub-install-", subscriptionId);

        await service.PushInstallEventAsync(1, "task-1", new
        {
            taskId = "task-1",
            planId = "plan-1",
            planDigest = "digest",
            state = "downloading",
            progress = new { phase = "downloading", receivedBytes = 10, totalBytes = 100 },
            packages = new[] { new { name = "node", fileName = "node.zip", state = "pending" } },
        });

        var args = await AwaitOrTimeout(received.Task, TimeSpan.FromSeconds(5));
        Assert.Equal("task-1", args.TaskId);
        Assert.Equal(1UL, args.Sequence);
        Assert.Equal("downloading", args.Task.State);
        Assert.Equal(10, args.Task.Progress.ReceivedBytes);
        Assert.Single(args.Task.Packages);
    }

    [Fact]
    public async Task Subscribe_ThenNotification_DeliversSshConfirmWithoutSecrets()
    {
        var service = StartService();
        await using var client = new DevToolboxRpcClient(Options(service.PipeName));
        await client.ConnectAsync();

        var received = new TaskCompletionSource<SshConfirmEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.SshConfirm += (_, e) => received.TrySetResult(e);

        var subscriptionId = await client.SubscribeAsync("sshConfirm");
        Assert.StartsWith("sub-sshConfirm-", subscriptionId);

        await service.PushSshConfirmAsync(new
        {
            id = "ex1",
            hostAlias = "build",
            op = "exec",
            command = "uname -a",
            deadline = "2026-12-15T12:00:00Z",
        });

        var args = await AwaitOrTimeout(received.Task, TimeSpan.FromSeconds(5));
        Assert.Equal("ex1", args.Notice.Id);
        Assert.Equal("build", args.Notice.HostAlias);
        Assert.Equal("exec", args.Notice.Op);
        Assert.Equal("uname -a", args.Notice.Command);
        Assert.Equal("2026-12-15T12:00:00Z", args.Notice.Deadline);
        Assert.Null(args.Notice.LocalPath);
        var names = typeof(SshConfirmParams).GetProperties().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain("Address", names);
        Assert.DoesNotContain("Password", names);
        Assert.DoesNotContain("PrivateKey", names);
        Assert.Null(typeof(SshKey).GetProperty("PrivateKey"));
        Assert.Null(typeof(SshHost).GetProperty("Password"));
    }

    [Fact]
    public async Task Disconnect_TriggersReconnect_HelloAndResubscribe()
    {
        var service = StartService();
        var options = Options(service.PipeName);
        await using var client = new DevToolboxRpcClient(options);

        var states = new List<RpcConnectionEventArgs>();
        var reconnectedGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.ConnectionStateChanged += (_, e) =>
        {
            lock (states)
            {
                states.Add(e);
            }
            if (e.State == RpcConnectionState.Connected && states.Count(s => s.State == RpcConnectionState.Connected) >= 2)
            {
                reconnectedGate.TrySetResult();
            }
        };

        await client.ConnectAsync();
        var firstSubscription = await client.SubscribeAsync("install");

        await service.DisconnectAllAsync(); // 模拟服务断开

        await AwaitOrTimeout(reconnectedGate.Task, TimeSpan.FromSeconds(15));

        Assert.True(client.IsConnected);
        var secondSubscription = await client.InvokeAsync<SubscribeResult>(Op.ChannelSubscribe, new { eventType = "install", topic = (string?)null });
        // 重连后的订阅是新 subscriptionId
        Assert.NotEqual(firstSubscription, secondSubscription.SubscriptionId);
        lock (states)
        {
            Assert.Contains(states, s => s.State == RpcConnectionState.Reconnecting);
            Assert.Equal(2, states.Count(s => s.State == RpcConnectionState.Connected));
        }
    }

    [Fact]
    public async Task VersionMismatch_BlocksConnection()
    {
        var service = StartService();
        service.Compat = "mismatch";
        service.ServiceVersion = "9.9.9";

        await using var client = new DevToolboxRpcClient(Options(service.PipeName));
        var blockingGate = new TaskCompletionSource<RpcException>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.BlockingError += (_, ex) => blockingGate.TrySetResult(ex);

        var ex = await Assert.ThrowsAsync<RpcException>(() => client.ConnectAsync());
        Assert.Equal(RpcErrorCodes.VersionMismatch, ex.Code);
        Assert.Contains("9.9.9", ex.Message);
        Assert.False(client.IsConnected);
    }

    [Fact]
    public async Task ConnectWithoutService_ThrowsServiceUnavailable()
    {
        var pipeName = TestPipes.Next(); // 无服务监听
        await using var client = new DevToolboxRpcClient(new RpcClientOptions
        {
            PipeName = pipeName,
            ConnectTimeout = TimeSpan.FromSeconds(1),
        });

        var ex = await Assert.ThrowsAsync<RpcException>(() => client.ConnectAsync(launchIfNeeded: false));
        Assert.Equal(RpcErrorCodes.ServiceUnavailable, ex.Code);
    }

    [Fact]
    public async Task CancelIsIdempotentOnMockService_Passthrough()
    {
        var service = StartService();
        service.Handler = (method, p) =>
        {
            if (method != Op.RuntimeInstallCancel)
            {
                return null;
            }
            // D-IPC-8：任务已终态时重复取消返回当前终态不报错
            return new { taskId = p.GetProperty("taskId").GetString(), state = "cancelled", progress = new { phase = "cancelled" }, packages = Array.Empty<object>() };
        };

        await using var client = new DevToolboxRpcClient(Options(service.PipeName));
        await client.ConnectAsync();

        var first = await client.InvokeAsync<InstallTask>(Op.RuntimeInstallCancel, new { taskId = "t" });
        var second = await client.InvokeAsync<InstallTask>(Op.RuntimeInstallCancel, new { taskId = "t" });
        Assert.Equal("cancelled", first.State);
        Assert.Equal("cancelled", second.State);
    }

    private static async Task<T> AwaitOrTimeout<T>(Task<T> task, TimeSpan timeout)
    {
        var winner = await Task.WhenAny(task, Task.Delay(timeout));
        if (winner != task)
        {
            throw new TimeoutException("等待事件/结果超时。");
        }
        return await task;
    }

    private static async Task AwaitOrTimeout(Task task, TimeSpan timeout)
    {
        var winner = await Task.WhenAny(task, Task.Delay(timeout));
        if (winner != task)
        {
            throw new TimeoutException("等待事件/结果超时。");
        }
        await task;
    }
}
