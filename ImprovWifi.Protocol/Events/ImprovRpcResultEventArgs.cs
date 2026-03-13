using System;

namespace ImprovWifi.Protocol.Events;

public sealed class ImprovRpcResultEventArgs : EventArgs
{
    public ImprovRpcResultEventArgs(string url, byte[] payload)
    {
        Url = url;
        Payload = payload ?? throw new ArgumentNullException(nameof(payload));
    }

    public string Url { get; }

    public byte[] Payload { get; }
}
