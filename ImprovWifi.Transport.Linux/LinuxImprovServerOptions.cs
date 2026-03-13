using ImprovWifi.Protocol.Transport;

namespace ImprovWifi.Transport.Linux;

/// <summary>
/// Linux 平台 Improv 宿主的配置。
/// Represents the configuration for the Linux Improv host.
/// </summary>
public sealed class LinuxImprovServerOptions : ImprovTransportOptions
{
    /// <summary>
    /// 获取或设置蓝牙适配器名称。
    /// Gets or sets the Bluetooth adapter name.
    /// </summary>
    public string AdapterName { get; set; } = "hci0";

    /// <summary>
    /// 获取或设置是否允许设备被发现。
    /// Gets or sets whether the device is discoverable.
    /// </summary>
    public bool IsDiscoverable { get; set; } = true;

    /// <summary>
    /// 获取或设置是否允许设备配对。
    /// Gets or sets whether the device is pairable.
    /// </summary>
    public bool IsPairable { get; set; } = true;

    /// <summary>
    /// 获取或设置是否在广播中包含发射功率。
    /// Gets or sets whether the advertisement includes transmit power.
    /// </summary>
    public bool IncludeTxPower { get; set; } = true;
}
