using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevToolbox.Client.Core.Rpc;

/// <summary>
/// NDJSON 帧读写（D-IPC-1：UTF-8，每行一条 JSON-RPC 2.0 消息；单帧上限 8MB）。
/// </summary>
public sealed class FrameReader : IDisposable
{
    private readonly Stream _stream;
    private readonly long _maxFrameBytes;
    private readonly byte[] _buffer = new byte[64 * 1024];
    private readonly List<byte> _line = new(4 * 1024);

    public FrameReader(Stream stream, long maxFrameBytes)
    {
        _stream = stream;
        _maxFrameBytes = maxFrameBytes;
    }

    /// <summary>读取下一帧（一行 JSON）。流结束返回 null；空行跳过。</summary>
    public async Task<JsonDocument?> ReadFrameAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            _line.Clear();
            bool sawNewline = false;
            while (!sawNewline)
            {
                int read = await _stream.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return _line.Count > 0 ? DecodeLine() : null;
                }
                for (int i = 0; i < read; i++)
                {
                    byte b = _buffer[i];
                    if (b == (byte)'\n')
                    {
                        sawNewline = true;
                        break;
                    }
                    if (b != (byte)'\r')
                    {
                        _line.Add(b);
                        if (_line.Count > _maxFrameBytes)
                        {
                            throw new RpcException(RpcErrorCodes.FrameTooLarge, "帧超过 8MB 上限，连接关闭。");
                        }
                    }
                }
            }

            var doc = DecodeLine();
            if (doc != null)
            {
                return doc;
            }
            // 空行：继续读下一帧
        }
    }

    private JsonDocument? DecodeLine()
    {
        if (_line.Count == 0)
        {
            return null; // 空行跳过（由调用方循环处理）
        }
        var text = Encoding.UTF8.GetString(_line.ToArray());
        return JsonDocument.Parse(text);
    }

    public void Dispose() => _stream.Dispose();
}

/// <summary>NDJSON 帧写出（写入加锁，保证单帧原子性）。</summary>
public sealed class FrameWriter : IDisposable
{
    private readonly Stream _stream;
    private readonly long _maxFrameBytes;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public FrameWriter(Stream stream, long maxFrameBytes)
    {
        _stream = stream;
        _maxFrameBytes = maxFrameBytes;
    }

    public async Task WriteFrameAsync(JsonElement message, CancellationToken cancellationToken)
    {
        string line = JsonSerializer.Serialize(message, RpcJson.Options);
        if (Encoding.UTF8.GetByteCount(line) + 1 > _maxFrameBytes)
        {
            throw new RpcException(RpcErrorCodes.FrameTooLarge, "请求帧超过 8MB 上限。");
        }
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
            await _stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose()
    {
        _lock.Dispose();
        _stream.Dispose();
    }
}

/// <summary>共享 JSON 序列化出口（camelCase，与 Go 服务字段对齐）。</summary>
public static class RpcJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static T? Deserialize<T>(JsonElement element) where T : class
        => element.ValueKind == JsonValueKind.Null
            ? null
            : element.Deserialize<T>(Options);

    public static JsonElement ToElement<T>(T? value)
        => value is null
            ? JsonSerializer.SerializeToElement(null as object, Options)
            : JsonSerializer.SerializeToElement(value, Options);
}
