using System;

namespace ImprovWifi.Protocol;

/// <summary>
/// 定义 Improv Wi-Fi 协议相关的常量和 UUID。
/// Defines the constants and UUIDs used by the Improv Wi-Fi protocol.
/// </summary>
public static class ImprovProtocol
{
    /// <summary>
    /// Improv 服务 UUID。
    /// The Improv service UUID.
    /// </summary>
    public static readonly Guid ServiceUuid = new("00467768-6228-2272-4663-277478268000");

    /// <summary>
    /// 当前状态特征 UUID。
    /// The UUID of the current state characteristic.
    /// </summary>
    public static readonly Guid CurrentStateCharacteristicUuid = new("00467768-6228-2272-4663-277478268001");

    /// <summary>
    /// 错误状态特征 UUID。
    /// The UUID of the error state characteristic.
    /// </summary>
    public static readonly Guid ErrorStateCharacteristicUuid = new("00467768-6228-2272-4663-277478268002");

    /// <summary>
    /// RPC 命令特征 UUID。
    /// The UUID of the RPC command characteristic.
    /// </summary>
    public static readonly Guid RpcCommandCharacteristicUuid = new("00467768-6228-2272-4663-277478268003");

    /// <summary>
    /// RPC 结果特征 UUID。
    /// The UUID of the RPC result characteristic.
    /// </summary>
    public static readonly Guid RpcResultCharacteristicUuid = new("00467768-6228-2272-4663-277478268004");

    /// <summary>
    /// 能力值特征 UUID。
    /// The UUID of the capabilities characteristic.
    /// </summary>
    public static readonly Guid CapabilitiesCharacteristicUuid = new("00467768-6228-2272-4663-277478268005");

    /// <summary>
    /// 表示设备支持授权能力。
    /// Indicates that the device supports the authorize capability.
    /// </summary>
    public const byte CapabilityAuthorize = 0x01;
    internal const byte SendWifiSettingsCommand = 0x01;
    internal const byte IdentifyCommand = 0x02;
    internal const byte RpcResultCommand = 0x00;
}

/// <summary>
/// 表示 Improv 协议中的错误状态。
/// Represents the error states defined by the Improv protocol.
/// </summary>
public enum ImprovError
{
    /// <summary>
    /// 没有错误。
    /// No error is present.
    /// </summary>
    NoError = 0,

    /// <summary>
    /// RPC 数据包无效。
    /// The RPC packet is invalid.
    /// </summary>
    InvalidRpcPacket = 1,

    /// <summary>
    /// RPC 命令未知。
    /// The RPC command is unknown.
    /// </summary>
    UnknownRpcPacket = 2,

    /// <summary>
    /// 无法连接到 Wi-Fi。
    /// The device was unable to connect to Wi-Fi.
    /// </summary>
    UnableToConnect = 3,

    /// <summary>
    /// 当前未授权。
    /// The device is not currently authorized.
    /// </summary>
    NotAuthorised = 4,

    /// <summary>
    /// 未知错误。
    /// An unknown error occurred.
    /// </summary>
    UnknownError = 5
}

/// <summary>
/// 表示 Improv 协议中的配网状态。
/// Represents the provisioning states defined by the Improv protocol.
/// </summary>
public enum ImprovState
{
    /// <summary>
    /// 需要授权。
    /// Authorization is required.
    /// </summary>
    AuthorizationRequired = 1,

    /// <summary>
    /// 已授权。
    /// The device is authorized.
    /// </summary>
    Authorized = 2,

    /// <summary>
    /// 配网进行中。
    /// Provisioning is in progress.
    /// </summary>
    Provisioning = 3,

    /// <summary>
    /// 已完成配网。
    /// Provisioning has completed.
    /// </summary>
    Provisioned = 4
}
