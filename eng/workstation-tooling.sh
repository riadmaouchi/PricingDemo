#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
mise_version="v2026.11.14"
mise_install_directory="${HOME}/.local/bin"
mise_binary="${mise_install_directory}/mise"
state_directory="${XDG_STATE_HOME:-${HOME}/.local/state}/pricing-platform"
shell_profile="${HOME}/.$(basename "${SHELL:-zsh}")rc"
profile_block_start="# >>> pricing-platform mise >>>"
profile_block_end="# <<< pricing-platform mise <<<"

mise_checksum() {
  case "$1" in
    macos-arm64) echo "ad39dddb61236cc546ecbd0294aa3fc72a5ae7f1f8c7e6dc6fd4211f99eb3b79" ;;
    macos-x64) echo "7f38115f28c6cef9d344bc528670d1033d24a9385455013768e78ad6203d9791" ;;
    linux-arm64) echo "7bd3b2d5ffff077a7662ba186c09600e5b40c1eee9df0c264ed67642ce0a8698" ;;
    linux-x64) echo "6fa596291e9758106f761fea4f8e7fac6c3e7ff4714d5c0b9a76e16068db14f6" ;;
    *) return 1 ;;
  esac
}

current_platform() {
  local os architecture
  case "$(uname -s)" in
    Darwin) os="macos" ;;
    Linux) os="linux" ;;
    *) echo "unsupported operating system $(uname -s)" >&2; exit 1 ;;
  esac
  case "$(uname -m)" in
    arm64 | aarch64) architecture="arm64" ;;
    x86_64 | amd64) architecture="x64" ;;
    *) echo "unsupported architecture $(uname -m)" >&2; exit 1 ;;
  esac
  echo "${os}-${architecture}"
}

announce() {
  local step="$1"
  printf '\033[1;34m▶ %s\033[0m\n' "${step}"
}
remember_installed() {
  local tool="$1"
  mkdir -p "${state_directory}"
  touch "${state_directory}/${tool}.installed-by-pricing-platform"
}
installed_by_us() {
  local tool="$1"
  [[ -f "${state_directory}/${tool}.installed-by-pricing-platform" ]]
}
forget_installed() {
  local tool="$1"
  rm -f "${state_directory}/${tool}.installed-by-pricing-platform"
}
sha256_of() {
  local file="$1"
  if command -v sha256sum >/dev/null 2>&1; then sha256sum "${file}" | awk '{print $1}'; else shasum -a 256 "${file}" | awk '{print $1}'; fi
}
mise_command() { if command -v mise >/dev/null 2>&1; then command -v mise; elif [[ -x "${mise_binary}" ]]; then echo "${mise_binary}"; fi; }

install_mise() {
  if [[ -n "$(mise_command)" ]]; then
    announce "mise already present: $("$(mise_command)" --version | head -1)"
    return
  fi
  local platform expected actual download
  platform="$(current_platform)"
  expected="$(mise_checksum "${platform}")"
  download="$(mktemp)"
  announce "Installing mise ${mise_version} (${platform}) into ${mise_install_directory}"
  curl -fsSL --proto '=https' --tlsv1.2 "https://github.com/jdx/mise/releases/download/${mise_version}/mise-${mise_version}-${platform}" -o "${download}"
  actual="$(sha256_of "${download}")"
  if [[ "${actual}" != "${expected}" ]]; then
    rm -f "${download}"
    echo "mise checksum mismatch: expected ${expected}, got ${actual}" >&2
    exit 1
  fi
  mkdir -p "${mise_install_directory}"
  install -m 0755 "${download}" "${mise_binary}"
  rm -f "${download}"
  remember_installed mise
}

activate_mise_in_shell_profile() {
  if grep -qF "${profile_block_start}" "${shell_profile}" 2>/dev/null; then
    return
  fi
  announce "Activating mise in ${shell_profile}"
  printf '\n%s\neval "$(%s activate %s)"\n%s\n' "${profile_block_start}" "$(mise_command)" "$(basename "${SHELL:-zsh}")" "${profile_block_end}" >> "${shell_profile}"
}

is_wsl() { [[ -n "${WSL_DISTRO_NAME:-}" || -e /proc/sys/fs/binfmt_misc/WSLInterop ]]; }
minimum_podman_version="4.9"

