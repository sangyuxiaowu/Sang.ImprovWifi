use std::ffi::c_void;
use std::collections::HashMap;
use std::slice;
use std::sync::{Arc, Mutex};
use std::thread;
use std::time::{Duration, SystemTime, UNIX_EPOCH};
use zbus::blocking::{Connection, Proxy};
use zbus::zvariant::{ObjectPath, OwnedObjectPath, OwnedValue, Value};

const IMPROV_STATE_AUTHORIZATION_REQUIRED: u8 = 1;
const IMPROV_STATE_AUTHORIZED: u8 = 2;
const IMPROV_STATE_PROVISIONED: u8 = 4;
const IMPROV_ERROR_NO_ERROR: u8 = 0;
const IMPROV_SERVICE_UUID: &str = "00467768-6228-2272-4663-277478268000";
const CURRENT_STATE_UUID: &str = "00467768-6228-2272-4663-277478268001";
const ERROR_STATE_UUID: &str = "00467768-6228-2272-4663-277478268002";
const RPC_COMMAND_UUID: &str = "00467768-6228-2272-4663-277478268003";
const RPC_RESULT_UUID: &str = "00467768-6228-2272-4663-277478268004";
const CAPABILITIES_UUID: &str = "00467768-6228-2272-4663-277478268005";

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
    application_path: String,
    service_path: String,
    characteristic_paths: Vec<String>,
    advertisement_path: String,
    current_state: Arc<Mutex<GattCharacteristicState>>,
    error_state: Arc<Mutex<GattCharacteristicState>>,
    rpc_result: Arc<Mutex<GattCharacteristicState>>,
    capabilities: Arc<Mutex<GattCharacteristicState>>,
}

#[derive(Clone, Copy)]
struct CallbackContext {
    callbacks: ImprovCallbackTable,
    user_data: *mut c_void,
}

unsafe impl Send for CallbackContext {}
unsafe impl Sync for CallbackContext {}

#[derive(Clone)]
struct GattCharacteristicState {
    uuid: String,
    service_path: OwnedObjectPath,
    flags: Vec<String>,
    value: Vec<u8>,
    notifying: bool,
}

#[derive(Clone)]
struct GattService {
    uuid: String,
}

#[derive(Clone)]
struct GattCharacteristic {
    state: Arc<Mutex<GattCharacteristicState>>,
    callback_context: Option<CallbackContext>,
    is_rpc_command: bool,
}

#[derive(Clone)]
struct GattApplication {
    service_path: OwnedObjectPath,
    service_uuid: String,
    characteristics: Vec<(OwnedObjectPath, Arc<Mutex<GattCharacteristicState>>)>,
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

