#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

report=.local/inspection/report.sarif
mkdir -p "$(dirname "$report")"
dotnet tool restore >/dev/null
dotnet build PricingDemo.slnx --nologo -v quiet
dotnet jb inspectcode PricingDemo.slnx --no-build --severity=WARNING --format=Sarif --output="$report" >/dev/null
python3 eng/code_inspection.py "$report" eng/code-inspection-baseline.json "$@"