check_linux_host() {
  [[ "$(uname -s)" == "Linux" ]] || return 0
  if is_wsl && [[ "${repository_root}" == /mnt/* ]]; then
    echo "The repository is on a Windows drive (${repository_root}): clone it in the WSL file system (for example ~/workspaces), where builds, file watching and image builds are several times faster" >&2
    exit 1
  fi
  if [[ ! -d /run/systemd/system ]]; then
    if is_wsl; then
      announce "Turning systemd on in /etc/wsl.conf (Podman's socket and chrony need it)"
      printf '[boot]\nsystemd=true\n' | sudo tee -a /etc/wsl.conf >/dev/null
      echo "Run 'wsl --shutdown' from Windows, open the distribution again and rerun $0 install" >&2
    else
      echo "systemd is not running: the platform needs the podman.socket unit" >&2
    fi
    exit 1
  fi
}

enable_rootful_podman_socket() {
  [[ "$(uname -s)" == "Linux" ]] || return 0
  local version
  version="$(podman version --format '{{.Client.Version}}' 2>/dev/null || echo 0)"
  if [[ "$(printf '%s\n%s\n' "${minimum_podman_version}" "${version}" | sort -V | head -1)" != "${minimum_podman_version}" ]]; then
    echo "Podman ${version} is older than ${minimum_podman_version}: kind and Cluster API need a newer one" >&2
    exit 1
  fi
  announce "Rootful Podman socket for the platform, readable by the group podman"
  getent group podman >/dev/null || sudo groupadd --system podman
  id -nG "${USER}" | tr ' ' '\n' | grep -qx podman || sudo usermod -aG podman "${USER}"
  sudo mkdir -p /etc/systemd/system/podman.socket.d
  printf '[Socket]\nSocketGroup=podman\nSocketMode=0660\n' | sudo tee /etc/systemd/system/podman.socket.d/pricing-platform.conf >/dev/null
  sudo systemctl daemon-reload
  sudo systemctl enable --now podman.socket
  sudo systemctl restart podman.socket
  if ! command -v chronyc >/dev/null 2>&1 && command -v apt-get >/dev/null 2>&1; then
    announce "Installing chrony (the platform resynchronises the clock after a sleep)"
    sudo apt-get install -y -qq chrony
  fi
}

windows_profile_directory() {
  wslpath "$(cmd.exe /c 'echo %UserProfile%' 2>/dev/null | tr -d '\r')"
}

configure_wsl_on_windows() {
  is_wsl || return 0
  local wslconfig
  wslconfig="$(windows_profile_directory)/.wslconfig"
  if [[ ! -f "${wslconfig}" ]]; then
    announce "Writing ${wslconfig}: 12 GB of memory, mirrored networking, a sparse disk and gradual memory reclaim"
    printf '[wsl2]\nmemory=12GB\nprocessors=8\nnetworkingMode=mirrored\n\n[experimental]\nsparseVhd=true\nautoMemoryReclaim=gradual\n' > "${wslconfig}"
    echo "Run 'wsl --shutdown' from Windows so WSL starts with it, then reopen the distribution" >&2
  elif ! grep -q '^networkingMode=mirrored' "${wslconfig}"; then
    echo "${wslconfig} has no networkingMode=mirrored under [wsl2]: the Windows browser cannot reach the desk on localhost until it does" >&2
  fi
}

trust_development_certificate_on_windows() {
  is_wsl || return 0
  local export_directory
  export_directory="$(mktemp -d)"
  announce "Trusting the development certificate of the desk in the Windows user store"
  (cd "${repository_root}" && "$(mise_command)" exec -- dotnet dev-certs https --export-path "${export_directory}/desk.crt" --format Pem --no-password >/dev/null)
  certutil.exe -user -addstore -f Root "$(wslpath -w "${export_directory}/desk.crt")" >/dev/null
  rm -rf "${export_directory}"
}

install_podman() {
  if command -v podman >/dev/null 2>&1; then
    announce "Podman already present: $(podman version --format '{{.Client.Version}}' 2>/dev/null || podman --version)"
    return
  fi
  if [[ "$(uname -s)" == "Darwin" ]] && command -v brew >/dev/null 2>&1; then
    announce "Installing Podman with Homebrew"
    brew install podman
    remember_installed podman
  elif command -v apt-get >/dev/null 2>&1; then
    announce "Installing Podman with apt"
    sudo apt-get update -qq && sudo apt-get install -y -qq podman
    remember_installed podman
  elif command -v dnf >/dev/null 2>&1; then
    announce "Installing Podman with dnf"
    sudo dnf install -y -q podman
    remember_installed podman
  else
    echo "Install Podman from https://podman.io/docs/installation then rerun $0 install" >&2
    exit 1
  fi
}

install_project_tools() {
  local mise
  mise="$(mise_command)"
  announce "Installing the pinned project tools declared in mise.toml"
  (cd "${repository_root}" && "${mise}" trust --quiet && "${mise}" install --yes)
  if [[ ! -s "${repository_root}/mise.lock" ]]; then
    (cd "${repository_root}" && "${mise}" lock)
  fi
}

uninstall_platform() {
  if command -v podman >/dev/null 2>&1 && podman machine inspect "${PRICING_PODMAN_MACHINE:-pricing}" >/dev/null 2>&1; then
    announce "Removing the platform Podman machine and everything it runs"
    (cd "${repository_root}" && "$(mise_command)" exec -- node eng/destroyWorkstationPlatformCommand.ts)
  fi
}

uninstall_project_tools() {
  local mise
  mise="$(mise_command)"
  [[ -n "${mise}" ]] || return 0
  announce "Removing the project tools installed by mise"
  (cd "${repository_root}" && "${mise}" uninstall --all kind clusterctl kubectl helm helmfile oras dotnet node 2>/dev/null || true)
  "${mise}" trust --untrust --quiet "${repository_root}" 2>/dev/null || true
}

uninstall_mise() {
  if grep -qF "${profile_block_start}" "${shell_profile}" 2>/dev/null; then
    announce "Removing mise activation from ${shell_profile}"
    sed -i.pricing-platform.bak "/${profile_block_start//\//\\/}/,/${profile_block_end//\//\\/}/d" "${shell_profile}"
    rm -f "${shell_profile}.pricing-platform.bak"
  fi
  if installed_by_us mise; then
    announce "Removing mise and its data"
    "${mise_binary}" implode --yes 2>/dev/null || rm -f "${mise_binary}"
    forget_installed mise
  fi
}

uninstall_podman() {
  if installed_by_us podman; then
    announce "Removing Podman"
    if command -v brew >/dev/null 2>&1; then brew uninstall podman
    elif command -v apt-get >/dev/null 2>&1; then sudo apt-get remove -y -qq podman
    elif command -v dnf >/dev/null 2>&1; then sudo dnf remove -y -q podman
    fi
    forget_installed podman
  fi
}

report_tool() {
  local name="$1" version="$2" owner
  owner="already on the workstation"
  installed_by_us "${name}" && owner="installed by pricing-platform"
  [[ -z "${version}" ]] && version="absent" && owner="-"
  printf '  %-10s %-28s %s\n' "${name}" "${version}" "${owner}"
}

status() {
  local mise
  mise="$(mise_command)"
  report_tool mise "$([[ -n "${mise}" ]] && "${mise}" --version | awk '{print $1}')"
  report_tool podman "$(command -v podman >/dev/null 2>&1 && podman --version | awk '{print $3}')"
  if [[ -n "${mise}" ]]; then
    (cd "${repository_root}" && "${mise}" ls --current 2>/dev/null | sed 's/^/  /') || true
  fi
  if command -v podman >/dev/null 2>&1 && podman machine inspect "${PRICING_PODMAN_MACHINE:-pricing}" >/dev/null 2>&1; then
    printf '  %-10s %s\n' "machine" "$(podman machine inspect "${PRICING_PODMAN_MACHINE:-pricing}" --format '{{.Name}} {{.State}}')"
  fi
  if [[ "$(uname -s)" == "Linux" ]]; then
    printf '  %-10s %s\n' "host" "$(is_wsl && echo "WSL ${WSL_DISTRO_NAME:-}" || echo Linux), $(free -g | awk '/^Mem:/ {print $2}') GB of memory, $(df -BG --output=avail "${repository_root}" | tail -1 | tr -d ' ') free"
    printf '  %-10s %s\n' "socket" "podman.socket $(systemctl is-active podman.socket 2>/dev/null || echo absent)"
  fi
}

case "${1:-}" in
  install)
    check_linux_host
    install_mise
    activate_mise_in_shell_profile
    install_podman
    enable_rootful_podman_socket
    configure_wsl_on_windows
    install_project_tools
    trust_development_certificate_on_windows
    announce "Workstation ready: open a new shell, then run 'mise run platform:create'"
    ;;
  uninstall)
    uninstall_platform
    uninstall_project_tools
    uninstall_mise
    uninstall_podman
    rmdir "${state_directory}" 2>/dev/null || true
    announce "Workstation tooling of the pricing platform removed"
    ;;
  status) status ;;
  *) echo "usage: $0 install|uninstall|status" >&2; exit 2 ;;
esac
