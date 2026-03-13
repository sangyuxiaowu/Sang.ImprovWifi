using System.Threading;
using ImprovWifi.Protocol;
using ImprovWifi.Protocol.Events;
using ImprovWifi.Protocol.Transport;
using Linux.Bluetooth;
using Linux.Bluetooth.GattServer;

namespace ImprovWifi.Transport.Linux;

/// <summary>
/// Linux 平台的 Improv BLE 宿主实现。
/// Represents the Linux BLE host implementation for Improv.
/// </summary>
public sealed class LinuxImprovServer : ImprovTransportServer
{
    private static readonly string[] ReadFlags = ["read"];
    private static readonly string[] ReadNotifyFlags = ["read", "notify"];
    private static readonly string[] WriteFlags = ["write", "write-without-response"];

    private readonly SemaphoreSlim _initializationLock = new(1, 1);
    private Advertisement? _advertisement;
    private Adapter? _adapter;
    private byte[] _capabilitiesPayload;
    private byte[] _currentStatePayload;
    private byte[] _errorStatePayload;
    private GattCharacteristicServer? _capabilitiesCharacteristic;
    private GattCharacteristicServer? _currentStateCharacteristic;
    private GattCharacteristicServer? _errorStateCharacteristic;
    private GattServer? _gattServer;
    private GattCharacteristicServer? _rpcCommandCharacteristic;
    private byte[] _rpcResultPayload;
    private GattCharacteristicServer? _rpcResultCharacteristic;
    private GattService? _service;

    /// <summary>
    /// 初始化 <see cref="LinuxImprovServer"/> 的新实例。
    /// Initializes a new instance of the <see cref="LinuxImprovServer"/> class.
    /// </summary>
    /// <param name="options">
    /// Linux 宿主配置。
    /// The Linux host options.
    /// </param>
    public LinuxImprovServer(LinuxImprovServerOptions options)
        : base(options)
    {
        LinuxOptions = options;
        _currentStatePayload = ReadCurrentState();
        _errorStatePayload = ReadErrorState();
        _capabilitiesPayload = ReadCapabilities();
        _rpcResultPayload = ReadRpcResult();

        Service.CurrentStateChanged += OnCurrentStateChanged;
        Service.ErrorStateChanged += OnErrorStateChanged;
        Service.RpcResultReady += OnRpcResultReady;
    }

    /// <summary>
    /// 获取 Linux 宿主配置。
    /// Gets the Linux host options.
    /// </summary>
    public LinuxImprovServerOptions LinuxOptions { get; }

    /// <summary>
    /// 启动 Linux BLE 宿主并开始广播。
    /// Starts the Linux BLE host and begins advertising.
    /// </summary>
    public override void Start()
    {
        EnsureGattServerInitializedAsync().GetAwaiter().GetResult();
        base.Start();
        RefreshCachedPayloads();
        ApplyStateToCharacteristicsAsync().GetAwaiter().GetResult();
    }

    /// <summary>
    /// 停止 Linux BLE 宿主并结束广播。
    /// Stops the Linux BLE host and ends advertising.
    /// </summary>
    public override void Stop()
    {
        StopCoreAsync().GetAwaiter().GetResult();
        base.Stop();
    }

    private async Task EnsureGattServerInitializedAsync()
    {
        if (_gattServer is not null)
        {
            return;
        }

        await _initializationLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_gattServer is not null)
            {
                return;
            }

            _adapter = await BlueZManager.GetAdapterAsync(LinuxOptions.AdapterName, fullName: false).ConfigureAwait(false)
                ?? throw new PlatformNotSupportedException($"Bluetooth adapter '{LinuxOptions.AdapterName}' was not found.");

            await _adapter.SetAsync("Powered", true).ConfigureAwait(false);
            await _adapter.SetAsync("Alias", LinuxOptions.DeviceName).ConfigureAwait(false);
            await _adapter.SetAsync("Discoverable", LinuxOptions.IsDiscoverable).ConfigureAwait(false);
            await _adapter.SetAsync("Pairable", LinuxOptions.IsPairable).ConfigureAwait(false);

            _gattServer = new GattServer(_adapter);
            await _gattServer.InitializeAsync().ConfigureAwait(false);
            _gattServer.CreateGattApplication(null);

            _service = _gattServer.CreateService(new GattService1Properties
            {
                UUID = Options.ServiceUuid.ToString(),
                Primary = true
            });

            _currentStateCharacteristic = _service.AddCharacteristic(
                new GattCharacteristic1Properties
                {
                    UUID = ImprovProtocol.CurrentStateCharacteristicUuid.ToString(),
                    Flags = ReadNotifyFlags,
                    Value = ClonePayload(_currentStatePayload)
                },
                []);

