# improvwifi_transport_linux_aot_native

Rust native backend crate for `ImprovWifi.Transport.Linux.Aot`.

This crate currently provides a stable C ABI skeleton and callback bridge.
The BlueZ/DBus host integration can be implemented incrementally behind the same exported symbols.

## Exported C ABI

- `improv_server_create`
- `improv_server_destroy`
- `improv_server_set_callbacks`
- `improv_server_start`
- `improv_server_stop`
- `improv_server_set_authorized`
- `improv_server_complete_provisioning`
- `improv_server_fail_provisioning`

## Build in WSL2

Install cross linkers first:

```bash
sudo apt-get update
sudo apt-get install -y build-essential gcc-aarch64-linux-gnu gcc-arm-linux-gnueabihf
```

Use the root script:

```bash
bash ./native/improvwifi_transport_linux_aot_native/build-wsl.sh
```

Build only arm32 (recommended for your small board test first):

```bash
bash ./native/improvwifi_transport_linux_aot_native/build-wsl.sh linux-arm
```

It builds and copies `libimprovwifi_transport_linux.so` to:

- `ImprovWifi.Transport.Linux.Aot/runtimes/linux-x64/native/`
- `ImprovWifi.Transport.Linux.Aot/runtimes/linux-arm64/native/`
- `ImprovWifi.Transport.Linux.Aot/runtimes/linux-arm/native/`
