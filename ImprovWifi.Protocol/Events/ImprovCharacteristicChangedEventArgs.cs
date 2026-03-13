using System;

namespace ImprovWifi.Protocol.Events;

/// <summary>
/// 表示特征值内容发生变化时的事件参数。
/// Represents event data for a characteristic value change.
/// </summary>
public sealed class ImprovCharacteristicChangedEventArgs : EventArgs
{
    /// <summary>
    /// 初始化 <see cref="ImprovCharacteristicChangedEventArgs"/> 的新实例。
    /// Initializes a new instance of the <see cref="ImprovCharacteristicChangedEventArgs"/> class.
    /// </summary>
    /// <param name="value">
    /// 变化后的特征值内容。
    /// The updated characteristic value.
    /// </param>
    public ImprovCharacteristicChangedEventArgs(byte[] value)
    {
        Value = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// 获取变化后的特征值内容。
    /// Gets the updated characteristic value.
    /// </summary>
    public byte[] Value { get; }
}