            _errorStateCharacteristic = _service.AddCharacteristic(
                new GattCharacteristic1Properties
                {
                    UUID = ImprovProtocol.ErrorStateCharacteristicUuid.ToString(),
                    Flags = ReadNotifyFlags,
                    Value = ClonePayload(_errorStatePayload)
                },
                []);

            _rpcCommandCharacteristic = _service.AddCharacteristic(
                new GattCharacteristic1Properties
                {
                    UUID = ImprovProtocol.RpcCommandCharacteristicUuid.ToString(),
                    Flags = WriteFlags,
                    Value = Array.Empty<byte>()
                },
                []);
            _rpcCommandCharacteristic.WriteValueEvent += OnRpcCommandWriteAsync;

            _rpcResultCharacteristic = _service.AddCharacteristic(
                new GattCharacteristic1Properties
                {
                    UUID = ImprovProtocol.RpcResultCharacteristicUuid.ToString(),
                    Flags = ReadNotifyFlags,
                    Value = ClonePayload(_rpcResultPayload)
                },
                []);

            _capabilitiesCharacteristic = _service.AddCharacteristic(
                new GattCharacteristic1Properties
                {
                    UUID = ImprovProtocol.CapabilitiesCharacteristicUuid.ToString(),
                    Flags = ReadFlags,
                    Value = ClonePayload(_capabilitiesPayload)
                },
                []);

            await _gattServer.RegisterGattApplication([_service], []).ConfigureAwait(false);

            _advertisement = _gattServer.CreateAdvertisement(new LEAdvertisement1Properties
            {
                Type = "peripheral",
                LocalName = LinuxOptions.DeviceName,
                Discoverable = LinuxOptions.IsDiscoverable,
                IncludeTxPower = LinuxOptions.IncludeTxPower,
                ServiceUUIDs = [Options.ServiceUuid.ToString()]
            });

            await _gattServer.RegisterAdvertisement(_advertisement, []).ConfigureAwait(false);
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    private async Task StopCoreAsync()
    {
        if (_rpcCommandCharacteristic is not null)
        {
            _rpcCommandCharacteristic.WriteValueEvent -= OnRpcCommandWriteAsync;
        }

        if (_gattServer is not null)
        {
            try
            {
                await _gattServer.UnregisterAdvertisement().ConfigureAwait(false);
            }
            catch
            {
            }

            try
            {
                await _gattServer.UnregisterGattApplication().ConfigureAwait(false);
            }
            catch
            {
            }

            _gattServer.Dispose();
        }

        _advertisement?.Dispose();
        _advertisement = null;
        _adapter = null;
        _capabilitiesCharacteristic = null;
        _currentStateCharacteristic = null;
        _errorStateCharacteristic = null;
        _gattServer = null;
        _rpcCommandCharacteristic = null;
        _rpcResultCharacteristic = null;
        _service = null;
    }

    private async Task OnRpcCommandWriteAsync(GattCharacteristicServer sender, GattCharacteristicServerValueEventArgs e)
    {
        WriteRpcCommand(ClonePayload(e.Value));
        await sender.SetAsync("Value", Array.Empty<byte>()).ConfigureAwait(false);
    }

    private void OnCurrentStateChanged(object? sender, ImprovCharacteristicChangedEventArgs e)
    {
        _currentStatePayload = ClonePayload(e.Value);
        _ = UpdateCharacteristicValueAsync(_currentStateCharacteristic, _currentStatePayload);
    }

    private void OnErrorStateChanged(object? sender, ImprovCharacteristicChangedEventArgs e)
    {
        _errorStatePayload = ClonePayload(e.Value);
        _ = UpdateCharacteristicValueAsync(_errorStateCharacteristic, _errorStatePayload);
    }

    private void OnRpcResultReady(object? sender, ImprovRpcResultEventArgs e)
    {
        _rpcResultPayload = ClonePayload(e.Payload);
        _ = UpdateCharacteristicValueAsync(_rpcResultCharacteristic, _rpcResultPayload);
    }

    private async Task ApplyStateToCharacteristicsAsync()
    {
        await UpdateCharacteristicValueAsync(_currentStateCharacteristic, _currentStatePayload).ConfigureAwait(false);
        await UpdateCharacteristicValueAsync(_errorStateCharacteristic, _errorStatePayload).ConfigureAwait(false);
        await UpdateCharacteristicValueAsync(_capabilitiesCharacteristic, _capabilitiesPayload).ConfigureAwait(false);
        await UpdateCharacteristicValueAsync(_rpcResultCharacteristic, _rpcResultPayload).ConfigureAwait(false);
    }

    private async Task UpdateCharacteristicValueAsync(GattCharacteristicServer? characteristic, byte[] value)
    {
        if (characteristic is null)
        {
            return;
        }

        try
        {
            await characteristic.SetAsync("Value", ClonePayload(value)).ConfigureAwait(false);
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

    private static byte[] ClonePayload(byte[] payload) => payload.Length == 0 ? Array.Empty<byte>() : (byte[])payload.Clone();
}
