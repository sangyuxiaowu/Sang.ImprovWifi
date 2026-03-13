using System;

namespace ImprovWifi.Protocol.Events;

public sealed class ImprovCharacteristicChangedEventArgs : EventArgs
{
    public ImprovCharacteristicChangedEventArgs(byte[] value)
    {
        Value = value ?? throw new ArgumentNullException(nameof(value));
    }

    public byte[] Value { get; }
}
