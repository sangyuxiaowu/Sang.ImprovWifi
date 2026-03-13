using System;

namespace ImprovWifi.Protocol.Events;

/// <summary>
/// 表示收到 Wi-Fi 配网请求时的事件参数。
/// Represents event data for a Wi-Fi provisioning request.
/// </summary>
public sealed class ImprovProvisioningRequestedEventArgs : EventArgs
{
    /// <summary>
    /// 初始化 <see cref="ImprovProvisioningRequestedEventArgs"/> 的新实例。
    /// Initializes a new instance of the <see cref="ImprovProvisioningRequestedEventArgs"/> class.
    /// </summary>
    /// <param name="ssid">
    /// Wi-Fi 的 SSID。
    /// The Wi-Fi SSID.
    /// </param>
    /// <param name="password">
    /// Wi-Fi 的密码。
    /// The Wi-Fi password.
    /// </param>
    public ImprovProvisioningRequestedEventArgs(string ssid, string password)
    {
        Ssid = ssid;
        Password = password;
    }

    /// <summary>
    /// 获取 Wi-Fi 的 SSID。
    /// Gets the Wi-Fi SSID.
    /// </summary>
    public string Ssid { get; }

    /// <summary>
    /// 获取 Wi-Fi 的密码。
    /// Gets the Wi-Fi password.
    /// </summary>
    public string Password { get; }
}
