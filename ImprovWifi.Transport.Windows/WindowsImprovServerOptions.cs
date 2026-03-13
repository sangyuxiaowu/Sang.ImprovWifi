using ImprovWifi.Protocol.Transport;

namespace ImprovWifi.Transport.Windows;

/// <summary>
/// Windows 平台 Improv 宿主的配置。
/// Represents the configuration for the Windows Improv host.
/// </summary>
public sealed class WindowsImprovServerOptions : ImprovTransportOptions
{
    /// <summary>
    /// 获取或设置蓝牙适配器名称。
    /// Gets or sets the Bluetooth adapter name.
    /// </summary>
    public string AdapterName { get; set; } = "default";

    /// <summary>
    /// 获取或设置是否允许设备被发现。
    /// Gets or sets whether the device is discoverable.
    /// </summary>
    public bool IsDiscoverable { get; set; } = true;

    /// <summary>
    /// 获取或设置是否允许设备被连接。
    /// Gets or sets whether the device is connectable.
    /// </summary>
    public bool IsConnectable { get; set; } = true;
}
