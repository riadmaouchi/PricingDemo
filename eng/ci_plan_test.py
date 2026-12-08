import json
import subprocess
import sys

from ci_plan import after_merge, ALL_GROUPS, EVERY_PROJECT, PIPELINE_CANARY_PROJECT, PIPELINE_GROUPS, plan


def test_a_scheduled_run_or_a_change_of_the_pipeline_runs_everything():
    assert plan([], runs_everything=True) == {"groups": ALL_GROUPS, "mutatedProjects": EVERY_PROJECT, "mutatedFiles": EVERY_PROJECT, "inspectsCode": True, "auditsDependencies": True}
    assert plan(["ci/src/index.ts"], runs_everything=False)["groups"] == PIPELINE_GROUPS
    assert "benchmarks" not in PIPELINE_GROUPS and "benchmarks" in ALL_GROUPS


def test_a_change_of_a_project_mutates_only_that_project_and_its_test_project():
    result = plan(["src/Pricing/Pricing.Entities/OptionChain.cs", "tests/Pricing.Entities.Tests/OptionChainTests.cs"], runs_everything=False)

    assert result == {
        "groups": ["dotnet", "quality", "mutation", "integration", "contracts", "static"],
        "mutatedProjects": "Pricing.Entities,Pricing.Entities.Tests",
        "mutatedFiles": "src/Pricing/Pricing.Entities/OptionChain.cs",
        "inspectsCode": True,
        "auditsDependencies": False,
    }


def test_a_dependency_upgrade_mutates_one_canary_project_since_no_source_changed():
    shared = plan(["Directory.Packages.props"], runs_everything=False)
    assert (shared["mutatedProjects"], shared["mutatedFiles"], shared["inspectsCode"]) == (PIPELINE_CANARY_PROJECT, "", True)
    locks = plan(["Directory.Packages.props", "src/Gateway/Gateway/packages.lock.json", "tests/Gateway.Tests/packages.lock.json"], runs_everything=False)
    assert (locks["mutatedProjects"], locks["auditsDependencies"]) == (PIPELINE_CANARY_PROJECT, True)


def test_the_desk_deployment_and_documentation_run_only_what_they_can_break():
    assert plan(["web/src/App.tsx"], runs_everything=False) == {"groups": ["quality", "desk", "static"], "mutatedProjects": "", "mutatedFiles": "", "inspectsCode": False, "auditsDependencies": False}
    assert plan(["web/nginx.conf"], runs_everything=False)["groups"] == ["quality", "desk", "images", "static"]
    assert plan(["deploy/helm/pricing-platform/values.yaml"], runs_everything=False)["groups"] == ["quality", "deployment", "static"]
    assert plan(["docs/pitfalls.md", "README.md"], runs_everything=False)["groups"] == ["static"]
    assert plan(["api/positions-api.json"], runs_everything=False)["groups"] == ["dotnet", "quality", "integration", "contracts", "static"]
    assert plan([], runs_everything=False) == {"groups": [], "mutatedProjects": "", "mutatedFiles": "", "inspectsCode": False, "auditsDependencies": False}


def test_the_command_reads_changed_files_and_prints_the_plan():
    output = subprocess.run([sys.executable, "ci_plan.py"], input="web/src/App.tsx\n\n", capture_output=True, text=True, check=True).stdout

    assert json.loads(output)["groups"] == ["quality", "desk", "static"]


def test_inspect_code_runs_only_when_csharp_or_its_rules_change():
    assert plan(["docs/pitfalls.md"], runs_everything=False)["inspectsCode"] is False
    assert plan(["deploy/helm/pricing-platform/values.yaml"], runs_everything=False)["inspectsCode"] is False
    assert plan(["src/Gateway/Gateway/Gateway.csproj"], runs_everything=False)["inspectsCode"] is True
    assert plan([".editorconfig"], runs_everything=False)["inspectsCode"] is True
    assert plan(["eng/code-inspection-baseline.json"], runs_everything=False)["inspectsCode"] is True


def test_only_changed_sources_are_mutated_and_a_test_change_alone_mutates_no_file_filter():
    tests_only = plan(["tests/Pricing.Entities.Tests/OptionChainTests.cs"], runs_everything=False)

    assert (tests_only["mutatedProjects"], tests_only["mutatedFiles"]) == ("Pricing.Entities.Tests", "")
    assert plan(["src/Pricing/Pricing.Entities/Pricing.Entities.csproj"], runs_everything=False)["mutatedFiles"] == ""


def test_benchmarks_run_weekly_or_when_they_or_their_budget_change():
    assert "benchmarks" not in plan(["src/Pricing/Pricing.Entities/OptionChain.cs"], runs_everything=False)["groups"]
    assert plan(["benchmarks/allocation-budget.json"], runs_everything=False)["groups"] == ["dotnet", "quality", "contracts", "benchmarks"]
    assert "benchmarks" in plan([], runs_everything=True)["groups"]


