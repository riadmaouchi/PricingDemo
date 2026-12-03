#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
choice="${1:-}"
if [[ "${choice}" != "on" && "${choice}" != "off" ]]; then
  echo "usage: mise run platform:monitoring on|off (currently $(cat "${repository_root}/.local/monitoring" 2>/dev/null || echo off))" >&2
  exit 2
fi

mkdir -p "${repository_root}/.local"
echo "${choice}" > "${repository_root}/.local/monitoring"
echo "Workstation monitoring ${choice}; delivering the platform (images already built are reused)"
PRICING_DELIVERY=update exec "${repository_root}/eng/create-workstation-platform.sh"
