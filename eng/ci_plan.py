import json
import sys
from pathlib import PurePosixPath

ALL_GROUPS = ["dotnet", "mutation", "desk", "integration", "images", "static", "benchmarks"]
PIPELINE_GROUPS = [group for group in ALL_GROUPS if group != "benchmarks"]
EVERY_PROJECT = "*"
PIPELINE_CANARY_PROJECT = "Positions.Entities"
DEPENDENCY_FILES = ("packages.lock.json", "package-lock.json", "package.json", "Directory.Packages.props", "nuget.config", "dotnet-tools.json", "mise.toml", "mise.lock")
SHARED_DOTNET_INPUTS = {"Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "nuget.config", "global.json", "PricingDemo.slnx", "dotnet-tools.json"}
DOTNET_SOURCES = ("src/", "tests/", "benchmarks/", "api/")


def project_of(path: str) -> str | None:
    parts = PurePosixPath(path).parts
    if len(parts) >= 3 and parts[0] == "src":
        return parts[2]
    if len(parts) >= 2 and parts[0] == "tests":
        return parts[1]
    return None


def changes_dependencies(path: str) -> bool:
    name = PurePosixPath(path).name
    return name in DEPENDENCY_FILES or name.startswith("Dockerfile") or name.endswith(".csproj")


def plan(changed_files: list[str], runs_everything: bool) -> dict:
    if runs_everything:
        return {"groups": ALL_GROUPS, "mutatedProjects": EVERY_PROJECT, "mutatedFiles": EVERY_PROJECT, "inspectsCode": True, "auditsDependencies": True}
    if any(path.startswith((".github/", "ci/")) for path in changed_files):
        return {"groups": PIPELINE_GROUPS, "mutatedProjects": PIPELINE_CANARY_PROJECT, "mutatedFiles": EVERY_PROJECT, "inspectsCode": True, "auditsDependencies": True}

    groups: set[str] = set()
    mutated: set[str] = set()
    for path in changed_files:
        if path in SHARED_DOTNET_INPUTS or PurePosixPath(path).name == "packages.lock.json":
            groups |= {"dotnet", "mutation", "integration", "images", "static"}
            mutated.add(PIPELINE_CANARY_PROJECT)
        elif path.startswith("benchmarks/"):
            groups |= {"benchmarks", "dotnet", "static"}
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
    every_project = EVERY_PROJECT in mutated
    changed_sources = sorted(path for path in changed_files if path.startswith("src/") and path.endswith(".cs"))
    return {
        "groups": ordered,
        "mutatedProjects": EVERY_PROJECT if every_project else ",".join(sorted(mutated)),
        "mutatedFiles": EVERY_PROJECT if every_project else ",".join(changed_sources),
        "auditsDependencies": any(changes_dependencies(path) for path in changed_files),
        "inspectsCode": any(path.endswith((".cs", ".csproj", ".editorconfig")) or path in SHARED_DOTNET_INPUTS or path == "eng/code-inspection-baseline.json" for path in changed_files),
    }


def main() -> int:
    runs_everything = len(sys.argv) > 1 and sys.argv[1] == "everything"
    changed = [line.strip() for line in sys.stdin if line.strip()]
    print(json.dumps(plan(changed, runs_everything)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
