#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

baseline_build="${1:?usage: scripts/render-ab.sh <baseline build directory> [candidate build directory]}"
candidate_build="${2:-dist}"
BASELINE_BUILD="$(cd "$baseline_build" && pwd)" CANDIDATE_BUILD="$(cd "$candidate_build" && pwd)" \
  ./node_modules/.bin/playwright test --config playwright.bench.config.ts
