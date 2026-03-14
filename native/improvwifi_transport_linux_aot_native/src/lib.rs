use std::ffi::c_void;
use std::collections::HashMap;
use std::slice;
use zbus::blocking::{Connection, Proxy};
use zbus::zvariant::{ObjectPath, OwnedValue};

const IMPROV_STATE_AUTHORIZATION_REQUIRED: u8 = 1;
const IMPROV_STATE_AUTHORIZED: u8 = 2;
const IMPROV_STATE_PROVISIONED: u8 = 4;
const IMPROV_ERROR_NO_ERROR: u8 = 0;
const IMPROV_SERVICE_UUID: &str = "00467768-6228-2272-4663-277478268000";

#[repr(C)]
#[derive(Clone, Copy, Default)]
pub struct ImprovCallbackTable {
    pub on_identify_requested: Option<extern "C" fn(user_data: *mut c_void)>,
    pub on_provisioning_requested: Option<
        extern "C" fn(
            user_data: *mut c_void,
            ssid: *const u8,
            ssid_length: usize,
            password: *const u8,
            password_length: usize,
        ),
    >,
    pub on_state_changed: Option<extern "C" fn(user_data: *mut c_void, state: u8)>,
    pub on_error_changed: Option<extern "C" fn(user_data: *mut c_void, error_code: u8)>,
    pub on_rpc_result_ready:
        Option<extern "C" fn(user_data: *mut c_void, payload: *const u8, payload_length: usize)>,
}

pub struct ImprovServerHandle {
    started: bool,
    authorized: bool,
    callbacks: ImprovCallbackTable,
    user_data: *mut c_void,
    config: NativeConfig,
    bluez: Option<BluezRuntime>,
}

#[derive(Clone)]
struct NativeConfig {
    adapter_name: String,
    device_name: String,
    discoverable: bool,
    include_tx_power: bool,
}

impl Default for NativeConfig {
    fn default() -> Self {
        Self {
            adapter_name: "hci0".to_string(),
            device_name: "improv-aot".to_string(),
            discoverable: true,
            include_tx_power: true,
        }
    }
}

struct BluezRuntime {
    connection: Connection,
    adapter_path: String,
    advertisement_path: String,
}

impl Default for ImprovServerHandle {
    fn default() -> Self {
        Self {
            started: false,
            authorized: false,
            callbacks: ImprovCallbackTable::default(),
            user_data: std::ptr::null_mut(),
            config: NativeConfig::default(),
            bluez: None,
        }
    }
}

#[no_mangle]
pub extern "C" fn improv_server_create() -> *mut ImprovServerHandle {
    Box::into_raw(Box::new(ImprovServerHandle::default()))
}

#[no_mangle]
pub extern "C" fn improv_server_destroy(handle: *mut ImprovServerHandle) {
    if handle.is_null() {
        return;
    }

    unsafe {
        drop(Box::from_raw(handle));
    }
}

#[no_mangle]
pub extern "C" fn improv_server_set_callbacks(
    handle: *mut ImprovServerHandle,
    callbacks: *const ImprovCallbackTable,
    user_data: *mut c_void,
) -> i32 {
    if handle.is_null() || callbacks.is_null() {
        return -1;
    }

    let state = unsafe { &mut *handle };
    state.callbacks = unsafe { *callbacks };
    state.user_data = user_data;
    0
}

#[no_mangle]
pub extern "C" fn improv_server_set_config(
    handle: *mut ImprovServerHandle,
    adapter_name: *const u8,
    adapter_name_length: usize,
    device_name: *const u8,
    device_name_length: usize,
    discoverable: bool,
    include_tx_power: bool,
) -> i32 {
    if handle.is_null() {
        return -1;
    }

    let state = unsafe { &mut *handle };
    let adapter = decode_utf8(adapter_name, adapter_name_length).unwrap_or_else(|| "hci0".to_string());
    let device = decode_utf8(device_name, device_name_length).unwrap_or_else(|| "improv-aot".to_string());

    state.config.adapter_name = if adapter.trim().is_empty() { "hci0".to_string() } else { adapter };
    state.config.device_name = if device.trim().is_empty() { "improv-aot".to_string() } else { device };
    state.config.discoverable = discoverable;
    state.config.include_tx_power = include_tx_power;

    0
}

