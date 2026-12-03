import argparse
import glob
import json
import os
import sys

ALLOWED_GROWTH = 1.10
ALLOWED_SLACK_BYTES = 64


def measured_allocations(results_directory: str) -> dict[str, float]:
    allocations: dict[str, float] = {}
    for report in sorted(glob.glob(os.path.join(results_directory, "**", "*-report*.json"), recursive=True)):
        with open(report, encoding="utf-8") as opened:
            for benchmark in json.load(opened).get("Benchmarks", []):
                memory = benchmark.get("Memory") or {}
                if "BytesAllocatedPerOperation" in memory:
                    allocations[benchmark["FullName"]] = float(memory["BytesAllocatedPerOperation"])
    return allocations


def overspent(budget: dict[str, float], measured: dict[str, float]) -> list[str]:
    findings = []
    for name, allocated in sorted(measured.items()):
        if name not in budget:
            findings.append(f"{name}: no allocation budget yet ({allocated:.0f} B/op); record it with --record")
            continue
        ceiling = budget[name] * ALLOWED_GROWTH + ALLOWED_SLACK_BYTES
        if allocated > ceiling:
            findings.append(f"{name}: allocates {allocated:.0f} B/op, budget {budget[name]:.0f} B/op (ceiling {ceiling:.0f})")
    for name in sorted(set(budget) - set(measured)):
        findings.append(f"{name}: budgeted but not measured; remove it from the budget or run it")
    return findings


def main() -> int:
    parser = argparse.ArgumentParser(description="Fail when a benchmark allocates more than its recorded budget")
    parser.add_argument("results_directory")
    parser.add_argument("budget_file")
    parser.add_argument("--record", action="store_true", help="write the measured allocations as the new budget")
    arguments = parser.parse_args()

    measured = measured_allocations(arguments.results_directory)
    if not measured:
        print(f"no BenchmarkDotNet JSON report under {arguments.results_directory}", file=sys.stderr)
        return 1
    if arguments.record:
        with open(arguments.budget_file, "w", encoding="utf-8") as budget_file:
            json.dump({name: round(allocated) for name, allocated in sorted(measured.items())}, budget_file, indent=2)
            budget_file.write("\n")
        print(f"recorded {len(measured)} allocation budgets")
        return 0

    with open(arguments.budget_file, encoding="utf-8") as budget_file:
        budget = {name: float(allocated) for name, allocated in json.load(budget_file).items()}
    findings = overspent(budget, measured)
    for finding in findings:
        print(finding, file=sys.stderr)
    print(f"{len(measured)} benchmarks within their allocation budget" if not findings else f"{len(findings)} allocation budget finding(s)")
    return 1 if findings else 0


if __name__ == "__main__":
    sys.exit(main())
