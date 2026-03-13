using System;
using ImprovWifi.Protocol;

namespace ImprovWifi.Protocol.Transport;

/// <summary>
/// 表示 Improv 传输宿主的通用配置。
/// Represents the common configuration for an Improv transport host.
/// </summary>
public class ImprovTransportOptions
{
    /// <summary>
    /// 获取或设置设备名称。
    /// Gets or sets the device name.
    /// </summary>
    public string DeviceName { get; set; } = "improv-device";

    /// <summary>
    /// 获取或设置是否在启动时自动授权。
    /// Gets or sets whether the device is automatically authorized on startup.
    /// </summary>
    public bool AutoAuthorize { get; set; }

    /// <summary>
    /// 获取或设置服务 UUID。
    /// Gets or sets the service UUID.
    /// </summary>
    public Guid ServiceUuid { get; set; } = ImprovProtocol.ServiceUuid;
}
