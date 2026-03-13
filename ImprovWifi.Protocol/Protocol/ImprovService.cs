using System;
using System.Text;
using ImprovWifi.Protocol.Events;

namespace ImprovWifi.Protocol;

public sealed class ImprovService
{
    private string _redirectUrl = string.Empty;
    private byte[] _rpcResultPayload = Array.Empty<byte>();

    public ImprovService()
    {
        CurrentState = ImprovState.AuthorizationRequired;
        ErrorState = ImprovError.NoError;
    }

    public event EventHandler? IdentifyRequested;
    public event EventHandler<ImprovProvisioningRequestedEventArgs>? ProvisioningRequested;
    public event EventHandler<ImprovRpcResultEventArgs>? RpcResultReady;
    public event EventHandler<ImprovCharacteristicChangedEventArgs>? CurrentStateChanged;
    public event EventHandler<ImprovCharacteristicChangedEventArgs>? ErrorStateChanged;

    public ImprovState CurrentState { get; private set; }

    public ImprovError ErrorState { get; private set; }

    public string RedirectUrl => _redirectUrl;

    public byte[] GetRpcResultPayload() => (byte[])_rpcResultPayload.Clone();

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

    public void Reset()
    {
        _redirectUrl = string.Empty;
        _rpcResultPayload = Array.Empty<byte>();
        SetCurrentState(ImprovState.AuthorizationRequired);
        SetErrorState(ImprovError.NoError);
    }

    public byte[] GetCurrentStatePayload() => new[] { (byte)CurrentState };

    public byte[] GetErrorStatePayload() => new[] { (byte)ErrorState };

    public byte[] GetCapabilitiesPayload() => new[] { ImprovProtocol.CapabilityAuthorize };

    public void ProcessRpcCommand(byte[] packet)
    {
        if (packet is null)
        {
            throw new ArgumentNullException(nameof(packet));
        }

        ProcessRpcCommand(packet.AsSpan());
    }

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

    public void FailProvisioning(ImprovError error = ImprovError.UnableToConnect)
    {
        _redirectUrl = string.Empty;
        _rpcResultPayload = Array.Empty<byte>();
        SetErrorState(error);
        SetCurrentState(ImprovState.Authorized);
    }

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
