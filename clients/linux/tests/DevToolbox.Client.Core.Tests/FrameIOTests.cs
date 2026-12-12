using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using DevToolbox.Client.Core.Rpc;
using Xunit;

namespace DevToolbox.Client.Core.Tests;

/// <summary>
/// NDJSON 帧协议测试（D-IPC-1）。FrameReader/FrameWriter 面向任意 Stream：
/// 本组用 InMemoryDuplex 验证帧协议语义（往返/顺序/超限/EOF/空行）；
/// 真实命名管道端到端行为由 RpcClientLoopbackTests 覆盖。
/// </summary>
public sealed class FrameIOTests
{
    /// <summary>异步单工内存管道（字节队列 + SemaphoreSlim 门控 + 完成旗标）。</summary>
    private sealed class MemoryHalfPipe : Stream
    {
        private readonly object _gate = new();
        private readonly List<byte> _buffer = new();
        private readonly SemaphoreSlim _signal = new(0, int.MaxValue);
        private bool _completed;

        public void Complete()
        {
            lock (_gate)
            {
                _completed = true;
            }
            _signal.Release();
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            while (true)
            {
                int available;
                bool done;
                lock (_gate)
                {
                    available = _buffer.Count;
                    done = _completed;
                }
                if (available > 0)
                {
                    lock (_gate)
                    {
                        available = _buffer.Count;
                    }
                    if (available > 0)
                    {
                        int n;
                        lock (_gate)
                        {
                            n = Math.Min(buffer.Length, _buffer.Count);
                            for (int i = 0; i < n; i++)
                            {
                                buffer.Span[i] = _buffer[i];
                            }
                            _buffer.RemoveRange(0, n);
                        }
                        return n;
                    }
                }
                if (done)
                {
                    return 0; // EOF
                }
                await _signal.WaitAsync(ct).ConfigureAwait(false);
            }
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            lock (_gate)
            {
                _buffer.AddRange(buffer.ToArray());
            }
            _signal.Release();
            return ValueTask.CompletedTask;
        }

        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>全双工内存流对：Dispose 一端 → 对端读到 EOF。</summary>
    private sealed class InMemoryDuplex
    {
        public readonly MemoryHalfPipe LeftRead = new();   // 右端写 → 左端读
        public readonly MemoryHalfPipe LeftWrite = new();  // 左端写 → 右端读

        public Stream EndLeft { get; }
        public Stream EndRight { get; }

        public InMemoryDuplex()
        {
            EndLeft = new DuplexEnd(LeftWrite, LeftRead);
            EndRight = new DuplexEnd(LeftRead, LeftWrite);
        }

        private sealed class DuplexEnd(MemoryHalfPipe writeHalf, MemoryHalfPipe readHalf) : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => readHalf.ReadAsync(buffer, ct);
            public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) => writeHalf.WriteAsync(buffer, ct);
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => readHalf.Read(buffer, offset, count);
            public override void Write(byte[] buffer, int offset, int count) => writeHalf.Write(buffer, offset, count);
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    writeHalf.Complete(); // 本端不再写 → 对端读 EOF
                    readHalf.Complete();
                }
                base.Dispose(disposing);
            }
        }
    }

    [Fact]
    public async Task WriteThenRead_RoundTripsJsonLine()
    {
        var duplex = new InMemoryDuplex();
        using var writer = new FrameWriter(duplex.EndLeft, 1024 * 1024);
        using var reader = new FrameReader(duplex.EndRight, 1024 * 1024);

        var message = JsonSerializer.SerializeToElement(new { jsonrpc = "2.0", id = "abc", method = "x.y", @params = new { a = 1 } }, RpcJson.Options);
        await writer.WriteFrameAsync(message, CancellationToken.None);

        using var doc = await reader.ReadFrameAsync(CancellationToken.None);
        Assert.NotNull(doc);
        Assert.Equal("abc", doc!.RootElement.GetProperty("id").GetString());
        Assert.Equal(1, doc.RootElement.GetProperty("params").GetProperty("a").GetInt32());
    }

    [Fact]
    public async Task MultipleFrames_AreReadSequentially()
    {
        var duplex = new InMemoryDuplex();
        using var writer = new FrameWriter(duplex.EndLeft, 1024 * 1024);
        using var reader = new FrameReader(duplex.EndRight, 1024 * 1024);

        await writer.WriteFrameAsync(JsonSerializer.SerializeToElement(new { n = 1 }), CancellationToken.None);
        await writer.WriteFrameAsync(JsonSerializer.SerializeToElement(new { n = 2 }), CancellationToken.None);

        using var first = await reader.ReadFrameAsync(CancellationToken.None);
        using var second = await reader.ReadFrameAsync(CancellationToken.None);
        Assert.Equal(1, first!.RootElement.GetProperty("n").GetInt32());
        Assert.Equal(2, second!.RootElement.GetProperty("n").GetInt32());
    }

    [Fact]
    public async Task OversizedOutgoingFrame_ThrowsFrameTooLarge()
    {
        var duplex = new InMemoryDuplex();
        using var writer = new FrameWriter(duplex.EndLeft, 1024); // 上限 1KB
        var big = JsonSerializer.SerializeToElement(new { blob = new string('x', 4096) });
        await Assert.ThrowsAsync<RpcException>(
            () => writer.WriteFrameAsync(big, CancellationToken.None));
    }

    [Fact]
    public async Task Eof_ReturnsNull()
    {
        var duplex = new InMemoryDuplex();
        duplex.EndLeft.Dispose(); // 对端关闭 → EOF
        using var reader = new FrameReader(duplex.EndRight, 1024 * 1024);
        using var doc = await reader.ReadFrameAsync(CancellationToken.None);
        Assert.Null(doc);
    }

    [Fact]
    public async Task BlankLines_AreSkipped()
    {
        var duplex = new InMemoryDuplex();
        var raw = Encoding.UTF8.GetBytes("\r\n\n{\"n\":7}\n");
        await duplex.EndLeft.WriteAsync(raw, CancellationToken.None);
        duplex.EndLeft.Dispose();

        using var reader = new FrameReader(duplex.EndRight, 1024 * 1024);
        using var doc = await reader.ReadFrameAsync(CancellationToken.None);
        Assert.NotNull(doc);
        Assert.Equal(7, doc!.RootElement.GetProperty("n").GetInt32());
    }
}
