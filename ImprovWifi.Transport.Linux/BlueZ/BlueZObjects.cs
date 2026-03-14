using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tmds.DBus;

namespace ImprovWifi.Transport.Linux.BlueZ;

internal interface IManagedObject : IDBusObject
{
    IDictionary<string, IDictionary<string, object>> GetProperties();
}

internal abstract class BlueZExportedObject : IDBusObject, IManagedObject
{
    protected BlueZExportedObject(ObjectPath objectPath)
    {
        ObjectPath = objectPath;
    }

    public ObjectPath ObjectPath { get; }

    public abstract IDictionary<string, IDictionary<string, object>> GetProperties();
}

internal sealed class BlueZGattApplication : BlueZExportedObject, IObjectManager
{
    private readonly List<IManagedObject> _objects = [];

    public BlueZGattApplication(ObjectPath objectPath)
        : base(objectPath)
    {
    }

    public event Action<(ObjectPath, IDictionary<string, IDictionary<string, object>>)>? InterfacesAdded;

    public event Action<(ObjectPath, string[])>? InterfacesRemoved;

    public void AddObject(IManagedObject obj)
    {
        _objects.Add(obj);
        InterfacesAdded?.Invoke((obj.ObjectPath, obj.GetProperties()));
    }

    public void RemoveObject(IManagedObject obj)
    {
        if (_objects.Remove(obj))
        {
            InterfacesRemoved?.Invoke((obj.ObjectPath, obj.GetProperties().Keys.ToArray()));
        }
    }

    public override IDictionary<string, IDictionary<string, object>> GetProperties() => new Dictionary<string, IDictionary<string, object>>();

    public Task<IDictionary<ObjectPath, IDictionary<string, IDictionary<string, object>>>> GetManagedObjectsAsync()
    {
        IDictionary<ObjectPath, IDictionary<string, IDictionary<string, object>>> objects = new Dictionary<ObjectPath, IDictionary<string, IDictionary<string, object>>>();
        foreach (var obj in _objects)
        {
            objects[obj.ObjectPath] = obj.GetProperties();
        }

        return Task.FromResult(objects);
    }

    public Task<IDisposable> WatchInterfacesAddedAsync(Action<(ObjectPath, IDictionary<string, IDictionary<string, object>>)> handler, Action<Exception> onError = null!)
        => SignalWatcher.AddAsync(this, nameof(InterfacesAdded), handler);

    public Task<IDisposable> WatchInterfacesRemovedAsync(Action<(ObjectPath, string[])> handler, Action<Exception> onError = null!)
        => SignalWatcher.AddAsync(this, nameof(InterfacesRemoved), handler);
}

internal sealed class BlueZGattService : BlueZExportedObject, IGattService1
{
    private readonly GattServiceProperties _properties;

    public BlueZGattService(ObjectPath objectPath, GattServiceProperties properties)
        : base(objectPath)
    {
        _properties = properties;
    }

    public event Action<PropertyChanges>? PropertiesChanged;

    public override IDictionary<string, IDictionary<string, object>> GetProperties()
        => new Dictionary<string, IDictionary<string, object>>
        {
            [BlueZNames.GattService] = new Dictionary<string, object>
            {
                [nameof(GattServiceProperties.UUID)] = _properties.UUID,
                [nameof(GattServiceProperties.Primary)] = _properties.Primary
            }
        };

    public Task<object> GetAsync(string prop)
        => Task.FromResult(prop switch
        {
            nameof(GattServiceProperties.UUID) => (object)_properties.UUID,
            nameof(GattServiceProperties.Primary) => _properties.Primary,
            _ => throw CreatePropertyNotFoundException(prop)
        });

    public Task<IDictionary<string, object>> GetAllAsync()
        => Task.FromResult<IDictionary<string, object>>(new Dictionary<string, object>
        {
            [nameof(GattServiceProperties.UUID)] = _properties.UUID,
            [nameof(GattServiceProperties.Primary)] = _properties.Primary
        });

    public Task SetAsync(string prop, object val) => throw CreateReadOnlyPropertyException(prop);

    public Task<IDisposable> WatchPropertiesAsync(Action<PropertyChanges> handler)
        => SignalWatcher.AddAsync(this, nameof(PropertiesChanged), handler);

    private static DBusException CreatePropertyNotFoundException(string propertyName)
        => new("org.freedesktop.DBus.Error.InvalidArgs", $"Unknown property '{propertyName}'.");

    private static DBusException CreateReadOnlyPropertyException(string propertyName)
        => new("org.freedesktop.DBus.Error.PropertyReadOnly", $"Property '{propertyName}' is read-only.");
}

