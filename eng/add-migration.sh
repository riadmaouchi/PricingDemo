#!/usr/bin/env bash
set -euo pipefail
adapters_project="$1"
migration_name="$2"
dotnet ef migrations add "$migration_name" \
  --project "$adapters_project" \
  --startup-project "$adapters_project" \
  --output-dir Persistence/Migrations
find "$adapters_project/Persistence/Migrations" -name '*.cs' -exec sed -i.bak -E '/^[[:space:]]*\/\/.*$/d' {} \; -exec rm -f {}.bak \;