    match BluezRuntime::start(&state.config, state.callbacks, state.user_data) {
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
    if let Some(runtime) = state.bluez.as_ref() {
        runtime.set_error_value(vec![IMPROV_ERROR_NO_ERROR]);
        runtime.set_current_state_value(vec![if authorized { IMPROV_STATE_AUTHORIZED } else { IMPROV_STATE_AUTHORIZATION_REQUIRED }]);
    }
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
    if let Some(runtime) = state.bluez.as_ref() {
        runtime.set_error_value(vec![IMPROV_ERROR_NO_ERROR]);
        runtime.set_current_state_value(vec![IMPROV_STATE_PROVISIONED]);
        runtime.set_rpc_result_value(rpc_payload.clone());
    }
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

    if let Some(runtime) = state.bluez.as_ref() {
        runtime.set_error_value(vec![error_code]);
        runtime.set_current_state_value(vec![IMPROV_STATE_AUTHORIZED]);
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
    fn start(config: &NativeConfig, callbacks: ImprovCallbackTable, user_data: *mut c_void) -> Result<Self, i32> {
        let connection = Connection::system().map_err(|_| -10)?;
        let adapter_path = format!("/org/bluez/{}", sanitize_object_path_segment(&config.adapter_name, "hci0"));
        let base_object_path = format!(
            "/org/sangyuxiaowu/improvwifi/{}",
            sanitize_object_path_segment(&config.adapter_name, "hci0")
        );
        let unique_suffix = unique_suffix();
        let application_path = format!("{}/app_{}", base_object_path, unique_suffix);
        let service_path = format!("{}/service0", application_path);
        let characteristic_paths = vec![
            format!("{}/char0", service_path),
            format!("{}/char1", service_path),
            format!("{}/char2", service_path),
            format!("{}/char3", service_path),
            format!("{}/char4", service_path),
        ];
        let advertisement_path = format!(
            "{}/advertisement0",
            base_object_path
        );

        let service_path_obj = OwnedObjectPath::try_from(service_path.as_str()).map_err(|_| -16)?;
        let app_path_obj = ObjectPath::try_from(application_path.as_str()).map_err(|_| -17)?;
        let ad_path_obj = ObjectPath::try_from(advertisement_path.as_str()).map_err(|_| -18)?;

        let callback_context = CallbackContext { callbacks, user_data };

        let current_state = Arc::new(Mutex::new(GattCharacteristicState {
            uuid: CURRENT_STATE_UUID.to_string(),
            service_path: service_path_obj.clone(),
            flags: vec!["read".to_string(), "notify".to_string()],
            value: vec![IMPROV_STATE_AUTHORIZATION_REQUIRED],
            notifying: false,
        }));
        let error_state = Arc::new(Mutex::new(GattCharacteristicState {
            uuid: ERROR_STATE_UUID.to_string(),
            service_path: service_path_obj.clone(),
            flags: vec!["read".to_string(), "notify".to_string()],
            value: vec![IMPROV_ERROR_NO_ERROR],
            notifying: false,
        }));
        let rpc_command = Arc::new(Mutex::new(GattCharacteristicState {
            uuid: RPC_COMMAND_UUID.to_string(),
            service_path: service_path_obj.clone(),
            flags: vec!["write".to_string(), "write-without-response".to_string()],
            value: Vec::new(),
            notifying: false,
        }));
        let rpc_result = Arc::new(Mutex::new(GattCharacteristicState {
            uuid: RPC_RESULT_UUID.to_string(),
            service_path: service_path_obj.clone(),
            flags: vec!["read".to_string(), "notify".to_string()],
            value: Vec::new(),
            notifying: false,
        }));
        let capabilities = Arc::new(Mutex::new(GattCharacteristicState {
            uuid: CAPABILITIES_UUID.to_string(),
            service_path: service_path_obj.clone(),
            flags: vec!["read".to_string()],
            value: vec![0x01],
            notifying: false,
        }));

        let char0_path_obj = OwnedObjectPath::try_from(characteristic_paths[0].as_str()).map_err(|_| -19)?;
        let char1_path_obj = OwnedObjectPath::try_from(characteristic_paths[1].as_str()).map_err(|_| -19)?;
        let char2_path_obj = OwnedObjectPath::try_from(characteristic_paths[2].as_str()).map_err(|_| -19)?;
        let char3_path_obj = OwnedObjectPath::try_from(characteristic_paths[3].as_str()).map_err(|_| -19)?;
        let char4_path_obj = OwnedObjectPath::try_from(characteristic_paths[4].as_str()).map_err(|_| -19)?;

        let app_object = GattApplication {
            service_path: service_path_obj.clone(),
            service_uuid: IMPROV_SERVICE_UUID.to_string(),
            characteristics: vec![
                (char0_path_obj, current_state.clone()),
                (char1_path_obj, error_state.clone()),
                (char2_path_obj, rpc_command.clone()),
                (char3_path_obj, rpc_result.clone()),
                (char4_path_obj, capabilities.clone()),
            ],
        };
        let service_object = GattService {
            uuid: IMPROV_SERVICE_UUID.to_string(),
        };
        let current_state_object = GattCharacteristic {
            state: current_state.clone(),
            callback_context: None,
            is_rpc_command: false,
        };
        let error_state_object = GattCharacteristic {
            state: error_state.clone(),
            callback_context: None,
            is_rpc_command: false,
        };
        let rpc_command_object = GattCharacteristic {
            state: rpc_command.clone(),
            callback_context: Some(callback_context),
            is_rpc_command: true,
        };
        let rpc_result_object = GattCharacteristic {
            state: rpc_result.clone(),
            callback_context: None,
            is_rpc_command: false,
        };
        let capabilities_object = GattCharacteristic {
            state: capabilities.clone(),
            callback_context: None,
            is_rpc_command: false,
        };

        {
            let adapter_proxy =
                Proxy::new(&connection, "org.bluez", adapter_path.as_str(), "org.bluez.Adapter1")
                    .map_err(|_| -11)?;
            let _ = adapter_proxy.set_property("Powered", &true);
            let _ = adapter_proxy.set_property("Discoverable", &config.discoverable);
            let _ = adapter_proxy.set_property("Alias", &config.device_name.as_str());
        }

        let mut advertisement_attempts: Vec<(String, bool, bool, &'static str)> = Vec::new();
        advertisement_attempts.push((
            config.device_name.clone(),
            config.include_tx_power,
            config.discoverable,
            "default",
        ));
        if config.include_tx_power {
            advertisement_attempts.push((
                config.device_name.clone(),
                false,
                config.discoverable,
                "no-tx-power",
            ));
        }

        let short_name: String = config.device_name.chars().take(8).collect();
        if !short_name.is_empty() && short_name != config.device_name {
            advertisement_attempts.push((short_name.clone(), false, config.discoverable, "short-name"));
        }
        if config.discoverable {
            advertisement_attempts.push((short_name, false, false, "non-discoverable"));
        }
        advertisement_attempts.push((String::new(), false, false, "empty-name"));

        let initial_advertisement = Advertisement {
            local_name: advertisement_attempts[0].0.clone(),
            discoverable: advertisement_attempts[0].2,
            service_uuids: vec![IMPROV_SERVICE_UUID.to_string()],
            include_tx_power: advertisement_attempts[0].1,
        };

        {
            let object_server = connection.object_server();
            object_server.at(application_path.as_str(), app_object).map_err(|_| -12)?;
            object_server.at(service_path.as_str(), service_object).map_err(|_| -12)?;
            object_server
                .at(characteristic_paths[0].as_str(), current_state_object)
                .map_err(|_| -12)?;
            object_server
                .at(characteristic_paths[1].as_str(), error_state_object)
                .map_err(|_| -12)?;
            object_server
                .at(characteristic_paths[2].as_str(), rpc_command_object)
                .map_err(|_| -12)?;
            object_server
                .at(characteristic_paths[3].as_str(), rpc_result_object)
                .map_err(|_| -12)?;
            object_server
                .at(characteristic_paths[4].as_str(), capabilities_object)
                .map_err(|_| -12)?;
            object_server
                .at(advertisement_path.as_str(), initial_advertisement)
                .map_err(|_| -12)?;
        }

        {
            let gatt_proxy = Proxy::new(&connection, "org.bluez", adapter_path.as_str(), "org.bluez.GattManager1")
                .map_err(|_| -13)?;
            let gatt_options: HashMap<String, OwnedValue> = HashMap::new();

            // Best effort: clear stale registration from previous unclean exits.
            let _ = gatt_proxy.call::<_, _, ()>("UnregisterApplication", &(app_path_obj.clone(),));

            gatt_proxy
                .call::<_, _, ()>("RegisterApplication", &(app_path_obj.clone(), gatt_options))
                .map_err(|_| -14)?;
        }

        {
            let manager_proxy = Proxy::new(
                &connection,
                "org.bluez",
                adapter_path.as_str(),
                "org.bluez.LEAdvertisingManager1",
            )
            .map_err(|err| {
                eprintln!("[improv-native] failed to create LEAdvertisingManager1 proxy: {err}");
                -151
            })?;
            if let (Ok(active), Ok(supported)) = (
                manager_proxy.get_property::<u8>("ActiveInstances"),
                manager_proxy.get_property::<u8>("SupportedInstances"),
            ) {
                eprintln!(
                    "[improv-native] LEAdvertisingManager1 ActiveInstances={active}, SupportedInstances={supported}"
                );
            }
            // Best effort: clear stale registration from previous unclean exits.
            let _ = manager_proxy.call::<_, _, ()>("UnregisterAdvertisement", &(ad_path_obj.clone(),));

            let mut registered = false;
            for (index, (local_name, include_tx_power, discoverable, label)) in advertisement_attempts.iter().enumerate() {
                if index > 0 {
                    let _ = connection
                        .object_server()
                        .remove::<Advertisement, _>(advertisement_path.as_str());

                    let fallback_advertisement = Advertisement {
                        local_name: local_name.clone(),
                        discoverable: *discoverable,
                        service_uuids: vec![IMPROV_SERVICE_UUID.to_string()],
                        include_tx_power: *include_tx_power,
                    };
                    connection
                        .object_server()
                        .at(advertisement_path.as_str(), fallback_advertisement)
                        .map_err(|_| -12)?;
                }

                let options: HashMap<String, OwnedValue> = HashMap::new();
                match manager_proxy.call::<_, _, ()>("RegisterAdvertisement", &(ad_path_obj.clone(), options)) {
                    Ok(()) => {
                        if index > 0 {
                            eprintln!(
                                "[improv-native] RegisterAdvertisement succeeded with fallback={label}, local_name='{}', discoverable={}, include_tx_power={}",
                                local_name,
                                discoverable,
                                include_tx_power
                            );
                        }
                        registered = true;
                        break;
                    }
                    Err(err) => {
                        eprintln!(
                            "[improv-native] RegisterAdvertisement attempt '{label}' failed: {err}"
                        );
                        let _ = manager_proxy.call::<_, _, ()>("UnregisterAdvertisement", &(ad_path_obj.clone(),));
                        if index + 1 == advertisement_attempts.len() {
                            // Retry once to mitigate transient org.bluez.Error.InProgress/Busy states.
                            thread::sleep(Duration::from_millis(150));
                            let retry_options: HashMap<String, OwnedValue> = HashMap::new();
                            match manager_proxy
                                .call::<_, _, ()>("RegisterAdvertisement", &(ad_path_obj.clone(), retry_options))
                            {
                                Ok(()) => {
                                    registered = true;
                                }
                                Err(retry_err) => {
                                    eprintln!("[improv-native] RegisterAdvertisement final retry failed: {retry_err}");
                                }
                            }
                        }
                    }
                }
            }

            if !registered {
                eprintln!("[improv-native] all advertisement attempts failed; trying adapter power-cycle recovery");
                if power_cycle_adapter(&connection, adapter_path.as_str()) {
                    let _ = manager_proxy.call::<_, _, ()>("UnregisterAdvertisement", &(ad_path_obj.clone(),));
                    thread::sleep(Duration::from_millis(250));
                    let recovery_options: HashMap<String, OwnedValue> = HashMap::new();
                    if manager_proxy
                        .call::<_, _, ()>("RegisterAdvertisement", &(ad_path_obj.clone(), recovery_options))
                        .is_ok()
                    {
                        eprintln!("[improv-native] RegisterAdvertisement succeeded after adapter power-cycle recovery");
                        registered = true;
                    }
                }
            }

            if !registered {
                return Err(-153);
            }
        }

        Ok(Self {
            connection,
            adapter_path,
            application_path,
            service_path,
            characteristic_paths,
            advertisement_path,
            current_state,
            error_state,
            rpc_result,
            capabilities,
        })
    }

    fn set_current_state_value(&self, value: Vec<u8>) {
        if let Ok(mut state) = self.current_state.lock() {
            state.value = value;
            self.emit_characteristic_value_changed(self.characteristic_paths[0].as_str(), state.value.as_slice());
        }
    }

    fn set_error_value(&self, value: Vec<u8>) {
        if let Ok(mut state) = self.error_state.lock() {
            state.value = value;
            self.emit_characteristic_value_changed(self.characteristic_paths[1].as_str(), state.value.as_slice());
        }
    }

    fn set_rpc_result_value(&self, value: Vec<u8>) {
        if let Ok(mut state) = self.rpc_result.lock() {
            state.value = value;
            self.emit_characteristic_value_changed(self.characteristic_paths[3].as_str(), state.value.as_slice());
        }
    }

    fn emit_characteristic_value_changed(&self, characteristic_path: &str, value: &[u8]) {
        let Ok(path) = ObjectPath::try_from(characteristic_path) else {
            return;
        };

        let mut changed_properties: HashMap<&str, Value<'static>> = HashMap::new();
        changed_properties.insert("Value", Value::from(value.to_vec()));
        let invalidated_properties: Vec<&str> = Vec::new();

        let _ = self.connection.emit_signal(
            None::<&str>,
            path,
            "org.freedesktop.DBus.Properties",
            "PropertiesChanged",
            &(
                "org.bluez.GattCharacteristic1",
                changed_properties,
                invalidated_properties,
            ),
        );
    }

    fn stop(self) {
        if let Ok(gatt_proxy) = Proxy::new(
            &self.connection,
            "org.bluez",
            self.adapter_path.as_str(),
            "org.bluez.GattManager1",
        ) {
            if let Ok(app_path) = ObjectPath::try_from(self.application_path.as_str()) {
                let _ = gatt_proxy.call::<_, _, ()>("UnregisterApplication", &(app_path,));
            }
        }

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

        for characteristic_path in self.characteristic_paths {
            let _ = self
                .connection
                .object_server()
                .remove::<GattCharacteristic, _>(characteristic_path.as_str());
        }
        let _ = self
            .connection
            .object_server()
            .remove::<GattService, _>(self.service_path.as_str());
        let _ = self
            .connection
            .object_server()
            .remove::<GattApplication, _>(self.application_path.as_str());
        let _ = self
            .connection
            .object_server()
            .remove::<Advertisement, _>(self.advertisement_path.as_str());
    }
}

fn unique_suffix() -> String {
    let timestamp = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_else(|_| Duration::from_millis(0))
        .as_millis();
    format!("{:x}", timestamp)
}

fn power_cycle_adapter(connection: &Connection, adapter_path: &str) -> bool {
    let Ok(adapter_proxy) = Proxy::new(connection, "org.bluez", adapter_path, "org.bluez.Adapter1") else {
        eprintln!("[improv-native] adapter power-cycle: failed to create Adapter1 proxy");
        return false;
    };

    let powered_off = adapter_proxy.set_property("Powered", &false).is_ok();
    thread::sleep(Duration::from_millis(250));
    let powered_on = adapter_proxy.set_property("Powered", &true).is_ok();
    thread::sleep(Duration::from_millis(350));

    if !powered_off || !powered_on {
        eprintln!("[improv-native] adapter power-cycle failed, off={powered_off}, on={powered_on}");
        return false;
    }

    true
}

#[zbus::interface(name = "org.freedesktop.DBus.ObjectManager")]
impl GattApplication {
    fn get_managed_objects(&self) -> HashMap<OwnedObjectPath, HashMap<String, HashMap<String, Value<'static>>>> {
        let mut map = HashMap::new();

        let mut service_props = HashMap::new();
        service_props.insert("UUID".to_string(), Value::from(self.service_uuid.clone()));
        service_props.insert("Primary".to_string(), Value::from(true));
        let mut service_ifaces = HashMap::new();
        service_ifaces.insert("org.bluez.GattService1".to_string(), service_props);
        map.insert(self.service_path.clone(), service_ifaces);

        for (path, state) in &self.characteristics {
            if let Ok(locked) = state.lock() {
                let mut props = HashMap::new();
                props.insert("UUID".to_string(), Value::from(locked.uuid.clone()));
                props.insert("Service".to_string(), Value::from(locked.service_path.clone()));
                props.insert("Flags".to_string(), Value::from(locked.flags.clone()));
                props.insert("Value".to_string(), Value::from(locked.value.clone()));
                props.insert("Notifying".to_string(), Value::from(locked.notifying));

                let mut ifaces = HashMap::new();
                ifaces.insert("org.bluez.GattCharacteristic1".to_string(), props);
                map.insert(path.clone(), ifaces);
            }
        }

        map
    }
}

#[zbus::interface(name = "org.bluez.GattService1")]
impl GattService {
    #[zbus(property, name = "UUID")]
    fn uuid(&self) -> &str {
        self.uuid.as_str()
    }

    #[zbus(property, name = "Primary")]
    fn primary(&self) -> bool {
        true
    }
}

#[zbus::interface(name = "org.bluez.GattCharacteristic1")]
impl GattCharacteristic {
    fn read_value(&self, _options: HashMap<String, OwnedValue>) -> Vec<u8> {
        self.state.lock().map(|state| state.value.clone()).unwrap_or_default()
    }

    fn write_value(&self, value: Vec<u8>, _options: HashMap<String, OwnedValue>) {
        if let Ok(mut state) = self.state.lock() {
            state.value = value.clone();
        }

        if self.is_rpc_command {
            if let Some(context) = self.callback_context {
                dispatch_rpc_callbacks(context, value.as_slice());
            }
        }
    }

    fn start_notify(&self) {
        if let Ok(mut state) = self.state.lock() {
            state.notifying = true;
        }
    }

    fn stop_notify(&self) {
        if let Ok(mut state) = self.state.lock() {
            state.notifying = false;
        }
    }

    #[zbus(property, name = "UUID")]
    fn uuid(&self) -> String {
        self.state
            .lock()
            .map(|state| state.uuid.clone())
            .unwrap_or_else(|_| CURRENT_STATE_UUID.to_string())
    }

    #[zbus(property, name = "Service")]
    fn service(&self) -> OwnedObjectPath {
        self.state
            .lock()
            .map(|state| state.service_path.clone())
            .unwrap_or_else(|_| OwnedObjectPath::try_from("/org/bluez/hci0").expect("valid path"))
    }

    #[zbus(property, name = "Flags")]
    fn flags(&self) -> Vec<String> {
        self.state.lock().map(|state| state.flags.clone()).unwrap_or_default()
    }

    #[zbus(property, name = "Value")]
    fn value(&self) -> Vec<u8> {
        self.state.lock().map(|state| state.value.clone()).unwrap_or_default()
    }

    #[zbus(property, name = "Notifying")]
    fn notifying(&self) -> bool {
        self.state.lock().map(|state| state.notifying).unwrap_or(false)
    }
}

fn dispatch_rpc_callbacks(context: CallbackContext, packet: &[u8]) {
    if packet.len() < 2 {
        return;
    }

    let command = packet[0];
    let data_length = packet[1] as usize;
    if packet.len() != data_length + 2 && packet.len() != data_length + 3 {
        return;
    }

    let payload_end = 2 + data_length;
    if payload_end > packet.len() {
        return;
    }

    let payload = &packet[2..payload_end];

    match command {
        0x02 => {
            if let Some(callback) = context.callbacks.on_identify_requested {
                callback(context.user_data);
            }
        }
        0x01 => {
            if let Some(callback) = context.callbacks.on_provisioning_requested {
                if let Some((ssid, password)) = parse_wifi_payload(payload) {
                    callback(
                        context.user_data,
                        ssid.as_ptr(),
                        ssid.len(),
                        password.as_ptr(),
                        password.len(),
                    );
                }
            }
        }
        _ => {}
    }
}

fn parse_wifi_payload(payload: &[u8]) -> Option<(Vec<u8>, Vec<u8>)> {
    if payload.is_empty() {
        return None;
    }

    let ssid_len = payload[0] as usize;
    if payload.len() < 1 + ssid_len + 1 {
        return None;
    }

    let ssid_start = 1;
    let ssid_end = ssid_start + ssid_len;
    let pwd_len = payload[ssid_end] as usize;
    let pwd_start = ssid_end + 1;
    let pwd_end = pwd_start + pwd_len;
    if pwd_end != payload.len() {
        return None;
    }

    Some((payload[ssid_start..ssid_end].to_vec(), payload[pwd_start..pwd_end].to_vec()))
}

struct Advertisement {
    local_name: String,
    discoverable: bool,
    service_uuids: Vec<String>,
    include_tx_power: bool,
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

    #[zbus(property, name = "IncludeTxPower")]
    fn include_tx_power(&self) -> bool {
        self.include_tx_power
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
