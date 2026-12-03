import argparse
import collections
import json
import sys

BLOCKING_LEVELS = {"error", "warning"}


def findings_by_rule(sarif_file: str) -> dict[str, int]:
    with open(sarif_file, encoding="utf-8") as opened:
        report = json.load(opened)
    counts: collections.Counter[str] = collections.Counter()
    for run in report.get("runs", []):
        for result in run.get("results", []):
            if result.get("level", "warning") in BLOCKING_LEVELS:
                counts[result["ruleId"]] += 1
    return dict(sorted(counts.items()))


def regressions(baseline: dict[str, int], found: dict[str, int]) -> list[str]:
    return [
        f"{rule}: {count} finding(s), baseline {baseline.get(rule, 0)}"
        for rule, count in found.items()
        if count > baseline.get(rule, 0)
    ]


def improvements(baseline: dict[str, int], found: dict[str, int]) -> list[str]:
    return [
        f"{rule}: {found.get(rule, 0)} finding(s), baseline {count}; record the lower baseline with --record"
        for rule, count in baseline.items()
        if found.get(rule, 0) < count
    ]


def main() -> int:
    parser = argparse.ArgumentParser(description="Fail when InspectCode finds more warnings of a rule than the recorded baseline")
    parser.add_argument("sarif_file")
    parser.add_argument("baseline_file")
    parser.add_argument("--record", action="store_true", help="write the findings as the new baseline")
    arguments = parser.parse_args()
    found = findings_by_rule(arguments.sarif_file)
    if arguments.record:
        with open(arguments.baseline_file, "w", encoding="utf-8") as opened:
            json.dump(found, opened, indent=2, sort_keys=True)
            opened.write("\n")
        print(f"baseline recorded: {sum(found.values())} finding(s) over {len(found)} rule(s)")
        return 0
    with open(arguments.baseline_file, encoding="utf-8") as opened:
        baseline = json.load(opened)
    worse = regressions(baseline, found)
    for line in worse + improvements(baseline, found):
        print(line)
    if worse:
        return 1
    print(f"code inspection: {sum(found.values())} finding(s), none above the baseline of {sum(baseline.values())}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
