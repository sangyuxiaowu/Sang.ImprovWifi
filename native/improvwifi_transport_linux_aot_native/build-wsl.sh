#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/../.." && pwd)"
CRATE_DIR="${REPO_ROOT}/native/improvwifi_transport_linux_aot_native"
AOT_RUNTIME_DIR="${REPO_ROOT}/ImprovWifi.Transport.Linux.Aot/runtimes"
LIB_NAME="libimprovwifi_transport_linux.so"

TARGET_MATRIX=(
  "linux-x64|x86_64-unknown-linux-gnu"
  "linux-arm64|aarch64-unknown-linux-gnu"
  "linux-arm|armv7-unknown-linux-gnueabihf"
)

REQUESTED_RIDS=("$@")

contains_rid() {
  local target_rid="$1"
  if [ ${#REQUESTED_RIDS[@]} -eq 0 ]; then
    return 0
  fi

  for requested in "${REQUESTED_RIDS[@]}"; do
    if [ "${requested}" = "${target_rid}" ]; then
      return 0
    fi
  done

  return 1
}

ensure_cross_linker() {
  local rust_target="$1"
  if [ "${rust_target}" = "aarch64-unknown-linux-gnu" ]; then
    if ! command -v aarch64-linux-gnu-gcc >/dev/null 2>&1; then
      echo "Missing linker: aarch64-linux-gnu-gcc"
      echo "Install with: sudo apt-get install -y gcc-aarch64-linux-gnu"
      exit 2
    fi
  fi

  if [ "${rust_target}" = "armv7-unknown-linux-gnueabihf" ]; then
    if ! command -v arm-linux-gnueabihf-gcc >/dev/null 2>&1; then
      echo "Missing linker: arm-linux-gnueabihf-gcc"
      echo "Install with: sudo apt-get install -y gcc-arm-linux-gnueabihf"
      exit 2
    fi
  fi
}

configure_linker_env() {
  local rust_target="$1"
  unset CARGO_TARGET_AARCH64_UNKNOWN_LINUX_GNU_LINKER
  unset CARGO_TARGET_ARMV7_UNKNOWN_LINUX_GNUEABIHF_LINKER

  if [ "${rust_target}" = "aarch64-unknown-linux-gnu" ]; then
    export CARGO_TARGET_AARCH64_UNKNOWN_LINUX_GNU_LINKER="aarch64-linux-gnu-gcc"
  fi

  if [ "${rust_target}" = "armv7-unknown-linux-gnueabihf" ]; then
    export CARGO_TARGET_ARMV7_UNKNOWN_LINUX_GNUEABIHF_LINKER="arm-linux-gnueabihf-gcc"
  fi
}

for entry in "${TARGET_MATRIX[@]}"; do
  IFS='|' read -r rid rust_target <<<"${entry}"
  if ! contains_rid "${rid}"; then
    continue
  fi

  ensure_cross_linker "${rust_target}"
  configure_linker_env "${rust_target}"

  echo "==> ensure rust target: ${rust_target}"
  rustup target add "${rust_target}"

  echo "==> build ${rust_target}"
  cargo build --manifest-path "${CRATE_DIR}/Cargo.toml" --release --target "${rust_target}"

  src_path="${CRATE_DIR}/target/${rust_target}/release/${LIB_NAME}"
  dst_dir="${AOT_RUNTIME_DIR}/${rid}/native"
  mkdir -p "${dst_dir}"
  cp -f "${src_path}" "${dst_dir}/${LIB_NAME}"
  echo "==> copied ${src_path} -> ${dst_dir}/${LIB_NAME}"
done

echo "Done. Native libraries are staged under ImprovWifi.Transport.Linux.Aot/runtimes/."
