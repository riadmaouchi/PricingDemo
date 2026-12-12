import argparse
import json
import statistics
import subprocess
import sys
import time

MEMORY_GROWTH = 1.15
MEMORY_SLACK_MEBIBYTES = 16
CPU_GROWTH = 1.5
CPU_SLACK_CORES = 0.05
FOLLOWED_CONTAINERS = ("market-data-feeder", "pricing-silo", "gateway", "instruments-api", "pricing-parameters-api", "positions-api", "request-history-api", "web")


def node_names() -> list[str]:
    names = subprocess.run(["podman", "ps", "--format", "{{.Names}}"], check=True, capture_output=True, text=True).stdout.split()
    return [name for name in names if name.startswith("pricing-") and name not in ("pricing-lb", "pricing-registry", "pricing-gateway-proxy")]


def sample(nodes: list[str]) -> dict[str, tuple[float, float]]:
    measured: dict[str, tuple[float, float]] = {}
    for node in nodes:
        output = subprocess.run(["podman", "exec", node, "crictl", "stats", "-o", "json"], check=True, capture_output=True, text=True).stdout
        for stat in json.loads(output).get("stats", []):
            name = stat["attributes"]["metadata"]["name"]
            if name in FOLLOWED_CONTAINERS:
                cores = int(stat.get("cpu", {}).get("usageNanoCores", {}).get("value", 0)) / 1e9
                mebibytes = int(stat.get("memory", {}).get("workingSetBytes", {}).get("value", 0)) / 2**20
                previous = measured.get(name, (0.0, 0.0))
                measured[name] = (previous[0] + cores, previous[1] + mebibytes)
    return measured


def footprint(samples: list[dict[str, tuple[float, float]]]) -> dict[str, dict[str, float]]:
    names = sorted({name for each in samples for name in each})
    return {
        name: {
            "cores": round(statistics.mean(each[name][0] for each in samples if name in each), 3),
            "mebibytes": round(statistics.mean(each[name][1] for each in samples if name in each), 1),
        }
        for name in names
    }


def overspent(budget: dict[str, dict[str, float]], measured: dict[str, dict[str, float]]) -> list[str]:
    findings = []
    for name, usage in measured.items():
        if name not in budget:
            findings.append(f"{name}: no footprint budget yet ({usage['mebibytes']} MiB, {usage['cores']} core); record it with --record")
            continue
        memory_ceiling = budget[name]["mebibytes"] * MEMORY_GROWTH + MEMORY_SLACK_MEBIBYTES
        cpu_ceiling = budget[name]["cores"] * CPU_GROWTH + CPU_SLACK_CORES
        if usage["mebibytes"] > memory_ceiling:
            findings.append(f"{name}: {usage['mebibytes']} MiB at rest, budget {budget[name]['mebibytes']} MiB (ceiling {memory_ceiling:.1f})")
        if usage["cores"] > cpu_ceiling:
            findings.append(f"{name}: {usage['cores']} core at rest, budget {budget[name]['cores']} core (ceiling {cpu_ceiling:.3f})")
    for name in sorted(set(budget) - set(measured)):
        findings.append(f"{name}: budgeted but not running")
    return findings


def main() -> int:
    parser = argparse.ArgumentParser(description="Sample the CPU and memory of the platform containers at rest and compare them with the recorded footprint budget")
    parser.add_argument("budget_file")
    parser.add_argument("--samples", type=int, default=12)
    parser.add_argument("--interval", type=float, default=5.0)
    parser.add_argument("--record", action="store_true", help="write the measured footprint as the new budget")
    arguments = parser.parse_args()
    nodes = node_names()
    samples = []
    for index in range(arguments.samples):
        samples.append(sample(nodes))
        if index < arguments.samples - 1:
            time.sleep(arguments.interval)
    measured = footprint(samples)
    print(json.dumps(measured, indent=2, sort_keys=True))
    if arguments.record:
        with open(arguments.budget_file, "w", encoding="utf-8") as opened:
            json.dump(measured, opened, indent=2, sort_keys=True)
            opened.write("\n")
        print(f"footprint budget recorded for {len(measured)} containers")
        return 0
    with open(arguments.budget_file, encoding="utf-8") as opened:
        findings = overspent(json.load(opened), measured)
    for finding in findings:
        print(finding)
    return 1 if findings else 0


if __name__ == "__main__":
    sys.exit(main())
