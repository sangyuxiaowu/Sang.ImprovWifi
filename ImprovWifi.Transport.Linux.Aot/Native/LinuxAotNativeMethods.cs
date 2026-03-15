using System.Runtime.InteropServices;

namespace ImprovWifi.Transport.Linux.Aot.Native;

internal static partial class LinuxAotNativeMethods
{
    private const string LibraryName = "improvwifi_transport_linux";

    [StructLayout(LayoutKind.Sequential)]
    internal struct CallbackTable
    {
        public IntPtr OnIdentifyRequested;
        public IntPtr OnProvisioningRequested;
        public IntPtr OnStateChanged;
        public IntPtr OnErrorChanged;
        public IntPtr OnRpcResultReady;
    }

    [LibraryImport(LibraryName, EntryPoint = "improv_server_create")]
    internal static partial IntPtr Create();

    [LibraryImport(LibraryName, EntryPoint = "improv_server_destroy")]
    internal static partial void Destroy(IntPtr handle);

    [LibraryImport(LibraryName, EntryPoint = "improv_server_start")]
    internal static partial int Start(IntPtr handle);

    [LibraryImport(LibraryName, EntryPoint = "improv_server_stop")]
    internal static partial int Stop(IntPtr handle);

    [LibraryImport(LibraryName, EntryPoint = "improv_server_set_callbacks")]
    internal static partial int SetCallbacks(IntPtr handle, in CallbackTable callbacks, IntPtr userData);

    [LibraryImport(LibraryName, EntryPoint = "improv_server_set_authorized")]
    internal static partial int SetAuthorized(IntPtr handle, [MarshalAs(UnmanagedType.I1)] bool authorized);

    [LibraryImport(LibraryName, EntryPoint = "improv_server_set_config")]
    internal static partial int SetConfig(
        IntPtr handle,
        byte[] adapterNameUtf8,
        nuint adapterNameLength,
        byte[] deviceNameUtf8,
        nuint deviceNameLength,
        [MarshalAs(UnmanagedType.I1)] bool discoverable,
        [MarshalAs(UnmanagedType.I1)] bool includeTxPower);

    [LibraryImport(LibraryName, EntryPoint = "improv_server_complete_provisioning")]
    internal static partial int CompleteProvisioning(IntPtr handle, byte[] urlUtf8, nuint urlLength);

    [LibraryImport(LibraryName, EntryPoint = "improv_server_fail_provisioning")]
    internal static partial int FailProvisioning(IntPtr handle, byte errorCode);
}
