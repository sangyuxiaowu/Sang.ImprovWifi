using System;
using System.Text;

namespace ImprovWifi.Protocol;

/// <summary>
/// 提供 Improv 数据包的编解码功能。
/// Provides encoding and decoding helpers for Improv packets.
/// </summary>
public static class ImprovPacketCodec
{
    /// <summary>
    /// 构建发送 Wi-Fi 配置的 RPC 命令数据包。
    /// Builds an RPC command packet that sends Wi-Fi credentials.
    /// </summary>
    /// <param name="ssid">
    /// Wi-Fi 的 SSID。
    /// The Wi-Fi SSID.
    /// </param>
    /// <param name="password">
    /// Wi-Fi 的密码。
    /// The Wi-Fi password.
    /// </param>
    /// <returns>
    /// 编码后的 RPC 命令数据包。
    /// The encoded RPC command packet.
    /// </returns>
    public static byte[] BuildWifiSettingsCommand(string ssid, string password)
    {
        if (ssid is null)
        {
            throw new ArgumentNullException(nameof(ssid));
        }

        if (password is null)
        {
            throw new ArgumentNullException(nameof(password));
        }

        var ssidBytes = Encoding.UTF8.GetBytes(ssid);
        var passwordBytes = Encoding.UTF8.GetBytes(password);
        if (ssidBytes.Length > byte.MaxValue)
        {
            throw new ArgumentException("The SSID is too long for the Improv payload.", nameof(ssid));
        }

        if (passwordBytes.Length > byte.MaxValue)
        {
            throw new ArgumentException("The password is too long for the Improv payload.", nameof(password));
        }

        var dataLength = 2 + ssidBytes.Length + passwordBytes.Length;
        var packet = new byte[dataLength + 3];
        packet[0] = 0x01;
        packet[1] = (byte)dataLength;
        packet[2] = (byte)ssidBytes.Length;
        Array.Copy(ssidBytes, 0, packet, 3, ssidBytes.Length);

        var passwordOffset = 3 + ssidBytes.Length;
        packet[passwordOffset] = (byte)passwordBytes.Length;
        Array.Copy(passwordBytes, 0, packet, passwordOffset + 1, passwordBytes.Length);
        packet[^1] = ComputeChecksum(packet.AsSpan(1, packet.Length - 2));
        return packet;
    }

    /// <summary>
    /// 尝试从 RPC 结果负载中解析跳转 URL。
    /// Tries to parse the redirect URL from an RPC result payload.
    /// </summary>
    /// <param name="payload">
    /// RPC 结果负载。
    /// The RPC result payload.
    /// </param>
    /// <param name="url">
    /// 解析出的跳转 URL。
    /// The parsed redirect URL.
    /// </param>
    /// <returns>
    /// 如果解析成功则返回 <see langword="true"/>。
    /// Returns <see langword="true"/> when parsing succeeds.
    /// </returns>
    public static bool TryDecodeRpcResult(ReadOnlySpan<byte> payload, out string url)
    {
        url = string.Empty;
        if (payload.Length < 4)
        {
            return false;
        }

        if (payload[0] != 0x00)
        {
            return false;
        }

        var dataLength = payload[1];
        if (payload.Length != dataLength + 3)
        {
            return false;
        }

        if (payload[^1] != ComputeChecksum(payload.Slice(1, payload.Length - 2)))
        {
            return false;
        }

        var urlLength = payload[2];
        if (urlLength + 1 != dataLength)
        {
            return false;
        }

        url = Encoding.UTF8.GetString(payload.Slice(3, urlLength));
        return true;
    }

    private static byte ComputeChecksum(ReadOnlySpan<byte> data)
    {
        byte checksum = 0;
        for (var i = 0; i < data.Length; i++)
        {
            unchecked
            {
                checksum += data[i];
            }
        }

        return checksum;
    }
}
