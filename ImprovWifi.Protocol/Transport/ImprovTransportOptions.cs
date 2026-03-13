using System;
using ImprovWifi.Protocol;

namespace ImprovWifi.Protocol.Transport;

public class ImprovTransportOptions
{
    public string DeviceName { get; set; } = "improv-device";

    public bool AutoAuthorize { get; set; }

    public Guid ServiceUuid { get; set; } = ImprovProtocol.ServiceUuid;
}
