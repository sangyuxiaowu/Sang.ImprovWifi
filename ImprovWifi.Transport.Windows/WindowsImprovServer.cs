using System.Threading;
using System.Threading.Tasks;
using ImprovWifi.Protocol;
using ImprovWifi.Protocol.Events;
using ImprovWifi.Protocol.Transport;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Security.Cryptography;
using Windows.Storage.Streams;

namespace ImprovWifi.Transport.Windows;

/// <summary>
/// Windows 平台的 Improv BLE 宿主实现。
/// Represents the Windows BLE host implementation for Improv.
/// </summary>
public sealed class WindowsImprovServer : ImprovTransportServer
{
    private readonly SemaphoreSlim _initializationLock = new(1, 1);
    private byte[] _capabilitiesPayload;
    private byte[] _currentStatePayload;
    private byte[] _errorStatePayload;
    private byte[] _rpcResultPayload;
    private GattLocalCharacteristic? _capabilitiesCharacteristic;
    private GattLocalCharacteristic? _currentStateCharacteristic;
    private GattLocalCharacteristic? _errorStateCharacteristic;
    private GattLocalCharacteristic? _rpcCommandCharacteristic;
    private GattLocalCharacteristic? _rpcResultCharacteristic;
    private GattServiceProvider? _serviceProvider;

    /// <summary>
    /// 初始化 <see cref="WindowsImprovServer"/> 的新实例。
    /// Initializes a new instance of the <see cref="WindowsImprovServer"/> class.
    /// </summary>
    /// <param name="options">
    /// Windows 宿主配置。
    /// The Windows host options.
    /// </param>
    public WindowsImprovServer(WindowsImprovServerOptions options)
        : base(options)
    {
        WindowsOptions = options ?? throw new ArgumentNullException(nameof(options));
        _currentStatePayload = ReadCurrentState();
        _errorStatePayload = ReadErrorState();
        _capabilitiesPayload = ReadCapabilities();
        _rpcResultPayload = ReadRpcResult();

        Service.CurrentStateChanged += OnCurrentStateChanged;
        Service.ErrorStateChanged += OnErrorStateChanged;
        Service.RpcResultReady += OnRpcResultReady;
    }

    /// <summary>
    /// 获取 Windows 宿主配置。
    /// Gets the Windows host options.
    /// </summary>
    public WindowsImprovServerOptions WindowsOptions { get; }

    /// <summary>
    /// 启动 Windows BLE 宿主并开始广播。
    /// Starts the Windows BLE host and begins advertising.
    /// </summary>
    public override void Start()
    {
        EnsureGattServerInitializedAsync().GetAwaiter().GetResult();
        base.Start();
        RefreshCachedPayloads();
        _serviceProvider!.StartAdvertising(new GattServiceProviderAdvertisingParameters
        {
            IsConnectable = WindowsOptions.IsConnectable,
            IsDiscoverable = WindowsOptions.IsDiscoverable
        });
    }

    /// <summary>
    /// 停止 Windows BLE 宿主并结束广播。
    /// Stops the Windows BLE host and ends advertising.
    /// </summary>
    public override void Stop()
    {
        _serviceProvider?.StopAdvertising();
        base.Stop();
    }

    private async Task EnsureGattServerInitializedAsync()
    {
        if (_serviceProvider is not null)
        {
            return;
        }

        await _initializationLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_serviceProvider is not null)
            {
                return;
            }

            var adapter = await BluetoothAdapter.GetDefaultAsync();
            if (adapter is null)
            {
                throw new PlatformNotSupportedException("No Bluetooth adapter was found.");
            }

            if (!adapter.IsPeripheralRoleSupported)
            {
                throw new PlatformNotSupportedException("The current Bluetooth adapter does not support the peripheral role required for GATT hosting.");
            }

            var providerResult = await GattServiceProvider.CreateAsync(Options.ServiceUuid);
            if (providerResult.Error != BluetoothError.Success)
            {
                throw new InvalidOperationException($"Unable to create the Improv GATT service. Bluetooth error: {providerResult.Error}.");
            }

            _serviceProvider = providerResult.ServiceProvider;
            _currentStateCharacteristic = await CreateReadableCharacteristicAsync(
                ImprovWifi.Protocol.ImprovProtocol.CurrentStateCharacteristicUuid,
                "Improv Current State",
                notify: true);
            _errorStateCharacteristic = await CreateReadableCharacteristicAsync(
                ImprovWifi.Protocol.ImprovProtocol.ErrorStateCharacteristicUuid,
                "Improv Error State",
                notify: true);
            _capabilitiesCharacteristic = await CreateReadableCharacteristicAsync(
                ImprovWifi.Protocol.ImprovProtocol.CapabilitiesCharacteristicUuid,
                "Improv Capabilities",
                notify: false);
            _rpcResultCharacteristic = await CreateReadableCharacteristicAsync(
                ImprovWifi.Protocol.ImprovProtocol.RpcResultCharacteristicUuid,
                "Improv RPC Result",
                notify: true);
            _rpcCommandCharacteristic = await CreateWritableCharacteristicAsync(
                ImprovWifi.Protocol.ImprovProtocol.RpcCommandCharacteristicUuid,
                "Improv RPC Command");
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    private async Task<GattLocalCharacteristic> CreateReadableCharacteristicAsync(Guid uuid, string description, bool notify)
    {
        var properties = GattCharacteristicProperties.Read;
        if (notify)
        {
            properties |= GattCharacteristicProperties.Notify;
        }

        var result = await _serviceProvider!.Service.CreateCharacteristicAsync(uuid, new GattLocalCharacteristicParameters
        {
            CharacteristicProperties = properties,
            ReadProtectionLevel = GattProtectionLevel.Plain,
            UserDescription = description
        });

        if (result.Error != BluetoothError.Success)
        {
            throw new InvalidOperationException($"Unable to create characteristic {uuid}. Bluetooth error: {result.Error}.");
        }

        var characteristic = result.Characteristic;
        characteristic.ReadRequested += OnReadRequested;
        return characteristic;
    }

