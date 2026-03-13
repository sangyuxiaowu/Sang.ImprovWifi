using ImprovWifi.Protocol.Transport;

namespace ImprovWifi.Transport.Windows;

public sealed class WindowsImprovServerOptions : ImprovTransportOptions
{
    public string AdapterName { get; set; } = "default";

    public bool IsDiscoverable { get; set; } = true;

    public bool IsConnectable { get; set; } = true;
}
