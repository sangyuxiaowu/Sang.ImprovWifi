using System;
using System.Text;
using ImprovWifi.Protocol.Events;

namespace ImprovWifi.Protocol;

/// <summary>
/// 表示 Improv 协议的核心服务实现。
/// Represents the core service implementation for the Improv protocol.
/// </summary>
public sealed class ImprovService
{
    private string _redirectUrl = string.Empty;
    private byte[] _rpcResultPayload = Array.Empty<byte>();

    /// <summary>
    /// 初始化 <see cref="ImprovService"/> 的新实例。
    /// Initializes a new instance of the <see cref="ImprovService"/> class.
    /// </summary>
    public ImprovService()
    {
        CurrentState = ImprovState.AuthorizationRequired;
        ErrorState = ImprovError.NoError;
    }

    /// <summary>
    /// 在收到设备识别请求时触发。
    /// Occurs when an identify request is received.
    /// </summary>
    public event EventHandler? IdentifyRequested;

    /// <summary>
    /// 在收到 Wi-Fi 配网请求时触发。
    /// Occurs when Wi-Fi provisioning data is received.
    /// </summary>
    public event EventHandler<ImprovProvisioningRequestedEventArgs>? ProvisioningRequested;

    /// <summary>
    /// 在 RPC 结果准备好时触发。
    /// Occurs when the RPC result payload is ready.
    /// </summary>
    public event EventHandler<ImprovRpcResultEventArgs>? RpcResultReady;

    /// <summary>
    /// 在当前状态发生变化时触发。
    /// Occurs when the current state changes.
    /// </summary>
    public event EventHandler<ImprovCharacteristicChangedEventArgs>? CurrentStateChanged;

    /// <summary>
    /// 在错误状态发生变化时触发。
    /// Occurs when the error state changes.
    /// </summary>
    public event EventHandler<ImprovCharacteristicChangedEventArgs>? ErrorStateChanged;

    /// <summary>
    /// 获取当前配网状态。
    /// Gets the current provisioning state.
    /// </summary>
    public ImprovState CurrentState { get; private set; }

    /// <summary>
    /// 获取当前错误状态。
    /// Gets the current error state.
    /// </summary>
    public ImprovError ErrorState { get; private set; }

    /// <summary>
    /// 获取当前保存的跳转 URL。
    /// Gets the currently stored redirect URL.
    /// </summary>
    public string RedirectUrl => _redirectUrl;

    /// <summary>
    /// 获取 RPC 结果负载的副本。
    /// Gets a copy of the RPC result payload.
    /// </summary>
    /// <returns>
    /// RPC 结果负载副本。
    /// A copy of the RPC result payload.
    /// </returns>
    public byte[] GetRpcResultPayload() => (byte[])_rpcResultPayload.Clone();

    /// <summary>
    /// 设置授权状态。
    /// Sets the authorization state.
    /// </summary>
    /// <param name="authorized">
    /// 是否已授权。
    /// Indicates whether the device is authorized.
    /// </param>
    public void Authorize(bool authorized)
    {
        if (authorized)
        {
            if (CurrentState == ImprovState.AuthorizationRequired)
            {
                SetCurrentState(ImprovState.Authorized);
            }

            return;
        }

        if (CurrentState == ImprovState.Authorized)
        {
            SetCurrentState(ImprovState.AuthorizationRequired);
        }
    }

    /// <summary>
    /// 重置协议服务状态。
    /// Resets the protocol service state.
    /// </summary>
    public void Reset()
    {
        _redirectUrl = string.Empty;
        _rpcResultPayload = Array.Empty<byte>();
        SetCurrentState(ImprovState.AuthorizationRequired);
        SetErrorState(ImprovError.NoError);
    }

    /// <summary>
    /// 获取当前状态特征负载。
    /// Gets the payload for the current state characteristic.
    /// </summary>
    /// <returns>
    /// 当前状态特征负载。
    /// The payload for the current state characteristic.
    /// </returns>
    public byte[] GetCurrentStatePayload() => new[] { (byte)CurrentState };

    /// <summary>
    /// 获取错误状态特征负载。
    /// Gets the payload for the error state characteristic.
    /// </summary>
    /// <returns>
    /// 错误状态特征负载。
    /// The payload for the error state characteristic.
    /// </returns>
    public byte[] GetErrorStatePayload() => new[] { (byte)ErrorState };

    /// <summary>
    /// 获取能力值特征负载。
    /// Gets the payload for the capabilities characteristic.
    /// </summary>
    /// <returns>
    /// 能力值特征负载。
    /// The payload for the capabilities characteristic.
    /// </returns>
    public byte[] GetCapabilitiesPayload() => new[] { ImprovProtocol.CapabilityAuthorize };

    /// <summary>
    /// 处理 RPC 命令数据包。
    /// Processes an RPC command packet.
    /// </summary>
    /// <param name="packet">
    /// RPC 命令数据包。
    /// The RPC command packet.
    /// </param>
    public void ProcessRpcCommand(byte[] packet)
    {
        if (packet is null)
        {
            throw new ArgumentNullException(nameof(packet));
        }

        ProcessRpcCommand(packet.AsSpan());
    }

    /// <summary>
    /// 处理 RPC 命令数据包。
    /// Processes an RPC command packet.
    /// </summary>
    /// <param name="packet">
    /// RPC 命令数据包。
    /// The RPC command packet.
    /// </param>
    public void ProcessRpcCommand(ReadOnlySpan<byte> packet)
    {
        if (!TryValidatePacket(packet, out var command, out var payload))
        {
            SetErrorState(ImprovError.InvalidRpcPacket);
            return;
        }

        switch (command)
        {
            case ImprovProtocol.SendWifiSettingsCommand:
                HandleWifiSettings(payload);
                break;

            case ImprovProtocol.IdentifyCommand:
                SetErrorState(ImprovError.NoError);
                IdentifyRequested?.Invoke(this, EventArgs.Empty);
                break;

            default:
                SetErrorState(ImprovError.UnknownRpcPacket);
                break;
        }
    }

