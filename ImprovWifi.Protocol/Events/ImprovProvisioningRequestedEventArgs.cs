using System;

namespace ImprovWifi.Protocol.Events;

public sealed class ImprovProvisioningRequestedEventArgs : EventArgs
{
    public ImprovProvisioningRequestedEventArgs(string ssid, string password)
    {
        Ssid = ssid;
        Password = password;
    }

    public string Ssid { get; }

    public string Password { get; }
}
