import hashlib
import sys
import xml.etree.ElementTree as ElementTree
from pathlib import Path

repository_root = Path(sys.argv[1]).resolve()
runtime_identifier = sys.argv[2]

shared_build_inputs = ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "nuget.config", "global.json"]
ignored_directories = {"bin", "obj", "node_modules", "dist", "coverage", "reports", "test-results", "playwright-report", ".stryker-tmp", "StrykerOutput"}

dotnet_images = [
    ("instruments-api", "instrumentsApi", "src/Instruments/Instruments.Api"),
    ("pricing-parameters-api", "pricingParametersApi", "src/PricingParameters/PricingParameters.Api"),
    ("positions-api", "positionsApi", "src/Positions/Positions.Api"),
    ("request-history-api", "requestHistoryApi", "src/RequestHistory/RequestHistory.Api"),
    ("market-data-feeder", "marketDataFeeder", "src/MarketData/MarketData.Feeder"),
    ("pricing-silo", "pricingSilo", "src/Pricing/Pricing.Silo"),
    ("gateway", "gateway", "src/Gateway/Gateway"),
]
directory_images = [
    ("web", "web", ["web"]),
    ("keycloak", "keycloak", ["deploy/keycloak/Dockerfile", "deploy/keycloak/reconcile-desk-roles.sh"]),
    ("dotnet-profiler", "dotnetProfiler", ["deploy/profiling/Dockerfile"]),
]


def project_file_of(directory: Path) -> Path:
    return next(directory.glob("*.csproj"))


def referenced_project_directories(project_directory: Path, seen: set[Path]) -> set[Path]:
    if project_directory in seen:
        return seen
    seen.add(project_directory)
    project = ElementTree.parse(project_file_of(project_directory))
    for reference in project.iter("ProjectReference"):
        include = reference.get("Include", "").replace("\\", "/")
        referenced_project_directories((project_directory / include).resolve().parent, seen)
    return seen


def files_under(path: Path) -> list[Path]:
    if path.is_file():
        return [path]
    return sorted(
        file for file in path.rglob("*")
        if file.is_file() and not ignored_directories.intersection(file.relative_to(path).parts) and file.name != ".DS_Store"
    )


def fingerprint(paths: list[Path], salt: str) -> str:
    digest = hashlib.sha256(salt.encode())
    for file in sorted(set(paths)):
        digest.update(str(file.relative_to(repository_root)).encode())
        digest.update(b"\0")
        digest.update(file.read_bytes())
        digest.update(b"\0")
    return "c-" + digest.hexdigest()[:16]


for repository, values_key, project in dotnet_images:
    directories = referenced_project_directories((repository_root / project).resolve(), set())
    inputs = [file for directory in directories for file in files_under(directory)]
    inputs += [repository_root / name for name in shared_build_inputs if (repository_root / name).exists()]
    print(repository, values_key, fingerprint(inputs, f"dotnet {runtime_identifier}"))

for repository, values_key, roots in directory_images:
    inputs = [file for root in roots for file in files_under(repository_root / root)]
    print(repository, values_key, fingerprint(inputs, repository))
