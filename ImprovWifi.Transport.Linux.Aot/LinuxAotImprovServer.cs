using System.Runtime.InteropServices;
using System.Text;
using ImprovWifi.Protocol;
using ImprovWifi.Protocol.Transport;
using ImprovWifi.Transport.Linux.Aot.Native;

namespace ImprovWifi.Transport.Linux.Aot;

/// <summary>
/// NativeAOT-oriented Linux transport host that bridges .NET and a Rust native backend.
/// </summary>
public sealed class LinuxAotImprovServer : ImprovTransportServer, IDisposable
{
    private readonly object _sync = new();
    private readonly IntPtr _nativeHandle;
    private GCHandle _selfHandle;
    private bool _disposed;

    private static readonly NativeIdentifyRequestedCallback IdentifyRequestedCallback = OnIdentifyRequestedNative;
    private static readonly NativeProvisioningRequestedCallback ProvisioningRequestedCallback = OnProvisioningRequestedNative;
    private static readonly NativeStateChangedCallback StateChangedCallback = OnStateChangedNative;
    private static readonly NativeErrorChangedCallback ErrorChangedCallback = OnErrorChangedNative;
    private static readonly NativeRpcResultReadyCallback RpcResultReadyCallback = OnRpcResultReadyNative;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void NativeIdentifyRequestedCallback(IntPtr userData);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void NativeProvisioningRequestedCallback(
        IntPtr userData,
        IntPtr ssid,
        nuint ssidLength,
        IntPtr password,
        nuint passwordLength);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void NativeStateChangedCallback(IntPtr userData, byte state);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void NativeErrorChangedCallback(IntPtr userData, byte errorCode);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void NativeRpcResultReadyCallback(IntPtr userData, IntPtr payload, nuint payloadLength);

    /// <summary>
    /// Initializes a new instance of the <see cref="LinuxAotImprovServer"/> class.
    /// </summary>
    public LinuxAotImprovServer(LinuxAotImprovServerOptions options)
        : base(options)
    {
        AotOptions = options ?? throw new ArgumentNullException(nameof(options));

        _nativeHandle = LinuxAotNativeMethods.Create();
        if (_nativeHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException("Unable to create native Linux Improv server handle.");
        }

        var adapterNameBytes = Encoding.UTF8.GetBytes(AotOptions.AdapterName);
        var deviceNameBytes = Encoding.UTF8.GetBytes(AotOptions.DeviceName);
        ThrowIfNativeFailed(
            LinuxAotNativeMethods.SetConfig(
                _nativeHandle,
                adapterNameBytes,
                (nuint)adapterNameBytes.Length,
                deviceNameBytes,
                (nuint)deviceNameBytes.Length,
                AotOptions.IsDiscoverable,
                AotOptions.IncludeTxPower),
            "Unable to configure native Linux Improv server.");

        _selfHandle = GCHandle.Alloc(this, GCHandleType.Normal);
        var callbackTable = new LinuxAotNativeMethods.CallbackTable
        {
            OnIdentifyRequested = Marshal.GetFunctionPointerForDelegate(IdentifyRequestedCallback),
            OnProvisioningRequested = Marshal.GetFunctionPointerForDelegate(ProvisioningRequestedCallback),
            OnStateChanged = Marshal.GetFunctionPointerForDelegate(StateChangedCallback),
            OnErrorChanged = Marshal.GetFunctionPointerForDelegate(ErrorChangedCallback),
            OnRpcResultReady = Marshal.GetFunctionPointerForDelegate(RpcResultReadyCallback)
        };

        ThrowIfNativeFailed(
            LinuxAotNativeMethods.SetCallbacks(_nativeHandle, in callbackTable, GCHandle.ToIntPtr(_selfHandle)),
            "Unable to register native callback table.");
    }

    /// <summary>
    /// Gets the Linux NativeAOT transport options.
    /// </summary>
    public LinuxAotImprovServerOptions AotOptions { get; }

    /// <inheritdoc />
    public override void Start()
    {
        ThrowIfDisposed();

        lock (_sync)
        {
            if (IsStarted)
            {
                return;
            }

            ThrowIfNativeFailed(LinuxAotNativeMethods.Start(_nativeHandle), "Unable to start native Linux Improv server.");
            base.Start();

            if (Options.AutoAuthorize)
            {
                ThrowIfNativeFailed(LinuxAotNativeMethods.SetAuthorized(_nativeHandle, true), "Unable to synchronize authorization state to native backend.");
            }
        }
    }

    /// <inheritdoc />
    public override void Stop()
    {
        ThrowIfDisposed();

        lock (_sync)
        {
            if (!IsStarted)
            {
                return;
            }

            ThrowIfNativeFailed(LinuxAotNativeMethods.Stop(_nativeHandle), "Unable to stop native Linux Improv server.");
            base.Stop();
        }
    }

    /// <summary>
    /// Synchronizes authorization state to both protocol and native backend.
    /// </summary>
    public new void Authorize(bool authorized)
    {
        ThrowIfDisposed();
        base.Authorize(authorized);
        ThrowIfNativeFailed(LinuxAotNativeMethods.SetAuthorized(_nativeHandle, authorized), "Unable to synchronize authorization state to native backend.");
    }

