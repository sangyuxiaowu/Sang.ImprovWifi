using System.Collections.Generic;
using System.Linq;
using System.Threading;
using ImprovWifi.Protocol;
using ImprovWifi.Protocol.Events;
using ImprovWifi.Protocol.Transport;
using ImprovWifi.Transport.Linux.BlueZ;
using Tmds.DBus;

namespace ImprovWifi.Transport.Linux;

/// <summary>
/// Linux 平台的 Improv BLE 宿主实现。
/// Represents the Linux BLE host implementation for Improv.
/// </summary>
public sealed class LinuxImprovServer : ImprovTransportServer
{
    private static readonly IDictionary<string, object> EmptyOptions = new Dictionary<string, object>();
    private static readonly string[] ReadFlags = ["read"];
    private static readonly string[] ReadNotifyFlags = ["read", "notify"];
    private static readonly string[] WriteFlags = ["write", "write-without-response"];

    private readonly SemaphoreSlim _initializationLock = new(1, 1);
    private BlueZAdvertisement? _advertisement;
    private ILEAdvertisingManager1? _advertisingManager;
    private IAdapter1? _adapter;
    private byte[] _capabilitiesPayload;
    private Connection? _connection;
    private byte[] _currentStatePayload;
    private byte[] _errorStatePayload;
    private BlueZGattApplication? _gattApplication;
    private IGattManager1? _gattManager;
    private BlueZGattCharacteristic? _capabilitiesCharacteristic;
    private BlueZGattCharacteristic? _currentStateCharacteristic;
    private BlueZGattCharacteristic? _errorStateCharacteristic;
    private BlueZGattCharacteristic? _rpcCommandCharacteristic;
    private byte[] _rpcResultPayload;
    private BlueZGattCharacteristic? _rpcResultCharacteristic;
    private List<IDBusObject>? _registeredObjects;
    private BlueZGattService? _service;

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
        if (_gattApplication is not null)
        {
            return;
        }

