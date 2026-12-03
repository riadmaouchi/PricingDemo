import json
import sys
from pathlib import PurePosixPath

ALL_GROUPS = ["dotnet", "mutation", "desk", "integration", "images", "static"]
EVERY_PROJECT = "*"
SHARED_DOTNET_INPUTS = {"Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "nuget.config", "global.json", "PricingDemo.slnx", "dotnet-tools.json"}
DOTNET_SOURCES = ("src/", "tests/", "benchmarks/", "api/")


def project_of(path: str) -> str | None:
    parts = PurePosixPath(path).parts
    if len(parts) >= 3 and parts[0] == "src":
        return parts[2]
    if len(parts) >= 2 and parts[0] == "tests":
        return parts[1]
    return None


def plan(changed_files: list[str], runs_everything: bool) -> dict:
    if runs_everything or any(path.startswith((".github/", "ci/")) for path in changed_files):
        return {"groups": ALL_GROUPS, "mutatedProjects": EVERY_PROJECT}

    groups: set[str] = set()
    mutated: set[str] = set()
    for path in changed_files:
        if path in SHARED_DOTNET_INPUTS:
            groups |= {"dotnet", "mutation", "integration", "images", "static"}
            mutated.add(EVERY_PROJECT)
        elif path.startswith(DOTNET_SOURCES):
            groups |= {"dotnet", "integration", "images", "static"}
            if (project := project_of(path)) is not None:
                groups.add("mutation")
                mutated.add(project)
        elif path.startswith("web/"):
            groups |= {"desk", "images", "static"}
        elif path.startswith(("deploy/", "eng/")):
            groups |= {"images", "static"}
        else:
            groups.add("static")

    ordered = [group for group in ALL_GROUPS if group in groups]
    return {"groups": ordered, "mutatedProjects": EVERY_PROJECT if EVERY_PROJECT in mutated else ",".join(sorted(mutated))}


def main() -> int:
    runs_everything = len(sys.argv) > 1 and sys.argv[1] == "everything"
    changed = [line.strip() for line in sys.stdin if line.strip()]
    print(json.dumps(plan(changed, runs_everything)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