    /// <summary>
    /// 完成配网并生成 RPC 结果负载。
    /// Completes provisioning and builds the RPC result payload.
    /// </summary>
    /// <param name="url">
    /// 配网成功后返回的 URL。
    /// The URL returned after provisioning succeeds.
    /// </param>
    /// <returns>
    /// RPC 结果负载。
    /// The RPC result payload.
    /// </returns>
    public byte[] CompleteProvisioning(string url)
    {
        if (url is null)
        {
            throw new ArgumentNullException(nameof(url));
        }

        _redirectUrl = url;
        _rpcResultPayload = BuildRpcResultPayload(url);
        SetErrorState(ImprovError.NoError);
        SetCurrentState(ImprovState.Provisioned);

        var payload = GetRpcResultPayload();
        RpcResultReady?.Invoke(this, new ImprovRpcResultEventArgs(url, payload));
        return payload;
    }

    /// <summary>
    /// 标记配网失败。
    /// Marks provisioning as failed.
    /// </summary>
    /// <param name="error">
    /// 失败时的错误状态。
    /// The error state to apply when provisioning fails.
    /// </param>
    public void FailProvisioning(ImprovError error = ImprovError.UnableToConnect)
    {
        _redirectUrl = string.Empty;
        _rpcResultPayload = Array.Empty<byte>();
        SetErrorState(error);
        SetCurrentState(ImprovState.Authorized);
    }

    /// <summary>
    /// 构建 RPC 结果负载。
    /// Builds the RPC result payload.
    /// </summary>
    /// <param name="url">
    /// 配网成功后返回的 URL。
    /// The URL returned after provisioning succeeds.
    /// </param>
    /// <returns>
    /// 编码后的 RPC 结果负载。
    /// The encoded RPC result payload.
    /// </returns>
    public static byte[] BuildRpcResultPayload(string url)
    {
        if (url is null)
        {
            throw new ArgumentNullException(nameof(url));
        }

        var urlBytes = Encoding.UTF8.GetBytes(url);
        if (urlBytes.Length > byte.MaxValue - 1)
        {
            throw new ArgumentException("The redirect URL is too long for the Improv payload.", nameof(url));
        }

        var payload = new byte[urlBytes.Length + 4];
        payload[0] = ImprovProtocol.RpcResultCommand;
        payload[1] = (byte)(urlBytes.Length + 1);
        payload[2] = (byte)urlBytes.Length;
        Array.Copy(urlBytes, 0, payload, 3, urlBytes.Length);
        payload[^1] = ComputeChecksum(payload.AsSpan(1, payload.Length - 2));
        return payload;
    }

    private static bool TryValidatePacket(ReadOnlySpan<byte> packet, out byte command, out ReadOnlySpan<byte> payload)
    {
        command = 0;
        payload = default;

        if (packet.Length < 2)
        {
            return false;
        }

        command = packet[0];
        var dataLength = packet[1];

        if (packet.Length == dataLength + 2)
        {
            payload = packet.Slice(2, dataLength);
            return true;
        }

        if (packet.Length != dataLength + 3)
        {
            return false;
        }

        var checksumFromLength = ComputeChecksum(packet.Slice(1, packet.Length - 2));
        var checksumFromCommand = ComputeChecksum(packet.Slice(0, packet.Length - 1));
        if (packet[^1] != checksumFromLength && packet[^1] != checksumFromCommand)
        {
            return false;
        }

        payload = packet.Slice(2, dataLength);
        return true;
    }

    private void HandleWifiSettings(ReadOnlySpan<byte> payload)
    {
        if (CurrentState != ImprovState.Authorized)
        {
            SetErrorState(ImprovError.NotAuthorised);
            return;
        }

        var index = 0;
        if (!TryReadLengthPrefixedString(payload, ref index, out var ssid, out var nextIndex) ||
            !TryReadLengthPrefixedString(payload, ref nextIndex, out var password, out nextIndex) ||
            nextIndex != payload.Length)
        {
            SetErrorState(ImprovError.InvalidRpcPacket);
            return;
        }

        SetErrorState(ImprovError.NoError);
        SetCurrentState(ImprovState.Provisioning);
        ProvisioningRequested?.Invoke(this, new ImprovProvisioningRequestedEventArgs(ssid, password));
    }

    private void SetCurrentState(ImprovState state)
    {
        if (CurrentState == state)
        {
            return;
        }

        CurrentState = state;
        CurrentStateChanged?.Invoke(this, new ImprovCharacteristicChangedEventArgs(GetCurrentStatePayload()));
    }

    private void SetErrorState(ImprovError error)
    {
        if (ErrorState == error)
        {
            return;
        }

        ErrorState = error;
        ErrorStateChanged?.Invoke(this, new ImprovCharacteristicChangedEventArgs(GetErrorStatePayload()));
    }

    private static bool TryReadLengthPrefixedString(ReadOnlySpan<byte> payload, ref int index, out string value, out int nextIndex)
    {
        value = string.Empty;
        nextIndex = index;

        if (index >= payload.Length)
        {
            return false;
        }

        var length = payload[index];
        nextIndex = index + 1;
        if (nextIndex + length > payload.Length)
        {
            return false;
        }

        value = Encoding.UTF8.GetString(payload.Slice(nextIndex, length));
        nextIndex += length;
        index = nextIndex;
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
