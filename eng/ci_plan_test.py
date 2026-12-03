import json
import subprocess
import sys

from ci_plan import ALL_GROUPS, EVERY_PROJECT, plan


def test_a_scheduled_run_or_a_change_of_the_pipeline_runs_everything():
    assert plan([], runs_everything=True) == {"groups": ALL_GROUPS, "mutatedProjects": EVERY_PROJECT}
    assert plan(["ci/src/index.ts"], runs_everything=False)["groups"] == ALL_GROUPS
    assert plan([".github/workflows/ci.yml"], runs_everything=False)["mutatedProjects"] == EVERY_PROJECT


def test_a_change_of_a_project_mutates_only_that_project_and_its_test_project():
    result = plan(["src/Pricing/Pricing.Entities/OptionChain.cs", "tests/Pricing.Entities.Tests/OptionChainTests.cs"], runs_everything=False)

    assert result == {"groups": ["dotnet", "mutation", "integration", "images", "static"], "mutatedProjects": "Pricing.Entities,Pricing.Entities.Tests"}


def test_shared_build_inputs_mutate_every_project():
    assert plan(["Directory.Packages.props"], runs_everything=False)["mutatedProjects"] == EVERY_PROJECT


def test_the_desk_deployment_and_documentation_run_only_what_they_can_break():
    assert plan(["web/src/App.tsx"], runs_everything=False) == {"groups": ["desk", "images", "static"], "mutatedProjects": ""}
    assert plan(["deploy/helm/pricing-platform/values.yaml"], runs_everything=False)["groups"] == ["images", "static"]
    assert plan(["docs/pitfalls.md", "README.md"], runs_everything=False)["groups"] == ["static"]
    assert plan(["api/positions-api.json"], runs_everything=False)["groups"] == ["dotnet", "integration", "images", "static"]
    assert plan([], runs_everything=False) == {"groups": [], "mutatedProjects": ""}


def test_the_command_reads_changed_files_and_prints_the_plan():
    output = subprocess.run([sys.executable, "ci_plan.py"], input="web/src/App.tsx\n\n", capture_output=True, text=True, check=True).stdout

    assert json.loads(output)["groups"] == ["desk", "images", "static"]
