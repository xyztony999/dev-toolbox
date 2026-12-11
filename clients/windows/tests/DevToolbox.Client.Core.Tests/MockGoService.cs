using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using DevToolbox.Client.Core.Rpc;

namespace DevToolbox.Client.Core.Tests;

/// <summary>
/// 进程内命名管道 mock 服务：按 D3 契约的最小服务端行为（hello 首帧门禁 / ping / 方法分发 /
/// channel.subscribe / event.* 通知 / 断开）回应客户端，用于客户端协议层验证。
/// </summary>
public sealed class MockGoService : IAsyncDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentDictionary<int, (FrameReader Reader, FrameWriter Writer)> _clients = new();
    private readonly ConcurrentQueue<JsonElement> _helloFrames = new();
    private int _nextClientId;
    private int _clientSeq;

    public string PipeName { get; }
    public string ServiceVersion { get; set; } = "0.2.0";
    public string Compat { get; set; } = "compatible";

    /// <summary>方法处理器：返回 result 对象（null → 返回空对象）。抛 RpcException 可模拟业务错误。</summary>
    public Func<string, JsonElement, object?>? Handler { get; set; }

    public MockGoService(string pipeName)
    {
        PipeName = pipeName;
    }

    private NamedPipeServerStream? _listening;

    public void Start()
    {
        _ = Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            var server = new NamedPipeServerStream(
                PipeName, PipeDirection.InOut, 10, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            _listening = server;
            try
            {
                await server.WaitForConnectionAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                server.Dispose();
                return;
            }
            catch (Exception)
            {
                server.Dispose();
                continue;
            }
            _listening = null;
            int id = Interlocked.Increment(ref _nextClientId);
            _ = Task.Run(() => ServeAsync(id, server));
        }
    }

    private async Task ServeAsync(int clientId, NamedPipeServerStream server)
    {
        using var reader = new FrameReader(server, 8 * 1024 * 1024);
        var writer = new FrameWriter(server, 8 * 1024 * 1024);
        _clients[clientId] = (reader, writer);
        try
        {
            bool helloSeen = false;
            while (!_cts.IsCancellationRequested)
            {
                using var doc = await reader.ReadFrameAsync(_cts.Token).ConfigureAwait(false);
                if (doc is null)
                {
                    return;
                }
                var root = doc.RootElement;
                string method = root.TryGetProperty("method", out var m) ? m.GetString() ?? string.Empty : string.Empty;
                string? id = root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                    ? idEl.GetString()
                    : null;
                var parameters = root.TryGetProperty("params", out var p) ? p.Clone() : JsonSerializer.SerializeToElement(new { });

                if (!helloSeen)
                {
                    if (method != Op.ServiceHello)
                    {
                        if (id is not null)
                        {
                            await WriteErrorAsync(writer, id, -32000, RpcErrorCodes.HelloRequired, "HELLO_REQUIRED: 连接后第一帧必须是 service.hello。").ConfigureAwait(false);
                        }
                        continue;
                    }
                    helloSeen = true;
                    _helloFrames.Enqueue(root.Clone());
                    await writer.WriteFrameAsync(
                        JsonSerializer.SerializeToElement(new
                        {
                            jsonrpc = "2.0",
                            id,
                            result = new
                            {
                                serviceVersion = ServiceVersion,
                                frameProtocol = 1,
                                compat = Compat,
                                instance = new { startedAt = DateTimeOffset.UtcNow.ToString("O"), pid = Environment.ProcessId },
                            },
                        }, RpcJson.Options), _cts.Token).ConfigureAwait(false);
                    continue;
                }

                switch (method)
                {
                    case Op.ServicePing:
                        await writer.WriteFrameAsync(
                            JsonSerializer.SerializeToElement(new { jsonrpc = "2.0", id, result = new { now = DateTimeOffset.UtcNow.ToString("O") } }, RpcJson.Options),
                            _cts.Token).ConfigureAwait(false);
                        break;
                    case Op.ChannelSubscribe:
                        string eventType = parameters.TryGetProperty("eventType", out var et) ? et.GetString() ?? "" : "";
                        await writer.WriteFrameAsync(
                            JsonSerializer.SerializeToElement(new { jsonrpc = "2.0", id, result = new { subscriptionId = $"sub-{eventType}-{Interlocked.Increment(ref _clientSeq)}" } }, RpcJson.Options),
                            _cts.Token).ConfigureAwait(false);
                        break;
                    case Op.ChannelUnsubscribe:
                        await writer.WriteFrameAsync(
                            JsonSerializer.SerializeToElement(new { jsonrpc = "2.0", id, result = new { } }, RpcJson.Options),
                            _cts.Token).ConfigureAwait(false);
                        break;
                    case "__test.disconnect":
                        return; // 直接断开，模拟服务崩溃/网络中断
                    default:
                        if (Handler is not null)
                        {
                            try
                            {
                                var result = Handler(method, parameters);
                                await writer.WriteFrameAsync(
                                    JsonSerializer.SerializeToElement(new { jsonrpc = "2.0", id, result = result ?? (object)new { } }, RpcJson.Options),
                                    _cts.Token).ConfigureAwait(false);
                            }
                            catch (RpcException ex)
                            {
                                await WriteErrorAsync(writer, id!, -32000, ex.Code, ex.DisplayText, ex.Partial).ConfigureAwait(false);
                            }
                        }
                        else
                        {
                            await WriteErrorAsync(writer, id!, -32601, "OPERATION_NOT_ALLOWED", $"OPERATION_NOT_ALLOWED: unknown method {method}").ConfigureAwait(false);
                        }
                        break;
                }
            }
        }
        catch
        {
            // 客户端断开等，按连接结束处理
        }
        finally
        {
            _clients.TryRemove(clientId, out _);
            try
            {
                writer.Dispose();
            }
            catch
            {
            }
            server.Dispose();
        }
    }

    private static async Task WriteErrorAsync(FrameWriter writer, string id, int protocolCode, string code, string message, JsonElement? partial = null)
    {
        object data = partial.HasValue ? (object)new { code, partial = partial.Value } : new { code };
        await writer.WriteFrameAsync(
            JsonSerializer.SerializeToElement(new { jsonrpc = "2.0", id, error = new { code = protocolCode, message, data } }, RpcJson.Options),
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>向所有活跃连接推送 event.install 通知。</summary>
    public async Task PushInstallEventAsync(ulong sequence, string taskId, object task)
    {
        var notification = JsonSerializer.SerializeToElement(new
        {
            jsonrpc = "2.0",
            method = Op.EventInstall,
            @params = new { sequence, taskId, task },
        }, RpcJson.Options);
        foreach (var (_, writer) in _clients.Values)
        {
            await writer.WriteFrameAsync(notification, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>断开当前所有客户端连接（模拟服务端断开，触发客户端重连）。</summary>
    public Task DisconnectAllAsync()
    {
        foreach (var (_, writer) in _clients.Values)
        {
            try
            {
                writer.Dispose(); // 关闭底层服务端流 → 客户端读循环收到 EOF
            }
            catch
            {
            }
        }
        _clients.Clear();
        return Task.CompletedTask;
    }

    public bool SawHello(out JsonElement frame)
    {
        frame = _helloFrames.IsEmpty ? default : _helloFrames.First();
        return !_helloFrames.IsEmpty;
    }

    public ValueTask DisposeAsync()
    {
        _cts.Cancel();
        foreach (var (_, writer) in _clients.Values)
        {
            try
            {
                writer.Dispose();
            }
            catch
            {
            }
        }
        _clients.Clear();
        try
        {
            _listening?.Dispose(); // 释放仍在 WaitForConnection 的监听实例
        }
        catch
        {
        }
        return ValueTask.CompletedTask;
    }
}

public static class TestPipes
{
    private static int _counter;

    /// <summary>每测试用独立管道名，避免并发互扰（多实例管道服务轮询）。</summary>
    public static string Next()
        => $"dev-toolbox-test-{Guid.NewGuid():N}-{Interlocked.Increment(ref _counter)}";
}
