using System;

namespace ImprovWifi.Protocol;

public static class ImprovProtocol
{
    public static readonly Guid ServiceUuid = new("00467768-6228-2272-4663-277478268000");
    public static readonly Guid CurrentStateCharacteristicUuid = new("00467768-6228-2272-4663-277478268001");
    public static readonly Guid ErrorStateCharacteristicUuid = new("00467768-6228-2272-4663-277478268002");
    public static readonly Guid RpcCommandCharacteristicUuid = new("00467768-6228-2272-4663-277478268003");
    public static readonly Guid RpcResultCharacteristicUuid = new("00467768-6228-2272-4663-277478268004");
    public static readonly Guid CapabilitiesCharacteristicUuid = new("00467768-6228-2272-4663-277478268005");

    public const byte CapabilityAuthorize = 0x01;
    internal const byte SendWifiSettingsCommand = 0x01;
    internal const byte IdentifyCommand = 0x02;
    internal const byte RpcResultCommand = 0x00;
}

public enum ImprovError
{
    NoError = 0,
    InvalidRpcPacket = 1,
    UnknownRpcPacket = 2,
    UnableToConnect = 3,
    NotAuthorised = 4,
    UnknownError = 5
}

public enum ImprovState
{
    AuthorizationRequired = 1,
    Authorized = 2,
    Provisioning = 3,
    Provisioned = 4
}
