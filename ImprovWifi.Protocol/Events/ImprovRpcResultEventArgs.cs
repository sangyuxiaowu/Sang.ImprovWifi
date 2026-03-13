using System;

namespace ImprovWifi.Protocol.Events;

/// <summary>
/// 表示 RPC 结果准备完成时的事件参数。
/// Represents event data for a completed RPC result.
/// </summary>
public sealed class ImprovRpcResultEventArgs : EventArgs
{
    /// <summary>
    /// 初始化 <see cref="ImprovRpcResultEventArgs"/> 的新实例。
    /// Initializes a new instance of the <see cref="ImprovRpcResultEventArgs"/> class.
    /// </summary>
    /// <param name="url">
    /// 返回的跳转 URL。
    /// The returned redirect URL.
    /// </param>
    /// <param name="payload">
    /// RPC 结果负载。
    /// The RPC result payload.
    /// </param>
    public ImprovRpcResultEventArgs(string url, byte[] payload)
    {
        Url = url;
        Payload = payload ?? throw new ArgumentNullException(nameof(payload));
    }

    /// <summary>
    /// 获取返回的跳转 URL。
    /// Gets the returned redirect URL.
    /// </summary>
    public string Url { get; }

    /// <summary>
    /// 获取 RPC 结果负载。
    /// Gets the RPC result payload.
    /// </summary>
    public byte[] Payload { get; }
}
