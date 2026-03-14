use std::ffi::c_void;
use std::slice;

const IMPROV_STATE_AUTHORIZATION_REQUIRED: u8 = 1;
const IMPROV_STATE_AUTHORIZED: u8 = 2;
const IMPROV_STATE_PROVISIONED: u8 = 4;
const IMPROV_ERROR_NO_ERROR: u8 = 0;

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
}

impl Default for ImprovServerHandle {
    fn default() -> Self {
        Self {
            started: false,
            authorized: false,
            callbacks: ImprovCallbackTable::default(),
            user_data: std::ptr::null_mut(),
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
pub extern "C" fn improv_server_start(handle: *mut ImprovServerHandle) -> i32 {
    if handle.is_null() {
        return -1;
    }

    let state = unsafe { &mut *handle };
    if state.started {
        return 0;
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
