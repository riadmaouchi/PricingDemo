import json
import sys
from pathlib import Path, PurePosixPath

ALL_GROUPS = ["dotnet", "quality", "concurrency", "mutation", "desk", "integration", "images", "deployment", "contracts", "static", "benchmarks"]
INTEGRATION_TEST_SUFFIXES = (".IntegrationTests", ".ContractTests")
MUTATED_PROJECTS = {
    name
    for target in json.loads((Path(__file__).resolve().parent.parent / "ci" / "mutation-targets.json").read_text())
    for name in (target["project"].removesuffix(".csproj"), target["testProject"].split("/")[-1])
}
EXPLORED_PROJECTS = {
    assembly.removesuffix(".dll")
    for assembly in json.loads((Path(__file__).resolve().parent.parent / "tests" / "Concurrency.Tests" / "rewrite.coyote.json").read_text())["Assemblies"]
} | {"Concurrency.Tests"}
ANALYSED_CODE = ("src/", "tests/", "benchmarks/", "api/", "web/", "ci/", "deploy/", "eng/")
DESK_IMAGE_INPUTS = ("web/Dockerfile", "web/nginx.conf", "web/package.json", "web/package-lock.json")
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
        project = project_of(path)
        if path in SHARED_DOTNET_INPUTS or PurePosixPath(path).name == "packages.lock.json":
            groups |= {"dotnet", "concurrency", "mutation", "integration", "images", "contracts", "static"}
            mutated.add(PIPELINE_CANARY_PROJECT)
        elif path.startswith("benchmarks/"):
            groups |= {"benchmarks", "dotnet", "contracts"}
        elif path.startswith("tests/") and project is not None and project.endswith(INTEGRATION_TEST_SUFFIXES):
            groups |= {"integration", "contracts", "static"}
        elif path.startswith("tests/"):
            groups |= {"dotnet", "contracts", "static"}
            if project in MUTATED_PROJECTS:
                groups.add("mutation")
                mutated.add(project)
        elif path.startswith(DOTNET_SOURCES):
            groups |= {"dotnet", "integration", "contracts", "static"}
            if changes_dependencies(path):
                groups.add("images")
            if project in MUTATED_PROJECTS:
                groups.add("mutation")
                mutated.add(project)
        elif path.startswith("web/"):
            groups |= {"desk", "static"}
            if path in DESK_IMAGE_INPUTS:
                groups.add("images")
        elif path.startswith(("deploy/", "eng/")):
            groups |= {"deployment", "static"}
            if changes_dependencies(path):
                groups.add("images")
        else:
            groups.add("static")

    if any(path.startswith(ANALYSED_CODE) or path in SHARED_DOTNET_INPUTS for path in changed_files):
        groups.add("quality")
    if any(project_of(path) in EXPLORED_PROJECTS for path in changed_files):
        groups.add("concurrency")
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


def after_merge(planned: dict, changed_files: list[str]) -> dict:
    builds_images = any(path.startswith(("src/", "web/")) for path in changed_files)
    groups = {group for group in planned["groups"] if group != "mutation"} | ({"images"} if builds_images else set())
    return {**planned, "groups": [group for group in ALL_GROUPS if group in groups], "mutatesDesk": False}


def main() -> int:
    runs_everything = len(sys.argv) > 1 and sys.argv[1] == "everything"
    merged = len(sys.argv) > 2 and sys.argv[2] == "merged"
    changed = [line.strip() for line in sys.stdin if line.strip()]
    planned = {**plan(changed, runs_everything), "mutatesDesk": True}
    print(json.dumps(after_merge(planned, changed) if merged and not runs_everything else planned))
    return 0


if __name__ == "__main__":
    sys.exit(main())