def test_a_pipeline_change_mutates_one_canary_project_instead_of_the_whole_solution():
    pipeline = plan([".github/workflows/ci.yml"], runs_everything=False)

    assert (pipeline["mutatedProjects"], pipeline["auditsDependencies"]) == (PIPELINE_CANARY_PROJECT, True)


def test_advisories_gate_only_the_changes_that_touch_dependencies_or_images():
    assert plan(["src/Pricing/Pricing.Entities/OptionChain.cs"], runs_everything=False)["auditsDependencies"] is False
    for path in ["web/package-lock.json", "src/Gateway/Gateway/packages.lock.json", "Directory.Packages.props", "deploy/keycloak/Dockerfile", "src/Gateway/Gateway/Gateway.csproj", "mise.lock"]:
        assert plan([path], runs_everything=False)["auditsDependencies"] is True, path


def test_a_merged_change_is_not_mutated_again_since_its_pull_request_proved_it():
    planned = {**plan(["src/Pricing/Pricing.Entities/OptionChain.cs", "web/src/App.tsx"], runs_everything=False), "mutatesDesk": True}

    merged = after_merge(planned, ["src/Pricing/Pricing.Entities/OptionChain.cs", "web/src/App.tsx"])

    assert "mutation" in planned["groups"] and "mutation" not in merged["groups"]
    assert merged["mutatesDesk"] is False


def test_a_pull_request_builds_images_only_when_their_recipe_changes_and_main_builds_them_after_every_merge():
    source = plan(["src/Gateway/Gateway/Program.cs"], runs_everything=False)
    assert "images" not in source["groups"]
    assert "images" in plan(["src/Gateway/Gateway/Gateway.csproj"], runs_everything=False)["groups"]
    assert "images" in plan(["deploy/keycloak/Dockerfile"], runs_everything=False)["groups"]
    assert "images" in after_merge({**source, "mutatesDesk": True}, ["src/Gateway/Gateway/Program.cs"])["groups"]
    assert "images" not in after_merge({**plan(["docs/domain.md"], runs_everything=False), "mutatesDesk": True}, ["docs/domain.md"])["groups"]


def test_a_test_change_runs_only_the_kind_of_tests_it_belongs_to():
    unit = plan(["tests/Pricing.Entities.Tests/OptionChainTests.cs"], runs_everything=False)["groups"]
    integration = plan(["tests/Positions.Api.IntegrationTests/BookingTests.cs"], runs_everything=False)["groups"]

    assert unit == ["dotnet", "quality", "mutation", "contracts", "static"]
    assert integration == ["quality", "integration", "contracts", "static"]


def test_the_desk_never_triggers_dotnet_contracts():
    assert "contracts" not in plan(["web/src/App.tsx", "docs/desk.md"], runs_everything=False)["groups"]


def test_a_project_without_mutation_testing_starts_no_mutation_job():
    gateway = plan(["src/Gateway/Gateway/Program.cs", "tests/Gateway.Tests/QuoteRequestHubTests.cs"], runs_everything=False)

    assert "mutation" not in gateway["groups"]
    assert gateway["mutatedProjects"] == ""
    assert "mutation" in plan(["src/Quoting/Quoting.Entities/QuoteStream.cs"], runs_everything=False)["groups"]


def test_coyote_explores_only_when_a_project_it_rewrites_changes():
    assert "concurrency" in plan(["src/MarketData/MarketData.UseCases/RelayOptionChainQuotes.cs"], runs_everything=False)["groups"]
    assert "concurrency" in plan(["src/Messaging/Messaging/TraceContextPropagation.cs"], runs_everything=False)["groups"]
    assert "concurrency" in plan(["tests/Concurrency.Scenarios/FeedScenario.cs"], runs_everything=False)["groups"]
    assert "concurrency" not in plan(["src/Pricing/Pricing.Entities/OptionChain.cs"], runs_everything=False)["groups"]
    assert "concurrency" in plan(["Directory.Packages.props"], runs_everything=False)["groups"]


def test_the_chart_is_checked_apart_from_the_images():
    assert plan(["deploy/keycloak/Dockerfile"], runs_everything=False)["groups"] == ["quality", "images", "deployment", "static"]
    assert "images" not in plan(["deploy/helm/pricing-platform/templates/gateway.yaml"], runs_everything=False)["groups"]



def test_every_change_of_code_is_analysed_with_its_coverage_and_documentation_is_not():
    assert "quality" in plan(["web/src/App.tsx"], runs_everything=False)["groups"]
    assert "quality" in plan(["src/Gateway/Gateway/Program.cs"], runs_everything=False)["groups"]
    assert "quality" not in plan(["docs/domain.md", "README.md"], runs_everything=False)["groups"]
