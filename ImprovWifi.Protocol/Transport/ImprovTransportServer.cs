using ImprovWifi.Protocol.Events;

namespace ImprovWifi.Protocol.Transport;

public class ImprovTransportServer
{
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

    public event EventHandler<ImprovCharacteristicChangedEventArgs>? CurrentStateChanged;
    public event EventHandler<ImprovCharacteristicChangedEventArgs>? ErrorStateChanged;
    public event EventHandler<ImprovRpcResultEventArgs>? RpcResultChanged;
    public event EventHandler<ImprovProvisioningRequestedEventArgs>? ProvisioningRequested;
    public event EventHandler? IdentifyRequested;

    public ImprovTransportOptions Options { get; }

    public ImprovService Service { get; }

    public bool IsStarted { get; private set; }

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

    public virtual void Stop()
    {
        if (!IsStarted)
        {
            return;
        }

        IsStarted = false;
    }

    public void Authorize(bool authorized) => Service.Authorize(authorized);

    public byte[] ReadCurrentState() => Service.GetCurrentStatePayload();

    public byte[] ReadErrorState() => Service.GetErrorStatePayload();

    public byte[] ReadCapabilities() => Service.GetCapabilitiesPayload();

    public byte[] ReadRpcResult() => Service.GetRpcResultPayload();

    public void WriteRpcCommand(byte[] packet)
    {
        if (!IsStarted)
        {
            throw new InvalidOperationException("The server has not been started.");
        }

        Service.ProcessRpcCommand(packet);
    }

    public byte[] CompleteProvisioning(string url) => Service.CompleteProvisioning(url);

    public void FailProvisioning(ImprovError error = ImprovError.UnableToConnect) => Service.FailProvisioning(error);
}
