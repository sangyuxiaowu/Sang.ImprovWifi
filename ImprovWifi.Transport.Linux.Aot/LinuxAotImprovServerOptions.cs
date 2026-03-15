using ImprovWifi.Protocol.Transport;

namespace ImprovWifi.Transport.Linux.Aot;

/// <summary>
/// Represents the configuration for the Linux NativeAOT Improv host.
/// </summary>
public sealed class LinuxAotImprovServerOptions : ImprovTransportOptions
{
    /// <summary>
    /// Gets or sets the Bluetooth adapter name.
    /// </summary>
    public string AdapterName { get; set; } = "hci0";

    /// <summary>
    /// Gets or sets whether the device is discoverable.
    /// </summary>
    public bool IsDiscoverable { get; set; } = true;

    /// <summary>
    /// Gets or sets whether the device is pairable.
    /// </summary>
    public bool IsPairable { get; set; } = true;

    /// <summary>
    /// Gets or sets whether TX power should be included in the advertisement payload.
    /// </summary>
    public bool IncludeTxPower { get; set; } = true;
}
