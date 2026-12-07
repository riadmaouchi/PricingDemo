#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

dotnet format PricingDemo.slnx
(cd web && ./node_modules/.bin/biome check --write . && ./node_modules/.bin/knip --no-progress --fix --fix-type exports,types)
mise run code:inspect
