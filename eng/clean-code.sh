#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

dotnet format PricingDemo.slnx
(cd web && npx biome check --write . && npx knip --no-progress --fix --fix-type exports,types)
eng/inspect-code.sh