#[no_mangle]
pub extern "C" fn improv_server_start(handle: *mut ImprovServerHandle) -> i32 {
    if handle.is_null() {
        return -1;
    }

    let state = unsafe { &mut *handle };
    if state.started {
        return 0;
    }

    match BluezRuntime::start(&state.config) {
        Ok(runtime) => state.bluez = Some(runtime),
        Err(code) => return code,
    }

    state.started = true;
    fire_state_changed(state, IMPROV_STATE_AUTHORIZATION_REQUIRED);
    fire_error_changed(state, IMPROV_ERROR_NO_ERROR);
    0
}

#[no_mangle]
pub extern "C" fn improv_server_stop(handle: *mut ImprovServerHandle) -> i32 {
    if handle.is_null() {
        return -1;
    }

    let state = unsafe { &mut *handle };
    if !state.started {
        return 0;
    }

    if let Some(runtime) = state.bluez.take() {
        runtime.stop();
    }

    state.started = false;
    state.authorized = false;
    0
}

#[no_mangle]
pub extern "C" fn improv_server_set_authorized(handle: *mut ImprovServerHandle, authorized: bool) -> i32 {
    if handle.is_null() {
        return -1;
    }

    let state = unsafe { &mut *handle };
    if !state.started {
        return -2;
    }

    state.authorized = authorized;
    fire_error_changed(state, IMPROV_ERROR_NO_ERROR);

    if authorized {
        fire_state_changed(state, IMPROV_STATE_AUTHORIZED);
    } else {
        fire_state_changed(state, IMPROV_STATE_AUTHORIZATION_REQUIRED);
    }

    0
}

#[no_mangle]
pub extern "C" fn improv_server_complete_provisioning(
    handle: *mut ImprovServerHandle,
    url: *const u8,
    url_length: usize,
) -> i32 {
    if handle.is_null() {
        return -1;
    }

    let state = unsafe { &mut *handle };
    if !state.started {
        return -2;
    }

    if url.is_null() && url_length > 0 {
        return -3;
    }

    let url_bytes = if url_length == 0 {
        &[]
    } else {
        unsafe { slice::from_raw_parts(url, url_length) }
    };

    let rpc_payload = build_rpc_result_payload(url_bytes);
    fire_error_changed(state, IMPROV_ERROR_NO_ERROR);
    fire_state_changed(state, IMPROV_STATE_PROVISIONED);
    fire_rpc_result_ready(state, &rpc_payload);

    0
}

#[no_mangle]
pub extern "C" fn improv_server_fail_provisioning(handle: *mut ImprovServerHandle, error_code: u8) -> i32 {
    if handle.is_null() {
        return -1;
    }

    let state = unsafe { &mut *handle };
    if !state.started {
        return -2;
    }

    fire_error_changed(state, error_code);
    fire_state_changed(state, IMPROV_STATE_AUTHORIZED);
    0
}

fn build_rpc_result_payload(url: &[u8]) -> Vec<u8> {
    let data_length = url.len() + 1;
    let mut payload = vec![0u8; url.len() + 4];
    payload[0] = 0x00;
    payload[1] = data_length as u8;
    payload[2] = url.len() as u8;
    payload[3..(3 + url.len())].copy_from_slice(url);
    let checksum_value = checksum(&payload[1..payload.len() - 1]);
    let last_index = payload.len() - 1;
    payload[last_index] = checksum_value;
    payload
}

fn checksum(data: &[u8]) -> u8 {
    data.iter().fold(0u8, |acc, value| acc.wrapping_add(*value))
}

fn fire_state_changed(state: &ImprovServerHandle, value: u8) {
    if let Some(callback) = state.callbacks.on_state_changed {
        callback(state.user_data, value);
    }
}

fn fire_error_changed(state: &ImprovServerHandle, value: u8) {
    if let Some(callback) = state.callbacks.on_error_changed {
        callback(state.user_data, value);
    }
}

fn fire_rpc_result_ready(state: &ImprovServerHandle, payload: &[u8]) {
    if let Some(callback) = state.callbacks.on_rpc_result_ready {
        callback(state.user_data, payload.as_ptr(), payload.len());
    }
}

