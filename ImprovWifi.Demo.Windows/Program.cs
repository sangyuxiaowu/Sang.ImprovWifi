using ImprovWifi.Protocol;
using ImprovWifi.Transport.Windows;

var server = new WindowsImprovServer(new WindowsImprovServerOptions
{
    DeviceName = "improv-windows-demo",
    AdapterName = "default",
    AutoAuthorize = false
});

server.CurrentStateChanged += (_, e) => Console.WriteLine($"state => {Convert.ToHexString(e.Value)}");
server.ErrorStateChanged += (_, e) => Console.WriteLine($"error => {Convert.ToHexString(e.Value)}");
server.IdentifyRequested += (_, _) =>
{
    Console.WriteLine("identify requested");
    server.Authorize(true);
    Console.WriteLine("device authorized");
};

server.RpcResultChanged += (_, e) =>
{
    Console.WriteLine($"rpc result => {Convert.ToHexString(e.Payload)}");
    if (ImprovPacketCodec.TryDecodeRpcResult(e.Payload, out var url))
    {
        Console.WriteLine($"redirect url => {url}");
    }
};

Console.Write("Redirect URL: ");
var redirectUrl = Console.ReadLine() ?? string.Empty;

server.ProvisioningRequested += (_, e) =>
{
    Console.WriteLine($"windows demo received wifi ssid={e.Ssid}, password={e.Password}");
    if (string.IsNullOrWhiteSpace(redirectUrl))
    {
        server.FailProvisioning();
        Console.WriteLine("provisioning failed because no redirect URL was configured");
        return;
    }

    var result = server.CompleteProvisioning(redirectUrl);
    Console.WriteLine($"result bytes => {Convert.ToHexString(result)}");
};

server.Start();
Console.WriteLine($"Windows demo advertising started, adapter={server.WindowsOptions.AdapterName}");
Console.WriteLine($"service uuid => {ImprovProtocol.ServiceUuid}");
Console.WriteLine($"current state uuid => {ImprovProtocol.CurrentStateCharacteristicUuid}");
Console.WriteLine($"error state uuid => {ImprovProtocol.ErrorStateCharacteristicUuid}");
Console.WriteLine($"rpc command uuid => {ImprovProtocol.RpcCommandCharacteristicUuid}");
Console.WriteLine($"rpc result uuid => {ImprovProtocol.RpcResultCharacteristicUuid}");
Console.WriteLine($"capabilities uuid => {ImprovProtocol.CapabilitiesCharacteristicUuid}");
Console.WriteLine("Use an Improv-capable provisioning tool to connect and send Wi-Fi credentials.");
Console.WriteLine("Press ENTER to stop.");
Console.ReadLine();
server.Stop();
