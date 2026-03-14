using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tmds.DBus;

namespace ImprovWifi.Transport.Linux.BlueZ;

internal static class BlueZNames
{
    public const string BlueZService = "org.bluez";
    public const string ObjectManager = "org.freedesktop.DBus.ObjectManager";
    public const string GattService = "org.bluez.GattService1";
    public const string GattCharacteristic = "org.bluez.GattCharacteristic1";
    public const string Advertisement = "org.bluez.LEAdvertisement1";
    public const string Adapter = "org.bluez.Adapter1";
    public const string GattManager = "org.bluez.GattManager1";
    public const string AdvertisingManager = "org.bluez.LEAdvertisingManager1";
}

internal sealed class GattServiceProperties
{
    public string UUID { get; set; } = string.Empty;

    public bool Primary { get; set; }
}

internal sealed class GattCharacteristicProperties
{
    public string UUID { get; set; } = string.Empty;

    public ObjectPath Service { get; set; }

    public string[] Flags { get; set; } = Array.Empty<string>();

    public byte[] Value { get; set; } = Array.Empty<byte>();

    public bool Notifying { get; set; }
}

internal sealed class LEAdvertisementProperties
{
    public string Type { get; set; } = "peripheral";

    public string[] ServiceUUIDs { get; set; } = Array.Empty<string>();

    public string LocalName { get; set; } = string.Empty;

    public bool Discoverable { get; set; }

    public bool IncludeTxPower { get; set; }
}

internal sealed class AdapterProperties
{
    public string Alias { get; set; } = string.Empty;

    public bool Powered { get; set; }

    public bool Discoverable { get; set; }

    public bool Pairable { get; set; }
}

[DBusInterface(BlueZNames.ObjectManager)]
public interface IObjectManager : IDBusObject
{
    Task<IDictionary<ObjectPath, IDictionary<string, IDictionary<string, object>>>> GetManagedObjectsAsync();

    Task<IDisposable> WatchInterfacesAddedAsync(Action<(ObjectPath, IDictionary<string, IDictionary<string, object>>)> handler, Action<Exception> onError = null!);

    Task<IDisposable> WatchInterfacesRemovedAsync(Action<(ObjectPath, string[])> handler, Action<Exception> onError = null!);
}

[DBusInterface(BlueZNames.GattService, GetPropertyMethod = nameof(GetAsync), SetPropertyMethod = nameof(SetAsync), GetAllPropertiesMethod = nameof(GetAllAsync), WatchPropertiesMethod = nameof(WatchPropertiesAsync))]
public interface IGattService1 : IDBusObject
{
    Task<object> GetAsync(string prop);

    Task<IDictionary<string, object>> GetAllAsync();

    Task SetAsync(string prop, object val);

    Task<IDisposable> WatchPropertiesAsync(Action<PropertyChanges> handler);
}

[DBusInterface(BlueZNames.GattCharacteristic, GetPropertyMethod = nameof(GetAsync), SetPropertyMethod = nameof(SetAsync), GetAllPropertiesMethod = nameof(GetAllAsync), WatchPropertiesMethod = nameof(WatchPropertiesAsync))]
public interface IGattCharacteristic1 : IDBusObject
{
    Task<byte[]> ReadValueAsync(IDictionary<string, object> options);

    Task WriteValueAsync(byte[] value, IDictionary<string, object> options);

    Task<(CloseSafeHandle, ushort)> AcquireWriteAsync(IDictionary<string, object> options);

    Task<(CloseSafeHandle, ushort)> AcquireNotifyAsync(IDictionary<string, object> options);

    Task StartNotifyAsync();

    Task StopNotifyAsync();

    Task<object> GetAsync(string prop);

    Task<IDictionary<string, object>> GetAllAsync();

    Task SetAsync(string prop, object val);

    Task<IDisposable> WatchPropertiesAsync(Action<PropertyChanges> handler);
}

[DBusInterface(BlueZNames.Advertisement, GetPropertyMethod = nameof(GetAsync), SetPropertyMethod = nameof(SetAsync), GetAllPropertiesMethod = nameof(GetAllAsync), WatchPropertiesMethod = nameof(WatchPropertiesAsync))]
public interface ILEAdvertisement1 : IDBusObject
{
    Task ReleaseAsync();

    Task<object> GetAsync(string prop);

    Task<IDictionary<string, object>> GetAllAsync();

    Task SetAsync(string prop, object val);

    Task<IDisposable> WatchPropertiesAsync(Action<PropertyChanges> handler);
}

[DBusInterface(BlueZNames.Adapter, GetPropertyMethod = nameof(GetAsync), SetPropertyMethod = nameof(SetAsync), GetAllPropertiesMethod = nameof(GetAllAsync), WatchPropertiesMethod = nameof(WatchPropertiesAsync))]
public interface IAdapter1 : IDBusObject
{
    Task<T> GetAsync<T>(string prop);

    Task<IDictionary<string, object>> GetAllAsync();

    Task SetAsync(string prop, object val);

    Task<IDisposable> WatchPropertiesAsync(Action<PropertyChanges> handler);
}

[DBusInterface(BlueZNames.GattManager)]
public interface IGattManager1 : IDBusObject
{
    Task RegisterApplicationAsync(ObjectPath application, IDictionary<string, object> options);

    Task UnregisterApplicationAsync(ObjectPath application);
}

[DBusInterface(BlueZNames.AdvertisingManager, GetPropertyMethod = nameof(GetAsync), SetPropertyMethod = nameof(SetAsync), GetAllPropertiesMethod = nameof(GetAllAsync), WatchPropertiesMethod = nameof(WatchPropertiesAsync))]
public interface ILEAdvertisingManager1 : IDBusObject
{
    Task RegisterAdvertisementAsync(ObjectPath advertisement, IDictionary<string, object> options);

    Task UnregisterAdvertisementAsync(ObjectPath advertisement);

    Task<T> GetAsync<T>(string prop);

    Task<IDictionary<string, object>> GetAllAsync();

    Task SetAsync(string prop, object val);

    Task<IDisposable> WatchPropertiesAsync(Action<PropertyChanges> handler);
}