        await _initializationLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_gattApplication is not null)
            {
                return;
            }

            _connection = new Connection(Address.System);
            await _connection.ConnectAsync().ConfigureAwait(false);

            var adapterPath = new ObjectPath($"/org/bluez/{LinuxOptions.AdapterName}");
            _adapter = _connection.CreateProxy<IAdapter1>(BlueZNames.BlueZService, adapterPath);
            _gattManager = _connection.CreateProxy<IGattManager1>(BlueZNames.BlueZService, adapterPath);
            _advertisingManager = _connection.CreateProxy<ILEAdvertisingManager1>(BlueZNames.BlueZService, adapterPath);

            await _adapter.SetAsync("Powered", true).ConfigureAwait(false);
            await _adapter.SetAsync("Alias", LinuxOptions.DeviceName).ConfigureAwait(false);
            await _adapter.SetAsync("Discoverable", LinuxOptions.IsDiscoverable).ConfigureAwait(false);
            await _adapter.SetAsync("Pairable", LinuxOptions.IsPairable).ConfigureAwait(false);

            var baseObjectPath = BuildBaseObjectPath(LinuxOptions.AdapterName);
            var applicationPath = new ObjectPath($"{baseObjectPath}/app");
            var servicePath = new ObjectPath($"{applicationPath}/service0");

            _gattApplication = new BlueZGattApplication(applicationPath);

            _service = new BlueZGattService(servicePath, new GattServiceProperties
            {
                UUID = Options.ServiceUuid.ToString(),
                Primary = true
            });

            _currentStateCharacteristic = new BlueZGattCharacteristic(
                new ObjectPath($"{servicePath}/char0"),
                new GattCharacteristicProperties
                {
                    UUID = ImprovProtocol.CurrentStateCharacteristicUuid.ToString(),
                    Service = servicePath,
                    Flags = ReadNotifyFlags,
                    Value = ClonePayload(_currentStatePayload)
                });

            _errorStateCharacteristic = new BlueZGattCharacteristic(
                new ObjectPath($"{servicePath}/char1"),
                new GattCharacteristicProperties
                {
                    UUID = ImprovProtocol.ErrorStateCharacteristicUuid.ToString(),
                    Service = servicePath,
                    Flags = ReadNotifyFlags,
                    Value = ClonePayload(_errorStatePayload)
                });

            _rpcCommandCharacteristic = new BlueZGattCharacteristic(
                new ObjectPath($"{servicePath}/char2"),
                new GattCharacteristicProperties
                {
                    UUID = ImprovProtocol.RpcCommandCharacteristicUuid.ToString(),
                    Service = servicePath,
                    Flags = WriteFlags,
                    Value = Array.Empty<byte>()
                });
            _rpcCommandCharacteristic.WriteRequested += OnRpcCommandWriteAsync;

            _rpcResultCharacteristic = new BlueZGattCharacteristic(
                new ObjectPath($"{servicePath}/char3"),
                new GattCharacteristicProperties
                {
                    UUID = ImprovProtocol.RpcResultCharacteristicUuid.ToString(),
                    Service = servicePath,
                    Flags = ReadNotifyFlags,
                    Value = ClonePayload(_rpcResultPayload)
                });

            _capabilitiesCharacteristic = new BlueZGattCharacteristic(
                new ObjectPath($"{servicePath}/char4"),
                new GattCharacteristicProperties
                {
                    UUID = ImprovProtocol.CapabilitiesCharacteristicUuid.ToString(),
                    Service = servicePath,
                    Flags = ReadFlags,
                    Value = ClonePayload(_capabilitiesPayload)
                });

            _gattApplication.AddObject(_service);
            _gattApplication.AddObject(_currentStateCharacteristic);
            _gattApplication.AddObject(_errorStateCharacteristic);
            _gattApplication.AddObject(_rpcCommandCharacteristic);
            _gattApplication.AddObject(_rpcResultCharacteristic);
            _gattApplication.AddObject(_capabilitiesCharacteristic);

            _advertisement = new BlueZAdvertisement(
                new ObjectPath($"{baseObjectPath}/advertisement0"),
                new LEAdvertisementProperties
                {
                    Type = "peripheral",
                    LocalName = LinuxOptions.DeviceName,
                    Discoverable = LinuxOptions.IsDiscoverable,
                    IncludeTxPower = LinuxOptions.IncludeTxPower,
                    ServiceUUIDs = [Options.ServiceUuid.ToString()]
                });

            _registeredObjects =
            [
                _gattApplication,
                _service,
                _currentStateCharacteristic,
                _errorStateCharacteristic,
                _rpcCommandCharacteristic,
                _rpcResultCharacteristic,
                _capabilitiesCharacteristic,
                _advertisement
            ];

            await _connection.RegisterObjectsAsync(_registeredObjects).ConfigureAwait(false);
            await _gattManager.RegisterApplicationAsync(_gattApplication.ObjectPath, EmptyOptions).ConfigureAwait(false);
            await _advertisingManager.RegisterAdvertisementAsync(_advertisement.ObjectPath, EmptyOptions).ConfigureAwait(false);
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
            _rpcCommandCharacteristic.WriteRequested -= OnRpcCommandWriteAsync;
        }

        if (_advertisingManager is not null && _advertisement is not null)
        {
            try
            {
                await _advertisingManager.UnregisterAdvertisementAsync(_advertisement.ObjectPath).ConfigureAwait(false);
            }
            catch
            {
            }
        }

        if (_gattManager is not null && _gattApplication is not null)
        {
            try
            {
                await _gattManager.UnregisterApplicationAsync(_gattApplication.ObjectPath).ConfigureAwait(false);
            }
            catch
            {
            }
        }

        if (_connection is not null && _registeredObjects is not null)
        {
            _connection.UnregisterObjects(_registeredObjects);
        }

        _connection?.Dispose();

        _advertisement = null;
        _adapter = null;
        _advertisingManager = null;
        _capabilitiesCharacteristic = null;
        _connection = null;
        _currentStateCharacteristic = null;
        _errorStateCharacteristic = null;
        _gattApplication = null;
        _gattManager = null;
        _rpcCommandCharacteristic = null;
        _rpcResultCharacteristic = null;
        _registeredObjects = null;
        _service = null;
    }

    private Task OnRpcCommandWriteAsync(byte[] value)
    {
        WriteRpcCommand(ClonePayload(value));
        return Task.CompletedTask;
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

    private Task UpdateCharacteristicValueAsync(BlueZGattCharacteristic? characteristic, byte[] value)
    {
        if (characteristic is null)
        {
            return Task.CompletedTask;
        }

        try
        {
            characteristic.SetValue(ClonePayload(value));
        }
        catch
        {
        }

        return Task.CompletedTask;
    }

    private void RefreshCachedPayloads()
    {
        _currentStatePayload = ReadCurrentState();
        _errorStatePayload = ReadErrorState();
        _capabilitiesPayload = ReadCapabilities();
        _rpcResultPayload = ReadRpcResult();
    }

    private static string BuildBaseObjectPath(string adapterName)
        => $"/org/sangyuxiaowu/improvwifi/{SanitizeObjectPathSegment(adapterName, "hci0")}";

    private static string SanitizeObjectPathSegment(string value, string fallback)
    {
        var sanitized = new string(value.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
        return string.IsNullOrWhiteSpace(sanitized) ? fallback : sanitized;
    }

    private static byte[] ClonePayload(byte[] payload) => payload.Length == 0 ? Array.Empty<byte>() : (byte[])payload.Clone();
}
