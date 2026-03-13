using ImprovWifi.Protocol.Events;

namespace ImprovWifi.Protocol.Transport;

/// <summary>
/// 表示 Improv 协议的通用传输宿主。
/// Represents a common transport host for the Improv protocol.
/// </summary>
public class ImprovTransportServer
{
    /// <summary>
    /// 初始化 <see cref="ImprovTransportServer"/> 的新实例。
    /// Initializes a new instance of the <see cref="ImprovTransportServer"/> class.
    /// </summary>
    /// <param name="options">
    /// 传输宿主配置。
    /// The transport host options.
    /// </param>
    public ImprovTransportServer(ImprovTransportOptions options)
    {
        Options = options ?? throw new ArgumentNullException(nameof(options));
        Service = new ImprovService();
        Service.CurrentStateChanged += (_, e) => CurrentStateChanged?.Invoke(this, e);
        Service.ErrorStateChanged += (_, e) => ErrorStateChanged?.Invoke(this, e);
        Service.RpcResultReady += (_, e) => RpcResultChanged?.Invoke(this, e);
        Service.ProvisioningRequested += (_, e) => ProvisioningRequested?.Invoke(this, e);
        Service.IdentifyRequested += (_, e) => IdentifyRequested?.Invoke(this, e);
    }

    /// <summary>
    /// 在当前状态负载变化时触发。
    /// Occurs when the current state payload changes.
    /// </summary>
    public event EventHandler<ImprovCharacteristicChangedEventArgs>? CurrentStateChanged;

    /// <summary>
    /// 在错误状态负载变化时触发。
    /// Occurs when the error state payload changes.
    /// </summary>
    public event EventHandler<ImprovCharacteristicChangedEventArgs>? ErrorStateChanged;

    /// <summary>
    /// 在 RPC 结果负载变化时触发。
    /// Occurs when the RPC result payload changes.
    /// </summary>
    public event EventHandler<ImprovRpcResultEventArgs>? RpcResultChanged;

    /// <summary>
    /// 在收到配网请求时触发。
    /// Occurs when provisioning data is received.
    /// </summary>
    public event EventHandler<ImprovProvisioningRequestedEventArgs>? ProvisioningRequested;

    /// <summary>
    /// 在收到识别请求时触发。
    /// Occurs when an identify request is received.
    /// </summary>
    public event EventHandler? IdentifyRequested;

    /// <summary>
    /// 获取传输宿主配置。
    /// Gets the transport host options.
    /// </summary>
    public ImprovTransportOptions Options { get; }

    /// <summary>
    /// 获取协议服务实例。
    /// Gets the protocol service instance.
    /// </summary>
    public ImprovService Service { get; }

    /// <summary>
    /// 获取一个值，该值指示宿主是否已启动。
    /// Gets a value indicating whether the host has started.
    /// </summary>
    public bool IsStarted { get; private set; }

    /// <summary>
    /// 启动传输宿主。
    /// Starts the transport host.
    /// </summary>
    public virtual void Start()
    {
        if (IsStarted)
        {
            return;
        }

        IsStarted = true;
        if (Options.AutoAuthorize)
        {
            Service.Authorize(true);
        }
    }

    /// <summary>
    /// 停止传输宿主。
    /// Stops the transport host.
    /// </summary>
    public virtual void Stop()
    {
        if (!IsStarted)
        {
            return;
        }

        IsStarted = false;
    }

    /// <summary>
    /// 设置授权状态。
    /// Sets the authorization state.
    /// </summary>
    /// <param name="authorized">
    /// 是否已授权。
    /// Indicates whether the host is authorized.
    /// </param>
    public void Authorize(bool authorized) => Service.Authorize(authorized);

    /// <summary>
    /// 读取当前状态负载。
    /// Reads the current state payload.
    /// </summary>
    /// <returns>
    /// 当前状态负载。
    /// The current state payload.
    /// </returns>
    public byte[] ReadCurrentState() => Service.GetCurrentStatePayload();

    /// <summary>
    /// 读取错误状态负载。
    /// Reads the error state payload.
    /// </summary>
    /// <returns>
    /// 错误状态负载。
    /// The error state payload.
    /// </returns>
    public byte[] ReadErrorState() => Service.GetErrorStatePayload();

    /// <summary>
    /// 读取能力值负载。
    /// Reads the capabilities payload.
    /// </summary>
    /// <returns>
    /// 能力值负载。
    /// The capabilities payload.
    /// </returns>
    public byte[] ReadCapabilities() => Service.GetCapabilitiesPayload();

    /// <summary>
    /// 读取 RPC 结果负载。
    /// Reads the RPC result payload.
    /// </summary>
    /// <returns>
    /// RPC 结果负载。
    /// The RPC result payload.
    /// </returns>
    public byte[] ReadRpcResult() => Service.GetRpcResultPayload();

    /// <summary>
    /// 写入 RPC 命令数据包。
    /// Writes an RPC command packet.
    /// </summary>
    /// <param name="packet">
    /// RPC 命令数据包。
    /// The RPC command packet.
    /// </param>
    public void WriteRpcCommand(byte[] packet)
    {
        if (!IsStarted)
        {
            throw new InvalidOperationException("The server has not been started.");
        }

        Service.ProcessRpcCommand(packet);
    }

    /// <summary>
    /// 完成配网并返回 RPC 结果负载。
    /// Completes provisioning and returns the RPC result payload.
    /// </summary>
    /// <param name="url">
    /// 配网成功后返回的 URL。
    /// The URL returned after provisioning succeeds.
    /// </param>
    /// <returns>
    /// RPC 结果负载。
    /// The RPC result payload.
    /// </returns>
    public byte[] CompleteProvisioning(string url) => Service.CompleteProvisioning(url);

    /// <summary>
    /// 标记配网失败。
    /// Marks provisioning as failed.
    /// </summary>
    /// <param name="error">
    /// 失败时的错误状态。
    /// The error state to apply when provisioning fails.
    /// </param>
    public void FailProvisioning(ImprovError error = ImprovError.UnableToConnect) => Service.FailProvisioning(error);
}
