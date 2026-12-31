import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { readdirSync, readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { everyTestProject } from "../plan/testedProjects.ts";
import { afterMerge, allGroups, buildsCode, deskFilesToMutate, everyProject, filesToFormat, nightly, nightlyGroups, ownMutationGroups, pipelineCanaryProject, pipelineDeskCanaryFile, pipelineGroups, plan, planOfCommandLine, projectsUnderTest, releaseGroups } from "../plan/ciPlan.ts";

const repositoryRoot = new URL("../../", import.meta.url);
const readJson = (path: string) => JSON.parse(readFileSync(new URL(path, repositoryRoot), "utf8"));
const projects = projectsUnderTest(readJson("ci/mutation-targets.json"), readJson("tests/Concurrency.Tests/rewrite.coyote.json"));
const planOf = (changed: string[]) => plan(changed, false, projects);
const groupsOf = (changed: string[]) => planOf(changed).groups;
const nothing = { groups: [], mutatedProjects: "", mutatedFiles: "", inspectsCode: false, formattedFiles: "", auditsDependencies: false, checksDesktopShell: false, mutatesDesk: false, mutatedDeskFiles: "", testedProjects: "", measuresDesk: false, builds: false };

describe("CI plan", () => {
  it("mutates no project of a pull request for its configuration alone, the nightly run does", () => {
    for (const path of ["src/Gateway/Gateway/appsettings.json", "src/Gateway/Gateway/appsettings.Development.json"]) {
      const configured = planOf([path]);
      assert.equal(configured.mutatedProjects, "");
      assert.ok(!configured.groups.includes("mutation"));
      assert.ok(configured.groups.includes("quality"));
      assert.equal(nightly([path], projects).mutatedProjects, "Gateway");
    }
    assert.equal(planOf(["src/Gateway/Gateway/appsettings.json", "src/Quoting/Quoting.UseCases/StudyQuotingRules.cs"]).mutatedProjects, "Quoting.UseCases");
    assert.equal(planOf(["src/Gateway/Gateway/Gateway.csproj"]).mutatedProjects, "Gateway");
  });

  it("runs everything on a schedule and every group but the benchmarks for a change of the pipeline", () => {
    assert.deepEqual(plan([], true, projects), { groups: allGroups.filter((group) => group !== "desk-mutation"), mutatedProjects: everyProject, mutatedFiles: everyProject, inspectsCode: true, formattedFiles: everyProject, auditsDependencies: true, checksDesktopShell: true, mutatesDesk: true, mutatedDeskFiles: everyProject, testedProjects: "*", measuresDesk: true, builds: true });
    assert.deepEqual(groupsOf(["ci/src/index.ts"]), pipelineGroups);
    assert.ok(!pipelineGroups.includes("benchmarks") && allGroups.includes("benchmarks"));
    assert.ok(!pipelineGroups.includes("time-travel") && allGroups.includes("time-travel"));
    assert.ok(!pipelineGroups.includes("stability") && allGroups.includes("stability"));
    assert.ok(!pipelineGroups.includes("recovery") && allGroups.includes("recovery"));
  });

  it("installs the platform in the mesh every week, and for a change of what the mesh reads", () => {
    assert.ok(!pipelineGroups.includes("mesh") && allGroups.includes("mesh"));
    for (const path of ["deploy/mesh/keda-callers.yaml", "deploy/helm/cluster-baseline/templates/baseline.yaml", "deploy/helm/pricing-platform/templates/network-policies.yaml"]) {
      assert.ok(groupsOf([path]).includes("mesh"));
      assert.deepEqual(groupsOf([path, "ci/src/index.ts"]), [...pipelineGroups, "mesh"]);
    }
    assert.ok(!groupsOf(["deploy/helm/pricing-platform/values.yaml"]).includes("mesh"));
  });

  it("mutates only a changed project and its test project", () => {
    assert.deepEqual(planOf(["src/Pricing/Pricing.Entities/OptionChain.cs", "tests/Pricing.Entities.Tests/OptionChainTests.cs"]), {
      groups: ["quality", "mutation", "contracts", "static"],
      mutatedProjects: "Pricing.Entities,Pricing.Entities.Tests",
      mutatedFiles: "src/Pricing/Pricing.Entities/OptionChain.cs,tests/Pricing.Entities.Tests/OptionChainTests.cs",
      inspectsCode: true,
      formattedFiles: "src/Pricing/Pricing.Entities/OptionChain.cs,tests/Pricing.Entities.Tests/OptionChainTests.cs",
      auditsDependencies: false,
      checksDesktopShell: false,
      mutatesDesk: false,
      mutatedDeskFiles: "",
      testedProjects: "*",
      measuresDesk: false,
      builds: true,
    });
  });

  it("mutates one canary project for a dependency upgrade, since no source changed", () => {
    const shared = planOf(["Directory.Packages.props"]);
    assert.deepEqual([shared.mutatedProjects, shared.mutatedFiles, shared.inspectsCode], [pipelineCanaryProject, "", true]);
    const locks = planOf(["Directory.Packages.props", "src/Gateway/Gateway/packages.lock.json", "tests/Gateway.Tests/packages.lock.json"]);
    assert.deepEqual([locks.mutatedProjects, locks.auditsDependencies], [pipelineCanaryProject, true]);
  });

  it("runs for the desk, the deployment and the documentation only what they can break", () => {
    assert.deepEqual(planOf(["web/apps/cockpit/src/App.tsx"]), { ...nothing, measuresDesk: true, groups: ["quality", "desk", "desk-mutation", "platform", "static"], mutatesDesk: true, mutatedDeskFiles: "apps/cockpit/src/App.tsx", builds: true });
    assert.deepEqual(groupsOf(["web/nginx.conf"]), ["quality", "desk", "images", "platform", "static"]);
    assert.deepEqual(groupsOf(["deploy/helm/pricing-platform/values.yaml"]), ["quality", "deployment", "platform", "static"]);
    assert.ok(groupsOf(["src/Gateway/Gateway/Program.cs"]).includes("platform"));
    assert.deepEqual(groupsOf(["src/Pricing/Pricing.Entities/OptionChain.cs"]).includes("platform"), false);
    assert.deepEqual(groupsOf(["deploy/keycloak/Dockerfile"]).includes("platform"), false);
    assert.deepEqual(groupsOf(["docs/pitfalls.md", "README.md"]), ["static"]);
    assert.deepEqual(groupsOf(["api/positions-api.json"]), ["quality", "platform", "contracts", "static"]);
    assert.deepEqual(planOf([]), nothing);
  });

  it("checks the desktop shell in the static group and audits its locked crates", () => {
    assert.deepEqual(planOf(["desktop/shell-rules/src/desk_host.rs"]), { ...nothing, groups: ["static"], checksDesktopShell: true });
    assert.deepEqual(planOf(["desktop/Cargo.lock"]), { ...nothing, groups: ["static"], auditsDependencies: true, checksDesktopShell: true });
  });

  it("leaves the desktop shell to the changes that can break it, the night and the release pull request", () => {
    assert.equal(planOf(["web/apps/cockpit/src/main.tsx", "src/Gateway/Gateway/Program.cs", "docs/running.md"]).checksDesktopShell, false);
    assert.equal(planOf(["docs/running.md", "desktop/app/tauri.conf.json"]).checksDesktopShell, true);
    assert.equal(nightly([], projects).checksDesktopShell, true);
    assert.equal(planOfCommandLine(["release", "proposed"], "", readJson).checksDesktopShell, true);
    assert.equal(planOf(["ci/src/index.ts"]).checksDesktopShell, true);
  });

  it("reads the changed files and the scope from the command line, and plans a merge on main without .NET mutation", () => {
    assert.deepEqual(planOfCommandLine(["changes", "proposed"], "web/apps/cockpit/src/App.tsx\n\n", readJson).groups, ["quality", "desk", "desk-mutation", "platform", "static"]);
    assert.ok(!planOfCommandLine(["changes", "merged"], "src/Pricing/Pricing.Entities/OptionChain.cs\n", readJson).groups.includes("mutation"));
    assert.deepEqual(planOfCommandLine(["everything", "merged"], "", readJson).groups, allGroups.filter((group) => group !== "desk-mutation"));
  });

  it("prints the plan as JSON from the command", () => {
    const output = execFileSync(process.execPath, [new URL("../plan/ciPlanCommand.ts", import.meta.url).pathname, "changes", "proposed"], { input: "deploy/helm/pricing-platform/values.yaml\n" });
    assert.deepEqual(JSON.parse(output.toString()).groups, ["quality", "deployment", "platform", "static"]);
  });

  it("inspects code only when C# or its rules change", () => {
    assert.equal(planOf(["docs/pitfalls.md"]).inspectsCode, false);
    assert.equal(planOf(["deploy/helm/pricing-platform/values.yaml"]).inspectsCode, false);
    for (const path of ["src/Gateway/Gateway/Gateway.csproj", ".editorconfig", "eng/code-inspection-baseline.json"]) {
      assert.equal(planOf([path]).inspectsCode, true, path);
    }
  });

  it("checks the format of the changed C# files, benchmarks included, and of the whole solution when its rules change", () => {
    const code = ["tests/Pricing.Entities.Tests/OptionChainTests.cs", "benchmarks/Pricing.Benchmarks/ChainBenchmarks.cs", "docs/pitfalls.md"];
    assert.equal(planOf(code).formattedFiles, "benchmarks/Pricing.Benchmarks/ChainBenchmarks.cs,tests/Pricing.Entities.Tests/OptionChainTests.cs");
    for (const rule of [".editorconfig", "src/.editorconfig", "Directory.Build.props", "Directory.Packages.props", "global.json"]) {
      assert.equal(planOf([...code, rule]).formattedFiles, everyProject, rule);
    }
    assert.equal(filesToFormat(["src/Gateway/Gateway/Gateway.csproj"]), everyProject);
    assert.equal(nightly([], projects).formattedFiles, everyProject);
  });

  it("checks the format in the static group, only for a change that can break it", () => {
    for (const path of ["benchmarks/Pricing.Benchmarks/ChainBenchmarks.cs", "tests/Gateway.Tests/ProxyRouteRolesTests.cs", "src/Gateway/Gateway/Program.cs", ".editorconfig", "Directory.Build.props"]) {
      assert.ok(groupsOf([path]).includes("static"), path);
      assert.notEqual(planOf([path]).formattedFiles, "", path);
    }
    for (const path of ["web/apps/cockpit/src/App.tsx", "deploy/helm/pricing-platform/values.yaml", "docs/pitfalls.md"]) {
      assert.equal(planOf([path]).formattedFiles, "", path);
    }
    assert.equal(planOfCommandLine(["release", "proposed"], "", readJson).formattedFiles, "");
    const check = "ci/src/checks/codeFormat.ts";
    const files = new Map([[check, 'import { dotnetWorkspace } from "./dotnetWorkspace.js";']]);
    for (const path of [check, "ci/src/checks/dotnetWorkspace.ts"]) {
      assert.equal(plan([path], false, projects, undefined, [], files).formattedFiles, everyProject, path);
    }
  });

  it("mutates only changed sources and the subjects of changed tests", () => {
    const testsOnly = planOf(["tests/Pricing.Entities.Tests/OptionChainTests.cs"]);
    assert.deepEqual([testsOnly.mutatedProjects, testsOnly.mutatedFiles], ["Pricing.Entities.Tests", "tests/Pricing.Entities.Tests/OptionChainTests.cs"]);
    assert.equal(planOf(["src/Pricing/Pricing.Entities/Pricing.Entities.csproj"]).mutatedFiles, "");
  });

  it("runs the benchmarks weekly or when they or their budget change", () => {
    assert.ok(!groupsOf(["src/Pricing/Pricing.Entities/OptionChain.cs"]).includes("benchmarks"));
    assert.deepEqual(groupsOf(["benchmarks/allocation-budget.json"]), ["quality", "contracts", "static", "benchmarks"]);
    assert.ok(plan([], true, projects).groups.includes("benchmarks"));
    assert.ok(!groupsOf(["tests/Pricing.Entities.Tests/OptionChainTests.cs"]).includes("time-travel"));
    assert.ok(plan([], true, projects).groups.includes("time-travel"));
  });

  it("mutates one canary project for a change of the pipeline instead of the whole solution", () => {
    const pipeline = planOf([".github/workflows/ci.yml"]);
    assert.deepEqual([pipeline.mutatedProjects, pipeline.auditsDependencies], [pipelineCanaryProject, true]);
  });

  it("gates advisories only on changes that touch dependencies or images", () => {
    assert.equal(planOf(["src/Pricing/Pricing.Entities/OptionChain.cs"]).auditsDependencies, false);
    for (const path of ["web/package-lock.json", "src/Gateway/Gateway/packages.lock.json", "Directory.Packages.props", "deploy/keycloak/Dockerfile", "src/Gateway/Gateway/Gateway.csproj", "mise.lock"]) {
      assert.equal(planOf([path]).auditsDependencies, true, path);
    }
  });

  it("does not mutate .NET again after a merge, since its pull request proved it", () => {
    const changed = ["src/Pricing/Pricing.Entities/OptionChain.cs"];
    const planned = planOf(changed);
    assert.ok(planned.groups.includes("mutation") && !afterMerge(planned, changed).groups.includes("mutation"));
  });

  it("runs after a merge only the tests and the images, since its pull request proved the rest and the night runs it again", () => {
    for (const changed of [["web/apps/cockpit/src/App.tsx"], [".github/workflows/ci.yml"], ["src/Gateway/Gateway/Program.cs"], ["deploy/helm/pricing-platform/values.yaml"]]) {
      const merged = afterMerge(planOf(changed), changed);
      assert.ok(merged.groups.every((group) => group === "quality" || group === "images"), `${changed[0]}: ${merged.groups.join(",")}`);
      assert.equal(merged.mutatesDesk, false, changed[0]);
      assert.equal(merged.mutatedProjects, "", changed[0]);
    }
    assert.deepEqual(afterMerge(planOf(["src/Gateway/Gateway/Program.cs"]), ["src/Gateway/Gateway/Program.cs"]).groups, ["quality", "images"]);
  });

  it("mutates on a pull request only the desk sources it changes, or the subject of a changed test", () => {
    assert.deepEqual(
      deskFilesToMutate([
        "web/packages/desk-kit/src/quotes/strategies.ts",
        "web/packages/desk-kit/src/chains/traderBoard.test.ts",
        "web/apps/cockpit/src/quotes/QuoteBlotter.test.tsx",
        "web/apps/client/src/client/SimpleChain.tsx",
        "docs/desk.md",
      ]),
      ["apps/client/src/client/SimpleChain.tsx", "apps/cockpit/src/quotes/QuoteBlotter.tsx", "packages/desk-kit/src/chains/traderBoard.ts", "packages/desk-kit/src/quotes/strategies.ts"],
    );
    assert.deepEqual(
      deskFilesToMutate([
        "web/packages/desk-kit/src/i18n/messages.ts",
        "web/packages/desk-kit/src/wire/deskWire.generated.ts",
        "web/apps/cockpit/src/main.tsx",
        "web/testSetup.ts",
        "web/packages/desk-kit/src/shell/deskTheme.ts",
        "web/packages/desk-kit/src/shell/gridModules.ts",
        "web/packages/desk-kit/src/components/ui/popover.tsx",
        "web/packages/desk-kit/src/styles.css",
        "web/package.json",
      ]),
      [],
    );
    assert.deepEqual(
      deskFilesToMutate(["web/integration/desk.integration.test.tsx", "web/packages/desk-kit/src/quotes/strategies.ts"]),
      ["packages/desk-kit/src/quotes/strategies.ts"],
    );
    assert.deepEqual(
      deskFilesToMutate(["web/apps/cockpit/src/shell/deskShortcuts.test.ts"], (path) => path !== "apps/cockpit/src/shell/deskShortcuts.ts"),
      [],
    );
    const messagesOnly = planOf(["web/packages/desk-kit/src/i18n/messages.ts"]);
    assert.ok(messagesOnly.groups.includes("desk") && !messagesOnly.mutatesDesk);
  });

  it("leaves an unchanged desk source alone when its test only receives new lines, and still runs the desk tests", () => {
    const test = "web/packages/desk-kit/src/quotes/strategies.test.ts";
    const source = "web/packages/desk-kit/src/quotes/strategies.ts";
    const planned = (changedFiles: string[], onlyAddedTo: string[]) => plan(changedFiles, false, projects, () => true, [], new Map(), new Set(onlyAddedTo));

    const testAlone = planned([test], [test]);
    assert.ok(testAlone.groups.includes("desk") && !testAlone.groups.includes("desk-mutation") && !testAlone.mutatesDesk);
    assert.equal(planned([test], []).mutatedDeskFiles, "packages/desk-kit/src/quotes/strategies.ts");
    assert.equal(planned([test, source], [test]).mutatedDeskFiles, "packages/desk-kit/src/quotes/strategies.ts");
    assert.equal(planned([test, ".github/workflows/ci.yml"], [test]).mutatedDeskFiles, pipelineDeskCanaryFile);
  });

  it("mutates one canary desk file for a change of the pipeline, and the desk files it also changes", () => {
    assert.equal(planOf(["ci/src/index.ts"]).mutatedDeskFiles, pipelineDeskCanaryFile);
    assert.equal(planOf([".github/workflows/ci.yml", "web/packages/desk-kit/src/quotes/strategies.ts"]).mutatedDeskFiles, "packages/desk-kit/src/quotes/strategies.ts");
  });

  it("mutates the whole desk every night and every week, the night keeping the baseline every pull request starts from", () => {
    const night = planOfCommandLine(["nightly", "proposed"], "", readJson);
    assert.deepEqual(night.groups, nightlyGroups);
    assert.ok(night.mutatesDesk && night.mutatedDeskFiles === everyProject);
    assert.ok(!night.groups.includes("mutation") && !night.groups.includes("benchmarks") && night.groups.includes("platform"));
    assert.equal(night.testedProjects, everyTestProject);
    assert.equal(plan([], true, projects).mutatedDeskFiles, everyProject);
  });

  it("shares the whole desk between runners of its own, never in the group a pull request mutates its files in", () => {
    for (const whole of [plan([], true, projects), planOfCommandLine(["nightly", "proposed"], "", readJson)]) {
      assert.ok(!whole.groups.includes("desk-mutation"));
    }
  });

  it("mutates whole every .NET project changed since the last night, composition files included", () => {
    const nightAfter = (...changed: string[]) => planOfCommandLine(["nightly", "proposed"], changed.join("\n"), readJson);
    const night = nightAfter("src/Positions/Positions.Entities/PositionsServiceCollectionExtensions.cs", "tests/Quoting.Entities.Tests/QuoteStreamTests.cs", "docs/domain.md");
    assert.deepEqual([night.mutatedProjects, night.mutatedFiles], ["Positions.Entities,Quoting.Entities.Tests", everyProject]);
    assert.deepEqual(night.groups, pipelineGroups.filter((group) => group !== "desk-mutation"));
    assert.deepEqual(nightAfter("docs/domain.md", "web/apps/cockpit/src/App.tsx").groups, nightlyGroups);
  });

  it("gives each grain project a runner of its own when it is mutated whole, and none on a pull request", () => {
    const mutationGroupsOf = (planned: { groups: string[] }) => planned.groups.filter((group) => /^mutation/.test(group));
    const nightAfter = (...changed: string[]) => planOfCommandLine(["nightly", "proposed"], changed.join("\n"), readJson);
    const grain = "src/Quoting/Quoting.Grains/HedgeOrderGrain.cs";
    assert.deepEqual(mutationGroupsOf(nightAfter(grain)), ["mutation-quoting-grains"]);
    assert.deepEqual(mutationGroupsOf(nightAfter(grain, "src/Pricing/Pricing.Entities/OptionChain.cs")), ["mutation", "mutation-quoting-grains"]);
    assert.deepEqual(mutationGroupsOf(nightAfter("tests/Pricing.Grains.Tests/HedgeOrderGrainTests.cs")), ownMutationGroups);
    assert.deepEqual(mutationGroupsOf(plan([], true, projects)), ["mutation", ...ownMutationGroups]);
    assert.deepEqual(mutationGroupsOf(planOf([grain])), ["mutation"]);
    assert.ok(!pipelineGroups.some((group) => ownMutationGroups.includes(group)));
  });

  it("runs every group the mutation targets name", () => {
    const named = (readJson("ci/mutation-targets.json") as { ownGroup?: string }[]).flatMap(({ ownGroup }) => (ownGroup === undefined ? [] : [ownGroup]));
    assert.deepEqual(named.sort(), ownMutationGroups);
    const module = readFileSync(new URL("ci/src/index.ts", repositoryRoot), "utf8");
    const workflow = readFileSync(new URL(".github/workflows/ci.yml", repositoryRoot), "utf8");
    for (const group of ownMutationGroups) {
      assert.ok(module.includes(`"${group}": () =>`) && workflow.includes(`"${group}"`), group);
    }
  });

  it("checks the release pull request only for what release-please changes in it, its title and the rendered charts", () => {
    const release = planOfCommandLine(["release", "proposed"], "CHANGELOG.md\n.release-please-manifest.json\ndeploy/helm/pricing-platform/Chart.yaml", readJson);
    assert.deepEqual(release.groups, releaseGroups);
    assert.deepEqual(releaseGroups, ["deployment", "static"]);
    assert.ok(!release.builds && !release.mutatesDesk && release.testedProjects === "");
  });

  it("builds images on a pull request only when their recipe changes, and on main after every merge of code", () => {
    const source = planOf(["src/Gateway/Gateway/Program.cs"]);
    assert.ok(!source.groups.includes("images"));
    assert.ok(groupsOf(["src/Gateway/Gateway/Gateway.csproj"]).includes("images"));
    assert.ok(groupsOf(["deploy/keycloak/Dockerfile"]).includes("images"));
    assert.ok(afterMerge(source, ["src/Gateway/Gateway/Program.cs"]).groups.includes("images"));
    assert.ok(!afterMerge(planOf(["docs/domain.md"]), ["docs/domain.md"]).groups.includes("images"));
  });

  it("builds the code first whenever a change can break its compilation, never for documentation alone", () => {
    assert.equal(buildsCode(["docs/architecture.md", "README.md"]), false);
    assert.equal(buildsCode(["deploy/helm/pricing-platform/values.yaml"]), false);
    for (const path of ["src/Gateway/Gateway/Program.cs", "tests/Gateway.Tests/OptionChainHubTests.cs", "web/apps/cockpit/src/App.tsx", "benchmarks/Pricing.Benchmarks/Program.cs", "Directory.Packages.props", "ci/src/index.ts", ".github/workflows/ci.yml"]) {
      assert.equal(buildsCode([path]), true, path);
    }
    assert.equal(planOf(["tests/Gateway.Tests/OptionChainHubTests.cs"]).builds, true);
    assert.equal(planOf(["docs/domain.md"]).builds, false);
  });

  it("analyses main with the coverage of every test project, since an analysis of main replaces the coverage of the whole branch", () => {
    const deskOnly = ["web/apps/cockpit/src/App.tsx"];
    const gatewayOnly = ["src/Gateway/Gateway/Program.cs"];

    assert.ok(afterMerge(planOf(deskOnly), deskOnly).groups.includes("quality"));
    assert.equal(afterMerge(planOf(deskOnly), deskOnly).testedProjects, everyTestProject);
    assert.equal(afterMerge(planOf(gatewayOnly), gatewayOnly).testedProjects, everyTestProject);
  });

  it("measures the desk on a pull request that can change it, on every merge that is analysed and every night", () => {
    const deskOnly = ["web/packages/desk-kit/src/quotes/QuoteTicket.test.tsx"];
    const gatewayOnly = ["src/Gateway/Gateway/Program.cs"];
    const documentation = ["docs/domain.md"];

    assert.deepEqual([deskOnly, gatewayOnly, documentation].map((changed) => planOf(changed).measuresDesk), [true, false, false]);
    assert.deepEqual([deskOnly, gatewayOnly, documentation].map((changed) => afterMerge(planOf(changed), changed).measuresDesk), [true, true, false]);
    assert.equal(nightly([], projects).measuresDesk, true);
  });

  it("runs the desk tests in one group of a pull request, the one that measures them", () => {
    const workflow = readFileSync(new URL(".github/workflows/ci.yml", repositoryRoot), "utf8");
    const given = "format('--measures-desk={0}', needs.plan.outputs.measures-desk)";
    const skipped = "--tested-in-quality=${{ github.event_name == 'pull_request' && !github.event.pull_request.head.repo.fork && needs.plan.outputs.measures-desk == 'true' }}";

    assert.ok(workflow.includes(given) && workflow.includes(skipped));
    assert.ok(planOf(["web/apps/cockpit/src/App.tsx"]).groups.includes("quality"));
  });

  it("runs only the kind of tests a test change belongs to", () => {
    assert.deepEqual(groupsOf(["tests/Pricing.Entities.Tests/OptionChainTests.cs"]), ["quality", "mutation", "contracts", "static"]);
    assert.deepEqual(groupsOf(["tests/Positions.Api.IntegrationTests/BookingTests.cs"]), ["quality", "contracts", "static"]);
  });

  it("never runs the .NET contracts for the desk", () => {
    assert.ok(!groupsOf(["web/apps/cockpit/src/App.tsx", "docs/desk.md"]).includes("contracts"));
  });

  it("starts no mutation job for a project without mutation testing", () => {
    const positionsApi = planOf(["src/Positions/Positions.Api/Program.cs", "tests/Positions.Api.IntegrationTests/BookingTests.cs"]);
    assert.ok(!positionsApi.groups.includes("mutation"));
    assert.equal(positionsApi.mutatedProjects, "");
    assert.ok(planOf(["src/Gateway/Gateway/Program.cs"]).groups.includes("mutation"));
    assert.ok(groupsOf(["src/Quoting/Quoting.Entities/QuoteStream.cs"]).includes("mutation"));
  });

  it("explores with Coyote only when a project it rewrites changes", () => {
    for (const path of ["src/MarketData/MarketData.UseCases/RelayOptionChainQuotes.cs", "src/Messaging/Messaging/TraceContextPropagation.cs", "tests/Concurrency.Scenarios/FeedScenario.cs", "Directory.Packages.props"]) {
      assert.ok(groupsOf([path]).includes("concurrency"), path);
    }
    assert.ok(!groupsOf(["src/Pricing/Pricing.Entities/OptionChain.cs"]).includes("concurrency"));
  });

  it("checks the chart apart from the images", () => {
    assert.deepEqual(groupsOf(["deploy/keycloak/Dockerfile"]), ["quality", "images", "deployment", "static"]);
    assert.ok(!groupsOf(["deploy/helm/pricing-platform/templates/gateway.yaml"]).includes("images"));
  });

  it("analyses every change of code with its coverage, and never the documentation", () => {
    assert.ok(groupsOf(["web/apps/cockpit/src/App.tsx"]).includes("quality"));
    assert.ok(groupsOf(["src/Gateway/Gateway/Program.cs"]).includes("quality"));
    assert.ok(!groupsOf(["docs/domain.md", "README.md"]).includes("quality"));
  });
});

describe("artifacts of the workflows", () => {
  it("upload a hidden directory only with hidden files included, which upload-artifact leaves out by default", () => {
    const workflowsDirectory = new URL(".github/workflows/", repositoryRoot);
    const workflows = readdirSync(workflowsDirectory).filter((name) => name.endsWith(".yml"));
    const uploadsOfHiddenPaths = workflows.flatMap((name) =>
      readFileSync(new URL(name, workflowsDirectory), "utf8")
        .split(/\n\s+- (?:name|uses):/)
        .filter((step) => step.includes("actions/upload-artifact@") && /\n\s+path: \./.test(step))
        .map((step) => ({ name, includesHiddenFiles: /\n\s+include-hidden-files: true/.test(step) })),
    );

    assert.ok(uploadsOfHiddenPaths.length > 0);
    assert.deepEqual(uploadsOfHiddenPaths.filter((upload) => !upload.includesHiddenFiles), []);
  });

  it("inspects main from nothing every night, brings its cache to each merge, and gives it to the pull requests only", () => {
    const workflow = readFileSync(new URL("../../.github/workflows/ci.yml", import.meta.url), "utf8");
    const steps = workflow.split(/\n\s+- (?=name:|uses:|if:)/).filter((step) => /\n\s+path: \.inspection-cache/.test(step));
    const [previous, saved, forPullRequests, ofTheNight] = steps;

    assert.equal(steps.length, 4);
    const keys = workflow.match(/inspection-\$\{\{ hashFiles\([^)]*\) \}\}/g) ?? [];
    assert.equal(keys.length, 6);
    assert.deepEqual([...new Set(keys)], ["inspection-${{ hashFiles('dotnet-tools.json', 'PricingDemo.slnx') }}"]);
    for (const step of [previous, saved]) {
      assert.match(step, /github\.event_name == 'push' && github\.ref == 'refs\/heads\/main'/);
      assert.match(step, /continue-on-error: true/);
    }
    assert.match(previous, /cache\/restore@/);
    assert.match(saved, /cache\/save@/);
    assert.match(saved, /refreshed-inspection-cache\.outcome == 'success'/);
    assert.match(forPullRequests, /cache\/restore@/);
    assert.match(forPullRequests, /github\.event_name == 'pull_request'/);
    assert.match(ofTheNight, /cache\/save@/);
    assert.match(ofTheNight, /github\.ref == 'refs\/heads\/main'/);
    assert.ok(nightly([], projects).groups.includes("contracts"));
  });

  it("compares the contracts of a change with the commit it started from, not with what its target became", () => {
    const workflow = readFileSync(new URL("../../.github/workflows/ci.yml", import.meta.url), "utf8");

    const baselines = workflow.split("\n").filter((line) => /^\s+base=/.test(line) && line.includes("TARGET_BRANCH"));

    assert.equal(baselines.length, 1);
    assert.match(baselines[0], /git merge-base HEAD /);
  });
});
