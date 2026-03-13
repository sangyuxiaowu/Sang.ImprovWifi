using ImprovWifi.Protocol.Transport;

namespace ImprovWifi.Transport.Linux;

public sealed class LinuxImprovServerOptions : ImprovTransportOptions
{
    public string AdapterName { get; set; } = "hci0";

    public bool IsDiscoverable { get; set; } = true;

    public bool IsPairable { get; set; } = true;

    public bool IncludeTxPower { get; set; } = true;
}