internal sealed class BlueZGattCharacteristic : BlueZExportedObject, IGattCharacteristic1
{
    private readonly GattCharacteristicProperties _properties;

    public BlueZGattCharacteristic(ObjectPath objectPath, GattCharacteristicProperties properties)
        : base(objectPath)
    {
        _properties = Clone(properties);
    }

    public event Action<PropertyChanges>? PropertiesChanged;

    public event Func<byte[], Task>? WriteRequested;

    public override IDictionary<string, IDictionary<string, object>> GetProperties()
        => new Dictionary<string, IDictionary<string, object>>
        {
            [BlueZNames.GattCharacteristic] = new Dictionary<string, object>
            {
                [nameof(GattCharacteristicProperties.UUID)] = _properties.UUID,
                [nameof(GattCharacteristicProperties.Service)] = _properties.Service,
                [nameof(GattCharacteristicProperties.Flags)] = Clone(_properties.Flags),
                [nameof(GattCharacteristicProperties.Value)] = Clone(_properties.Value),
                [nameof(GattCharacteristicProperties.Notifying)] = _properties.Notifying
            }
        };

    public Task<byte[]> ReadValueAsync(IDictionary<string, object> options)
        => Task.FromResult(Clone(_properties.Value));

    public async Task WriteValueAsync(byte[] value, IDictionary<string, object> options)
    {
        if (WriteRequested is not null)
        {
            await WriteRequested.Invoke(Clone(value)).ConfigureAwait(false);
        }
    }

    public Task<(CloseSafeHandle, ushort)> AcquireWriteAsync(IDictionary<string, object> options)
        => throw new DBusException("org.freedesktop.DBus.Error.NotSupported", "AcquireWrite is not supported.");

    public Task<(CloseSafeHandle, ushort)> AcquireNotifyAsync(IDictionary<string, object> options)
        => throw new DBusException("org.freedesktop.DBus.Error.NotSupported", "AcquireNotify is not supported.");

    public Task StartNotifyAsync()
    {
        if (!_properties.Notifying)
        {
            _properties.Notifying = true;
            PropertiesChanged?.Invoke(PropertyChanges.ForProperty(nameof(GattCharacteristicProperties.Notifying), true));
        }

        return Task.CompletedTask;
    }

    public Task StopNotifyAsync()
    {
        if (_properties.Notifying)
        {
            _properties.Notifying = false;
            PropertiesChanged?.Invoke(PropertyChanges.ForProperty(nameof(GattCharacteristicProperties.Notifying), false));
        }

        return Task.CompletedTask;
    }

    public Task<object> GetAsync(string prop)
        => Task.FromResult(prop switch
        {
            nameof(GattCharacteristicProperties.UUID) => (object)_properties.UUID,
            nameof(GattCharacteristicProperties.Service) => _properties.Service,
            nameof(GattCharacteristicProperties.Flags) => Clone(_properties.Flags),
            nameof(GattCharacteristicProperties.Value) => Clone(_properties.Value),
            nameof(GattCharacteristicProperties.Notifying) => _properties.Notifying,
            _ => throw CreatePropertyNotFoundException(prop)
        });

    public Task<IDictionary<string, object>> GetAllAsync()
        => Task.FromResult<IDictionary<string, object>>(new Dictionary<string, object>
        {
            [nameof(GattCharacteristicProperties.UUID)] = _properties.UUID,
            [nameof(GattCharacteristicProperties.Service)] = _properties.Service,
            [nameof(GattCharacteristicProperties.Flags)] = Clone(_properties.Flags),
            [nameof(GattCharacteristicProperties.Value)] = Clone(_properties.Value),
            [nameof(GattCharacteristicProperties.Notifying)] = _properties.Notifying
        });

    public Task SetAsync(string prop, object val)
    {
        switch (prop)
        {
            case nameof(GattCharacteristicProperties.Value):
                SetValue((byte[])val);
                return Task.CompletedTask;
            case nameof(GattCharacteristicProperties.Notifying):
                _properties.Notifying = (bool)val;
                PropertiesChanged?.Invoke(PropertyChanges.ForProperty(nameof(GattCharacteristicProperties.Notifying), _properties.Notifying));
                return Task.CompletedTask;
            default:
                throw CreateReadOnlyPropertyException(prop);
        }
    }

    public Task<IDisposable> WatchPropertiesAsync(Action<PropertyChanges> handler)
        => SignalWatcher.AddAsync(this, nameof(PropertiesChanged), handler);

    public void SetValue(byte[] value)
    {
        _properties.Value = Clone(value);
        PropertiesChanged?.Invoke(PropertyChanges.ForProperty(nameof(GattCharacteristicProperties.Value), Clone(_properties.Value)));
    }