impl BluezRuntime {
    fn start(config: &NativeConfig) -> Result<Self, i32> {
        let connection = Connection::system().map_err(|_| -10)?;
        let adapter_path = format!("/org/bluez/{}", sanitize_object_path_segment(&config.adapter_name, "hci0"));
        let advertisement_path = format!(
            "/org/sangyuxiaowu/improvwifi/{}/advertisement0",
            sanitize_object_path_segment(&config.adapter_name, "hci0")
        );

        {
            let adapter_proxy =
                Proxy::new(&connection, "org.bluez", adapter_path.as_str(), "org.bluez.Adapter1")
                    .map_err(|_| -11)?;
            let _ = adapter_proxy.set_property("Powered", &true);
            let _ = adapter_proxy.set_property("Discoverable", &config.discoverable);
            let _ = adapter_proxy.set_property("Alias", &config.device_name.as_str());
        }

        let mut service_uuids = vec![IMPROV_SERVICE_UUID.to_string()];
        let includes = if config.include_tx_power {
            vec!["tx-power".to_string()]
        } else {
            Vec::new()
        };

        let advertisement = Advertisement {
            local_name: config.device_name.clone(),
            discoverable: config.discoverable,
            service_uuids: std::mem::take(&mut service_uuids),
            includes,
        };

        connection
            .object_server()
            .at(advertisement_path.as_str(), advertisement)
            .map_err(|_| -12)?;

        {
            let manager_proxy = Proxy::new(
                &connection,
                "org.bluez",
                adapter_path.as_str(),
                "org.bluez.LEAdvertisingManager1",
            )
            .map_err(|_| -13)?;
            let options: HashMap<String, OwnedValue> = HashMap::new();
            let ad_path = ObjectPath::try_from(advertisement_path.as_str()).map_err(|_| -14)?;

            // Best effort: clear stale registration from previous unclean exits.
            let _ = manager_proxy.call::<_, _, ()>("UnregisterAdvertisement", &(ad_path.clone(),));

            manager_proxy
                .call::<_, _, ()>("RegisterAdvertisement", &(ad_path, options))
                .map_err(|_| -15)?;
        }

        Ok(Self {
            connection,
            adapter_path,
            advertisement_path,
        })
    }

    fn stop(self) {
        if let Ok(manager_proxy) = Proxy::new(
            &self.connection,
            "org.bluez",
            self.adapter_path.as_str(),
            "org.bluez.LEAdvertisingManager1",
        ) {
            if let Ok(ad_path) = ObjectPath::try_from(self.advertisement_path.as_str()) {
                let _ = manager_proxy.call::<_, _, ()>("UnregisterAdvertisement", &(ad_path,));
            }
        }

        let _ = self
            .connection
            .object_server()
            .remove::<Advertisement, _>(self.advertisement_path.as_str());
    }
}

struct Advertisement {
    local_name: String,
    discoverable: bool,
    service_uuids: Vec<String>,
    includes: Vec<String>,
}

#[zbus::interface(name = "org.bluez.LEAdvertisement1")]
impl Advertisement {
    fn release(&self) {}

    #[zbus(property, name = "Type")]
    fn ad_type(&self) -> &str {
        "peripheral"
    }

    #[zbus(property, name = "ServiceUUIDs")]
    fn service_uuids(&self) -> Vec<String> {
        self.service_uuids.clone()
    }

    #[zbus(property, name = "LocalName")]
    fn local_name(&self) -> &str {
        self.local_name.as_str()
    }

    #[zbus(property, name = "Discoverable")]
    fn discoverable(&self) -> bool {
        self.discoverable
    }

    #[zbus(property, name = "Includes")]
    fn includes(&self) -> Vec<String> {
        self.includes.clone()
    }
}

fn decode_utf8(pointer: *const u8, length: usize) -> Option<String> {
    if pointer.is_null() {
        return None;
    }

    if length == 0 {
        return Some(String::new());
    }

    let bytes = unsafe { slice::from_raw_parts(pointer, length) };
    std::str::from_utf8(bytes).ok().map(|value| value.to_string())
}

fn sanitize_object_path_segment(value: &str, fallback: &str) -> String {
    let sanitized: String = value
        .chars()
        .map(|ch| if ch.is_ascii_alphanumeric() { ch } else { '_' })
        .collect();

    if sanitized.trim().is_empty() {
        fallback.to_string()
    } else {
        sanitized
    }
}