    /// <summary>
    /// Completes provisioning and synchronizes result URL to native backend.
    /// </summary>
    public new byte[] CompleteProvisioning(string url)
    {
        ThrowIfDisposed();

        var payload = base.CompleteProvisioning(url);
        var urlBytes = Encoding.UTF8.GetBytes(url);
        ThrowIfNativeFailed(
            LinuxAotNativeMethods.CompleteProvisioning(_nativeHandle, urlBytes, (nuint)urlBytes.Length),
            "Unable to synchronize provisioning completion to native backend.");

        return payload;
    }

    /// <summary>
    /// Marks provisioning failure in protocol and native backend.
    /// </summary>
    public new void FailProvisioning(ImprovError error = ImprovError.UnableToConnect)
    {
        ThrowIfDisposed();

        base.FailProvisioning(error);
        ThrowIfNativeFailed(
            LinuxAotNativeMethods.FailProvisioning(_nativeHandle, (byte)error),
            "Unable to synchronize provisioning failure to native backend.");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    private void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            if (IsStarted)
            {
                try
                {
                    LinuxAotNativeMethods.Stop(_nativeHandle);
                }
                catch
                {
                }

                base.Stop();
            }

            if (_nativeHandle != IntPtr.Zero)
            {
                LinuxAotNativeMethods.Destroy(_nativeHandle);
            }

            if (_selfHandle.IsAllocated)
            {
                _selfHandle.Free();
            }

            _disposed = true;
        }
    }

    /// <summary>
    /// Finalizes the instance and releases unmanaged resources when <see cref="Dispose()"/> was not called.
    /// </summary>
    ~LinuxAotImprovServer()
    {
        Dispose(false);
    }

    private static void OnIdentifyRequestedNative(IntPtr userData)
    {
        if (!TryGetInstance(userData, out var instance))
        {
            return;
        }

        try
        {
            // Identify is represented as a minimal command packet: [command=0x02, dataLength=0].
            instance.WriteRpcCommand([0x02, 0x00]);
        }
        catch
        {
        }
    }

    private static void OnProvisioningRequestedNative(
        IntPtr userData,
        IntPtr ssid,
        nuint ssidLength,
        IntPtr password,
        nuint passwordLength)
    {
        if (!TryGetInstance(userData, out var instance))
        {
            return;
        }

        try
        {
            var ssidValue = DecodeUtf8(ssid, ssidLength);
            var passwordValue = DecodeUtf8(password, passwordLength);
            var command = ImprovPacketCodec.BuildWifiSettingsCommand(ssidValue, passwordValue);
            instance.WriteRpcCommand(command);
        }
        catch
        {
        }
    }

    private static void OnStateChangedNative(IntPtr userData, byte state)
    {
        _ = userData;
        _ = state;
    }

    private static void OnErrorChangedNative(IntPtr userData, byte errorCode)
    {
        _ = userData;
        _ = errorCode;
    }

    private static void OnRpcResultReadyNative(IntPtr userData, IntPtr payload, nuint payloadLength)
    {
        if (!TryGetInstance(userData, out var instance))
        {
            return;
        }

        try
        {
            var bytes = CopyPayload(payload, payloadLength);
            if (bytes.Length == 0)
            {
                return;
            }

            if (ImprovPacketCodec.TryDecodeRpcResult(bytes, out var url))
            {
                // Native callback should not call the new CompleteProvisioning overload,
                // otherwise it re-enters native and forms a callback loop.
                ((ImprovTransportServer)instance).CompleteProvisioning(url);
            }
        }
        catch
        {
        }
    }

    private static bool TryGetInstance(IntPtr userData, out LinuxAotImprovServer instance)
    {
        instance = null!;
        if (userData == IntPtr.Zero)
        {
            return false;
        }

        var handle = GCHandle.FromIntPtr(userData);
        if (handle.Target is not LinuxAotImprovServer server || server._disposed)
        {
            return false;
        }

        instance = server;
        return true;
    }

    private static string DecodeUtf8(IntPtr pointer, nuint length)
    {
        if (pointer == IntPtr.Zero || length == 0)
        {
            return string.Empty;
        }

        var byteCount = checked((int)length);
        var bytes = new byte[byteCount];
        Marshal.Copy(pointer, bytes, 0, byteCount);
        return Encoding.UTF8.GetString(bytes);
    }

    private static byte[] CopyPayload(IntPtr pointer, nuint length)
    {
        if (pointer == IntPtr.Zero || length == 0)
        {
            return Array.Empty<byte>();
        }

        var byteCount = checked((int)length);
        var bytes = new byte[byteCount];
        Marshal.Copy(pointer, bytes, 0, byteCount);
        return bytes;
    }

    private static void ThrowIfNativeFailed(int errorCode, string message)
    {
        if (errorCode == 0)
        {
            return;
        }

        throw new InvalidOperationException($"{message} Native error code: {errorCode}.");
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(LinuxAotImprovServer));
        }
    }
}