    private static GattCharacteristicProperties Clone(GattCharacteristicProperties properties)
        => new()
        {
            UUID = properties.UUID,
            Service = properties.Service,
            Flags = Clone(properties.Flags),
            Value = Clone(properties.Value),
            Notifying = properties.Notifying
        };

    private static string[] Clone(string[] value) => value.Length == 0 ? Array.Empty<string>() : (string[])value.Clone();

    private static byte[] Clone(byte[] value) => value.Length == 0 ? Array.Empty<byte>() : (byte[])value.Clone();

    private static DBusException CreatePropertyNotFoundException(string propertyName)
        => new("org.freedesktop.DBus.Error.InvalidArgs", $"Unknown property '{propertyName}'.");

    private static DBusException CreateReadOnlyPropertyException(string propertyName)
        => new("org.freedesktop.DBus.Error.PropertyReadOnly", $"Property '{propertyName}' is read-only.");
}

internal sealed class BlueZAdvertisement : BlueZExportedObject, ILEAdvertisement1
{
    private readonly LEAdvertisementProperties _properties;

    public BlueZAdvertisement(ObjectPath objectPath, LEAdvertisementProperties properties)
        : base(objectPath)
    {
        _properties = Clone(properties);
    }

    public event Action<PropertyChanges>? PropertiesChanged;

    public override IDictionary<string, IDictionary<string, object>> GetProperties()
        => new Dictionary<string, IDictionary<string, object>>
        {
            [BlueZNames.Advertisement] = new Dictionary<string, object>
            {
                [nameof(LEAdvertisementProperties.Type)] = _properties.Type,
                [nameof(LEAdvertisementProperties.ServiceUUIDs)] = Clone(_properties.ServiceUUIDs),
                [nameof(LEAdvertisementProperties.LocalName)] = _properties.LocalName,
                [nameof(LEAdvertisementProperties.Discoverable)] = _properties.Discoverable,
                [nameof(LEAdvertisementProperties.IncludeTxPower)] = _properties.IncludeTxPower
            }
        };

    public Task ReleaseAsync() => Task.CompletedTask;

    public Task<object> GetAsync(string prop)
        => Task.FromResult(prop switch
        {
            nameof(LEAdvertisementProperties.Type) => (object)_properties.Type,
            nameof(LEAdvertisementProperties.ServiceUUIDs) => Clone(_properties.ServiceUUIDs),
            nameof(LEAdvertisementProperties.LocalName) => _properties.LocalName,
            nameof(LEAdvertisementProperties.Discoverable) => _properties.Discoverable,
            nameof(LEAdvertisementProperties.IncludeTxPower) => _properties.IncludeTxPower,
            _ => throw CreatePropertyNotFoundException(prop)
        });

    public Task<IDictionary<string, object>> GetAllAsync()
        => Task.FromResult<IDictionary<string, object>>(new Dictionary<string, object>
        {
            [nameof(LEAdvertisementProperties.Type)] = _properties.Type,
            [nameof(LEAdvertisementProperties.ServiceUUIDs)] = Clone(_properties.ServiceUUIDs),
            [nameof(LEAdvertisementProperties.LocalName)] = _properties.LocalName,
            [nameof(LEAdvertisementProperties.Discoverable)] = _properties.Discoverable,
            [nameof(LEAdvertisementProperties.IncludeTxPower)] = _properties.IncludeTxPower
        });

    public Task SetAsync(string prop, object val) => throw CreateReadOnlyPropertyException(prop);

    public Task<IDisposable> WatchPropertiesAsync(Action<PropertyChanges> handler)
        => SignalWatcher.AddAsync(this, nameof(PropertiesChanged), handler);

    private static LEAdvertisementProperties Clone(LEAdvertisementProperties properties)
        => new()
        {
            Type = properties.Type,
            ServiceUUIDs = Clone(properties.ServiceUUIDs),
            LocalName = properties.LocalName,
            Discoverable = properties.Discoverable,
            IncludeTxPower = properties.IncludeTxPower
        };

    private static string[] Clone(string[] value) => value.Length == 0 ? Array.Empty<string>() : (string[])value.Clone();

    private static DBusException CreatePropertyNotFoundException(string propertyName)
        => new("org.freedesktop.DBus.Error.InvalidArgs", $"Unknown property '{propertyName}'.");

    private static DBusException CreateReadOnlyPropertyException(string propertyName)
        => new("org.freedesktop.DBus.Error.PropertyReadOnly", $"Property '{propertyName}' is read-only.");
}