    private async Task<GattLocalCharacteristic> CreateWritableCharacteristicAsync(Guid uuid, string description)
    {
        var result = await _serviceProvider!.Service.CreateCharacteristicAsync(uuid, new GattLocalCharacteristicParameters
        {
            CharacteristicProperties = GattCharacteristicProperties.Write | GattCharacteristicProperties.WriteWithoutResponse,
            WriteProtectionLevel = GattProtectionLevel.Plain,
            UserDescription = description
        });

        if (result.Error != BluetoothError.Success)
        {
            throw new InvalidOperationException($"Unable to create characteristic {uuid}. Bluetooth error: {result.Error}.");
        }

        var characteristic = result.Characteristic;
        characteristic.WriteRequested += OnRpcCommandWriteRequested;
        return characteristic;
    }

    private async void OnReadRequested(GattLocalCharacteristic sender, GattReadRequestedEventArgs args)
    {
        var deferral = args.GetDeferral();
        try
        {
            var request = await args.GetRequestAsync();
            if (request is null)
            {
                return;
            }

            request.RespondWithValue(ToBuffer(GetPayloadForCharacteristic(sender))); 
        }
        catch
        {
        }
        finally
        {
            deferral.Complete();
        }
    }

    private async void OnRpcCommandWriteRequested(GattLocalCharacteristic sender, GattWriteRequestedEventArgs args)
    {
        var deferral = args.GetDeferral();
        GattWriteRequest? request = null;
        try
        {
            request = await args.GetRequestAsync();
            if (request is null)
            {
                return;
            }

            WriteRpcCommand(FromBuffer(request.Value));
            if (request.Option == GattWriteOption.WriteWithResponse)
            {
                request.Respond();
            }
        }
        catch
        {
            if (request?.Option == GattWriteOption.WriteWithResponse)
            {
                request.RespondWithProtocolError(GattProtocolError.UnlikelyError);
            }
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void OnCurrentStateChanged(object? sender, ImprovCharacteristicChangedEventArgs e)
    {
        _currentStatePayload = ClonePayload(e.Value);
        _ = NotifyIfNeededAsync(_currentStateCharacteristic, _currentStatePayload);
    }

    private void OnErrorStateChanged(object? sender, ImprovCharacteristicChangedEventArgs e)
    {
        _errorStatePayload = ClonePayload(e.Value);
        _ = NotifyIfNeededAsync(_errorStateCharacteristic, _errorStatePayload);
    }

    private void OnRpcResultReady(object? sender, ImprovRpcResultEventArgs e)
    {
        _rpcResultPayload = ClonePayload(e.Payload);
        _ = NotifyIfNeededAsync(_rpcResultCharacteristic, _rpcResultPayload);
    }

    private async Task NotifyIfNeededAsync(GattLocalCharacteristic? characteristic, byte[] payload)
    {
        if (characteristic is null || characteristic.SubscribedClients.Count == 0)
        {
            return;
        }

        try
        {
            await characteristic.NotifyValueAsync(ToBuffer(payload));
        }
        catch
        {
        }
    }

    private void RefreshCachedPayloads()
    {
        _currentStatePayload = ReadCurrentState();
        _errorStatePayload = ReadErrorState();
        _capabilitiesPayload = ReadCapabilities();
        _rpcResultPayload = ReadRpcResult();
    }

    private byte[] GetPayloadForCharacteristic(GattLocalCharacteristic characteristic)
    {
        if (_currentStateCharacteristic is not null && ReferenceEquals(characteristic, _currentStateCharacteristic))
        {
            return ClonePayload(_currentStatePayload);
        }

        if (_errorStateCharacteristic is not null && ReferenceEquals(characteristic, _errorStateCharacteristic))
        {
            return ClonePayload(_errorStatePayload);
        }

        if (_capabilitiesCharacteristic is not null && ReferenceEquals(characteristic, _capabilitiesCharacteristic))
        {
            return ClonePayload(_capabilitiesPayload);
        }

        if (_rpcResultCharacteristic is not null && ReferenceEquals(characteristic, _rpcResultCharacteristic))
        {
            return ClonePayload(_rpcResultPayload);
        }

        return Array.Empty<byte>();
    }

    private static byte[] FromBuffer(IBuffer buffer)
    {
        CryptographicBuffer.CopyToByteArray(buffer, out byte[] data);
        return data;
    }

    private static IBuffer ToBuffer(byte[] payload) => CryptographicBuffer.CreateFromByteArray(payload);

    private static byte[] ClonePayload(byte[] payload) => payload.Length == 0 ? Array.Empty<byte>() : (byte[])payload.Clone();
}
