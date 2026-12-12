using System.Text.Json;

namespace DevToolbox.Client.Core.Rpc;

/// <summary>
/// 业务失败（JSON-RPC error 帧）：稳定码 = error.data.code（D-IPC-4，沿承服务端首 token 机制），
/// message 直显（服务端已是用户视角），partial 承载部分失败的部分结果。
/// </summary>
public sealed class RpcException : Exception
{
    /// <summary>稳定业务码（error.data.code；通道级错误时亦可能为空）。</summary>
    public string Code { get; }

    /// <summary>JSON-RPC 数值码（业务错误 -32000；解析/参数类 -32700~-32603）。</summary>
    public int ProtocolCode { get; }

    /// <summary>部分失败的部分结果（error.data.partial，未提供时为 null）。</summary>
    public JsonElement? Partial { get; }

    public RpcException(string code, string message, int protocolCode = -32000, JsonElement? partial = null)
        : base(message)
    {
        Code = code;
        ProtocolCode = protocolCode;
        Partial = partial;
    }

    /// <summary>消息首 token 即稳定码的兼容形态（沿承旧桥接 failed() 展示语义）。</summary>
    public string DisplayText => string.IsNullOrWhiteSpace(Code) ? Message : $"{Code}: {Message}";
}
