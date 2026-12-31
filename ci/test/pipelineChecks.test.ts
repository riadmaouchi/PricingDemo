import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { recipeRoots } from "../src/ciImages.ts";
import { type CiPlan, pipelineCanaryProject, pipelineDeskCanaryFile, pipelineGroups, plan, projectsUnderTest } from "../plan/ciPlan.ts";
import { checkFilesByGroup, desktopShellCheckFile, filesReachedFrom, groupsOfPipelineChange, imageRecipeFile } from "../plan/pipelineChecks.ts";
import { pipelineFilesUnder } from "../plan/pipelineFiles.ts";
import { readFileSync } from "node:fs";

const repositoryRoot = new URL("../../", import.meta.url);
const files = pipelineFilesUnder(repositoryRoot);
const readJson = (path: string) => JSON.parse(readFileSync(new URL(path, repositoryRoot), "utf8"));
const projects = projectsUnderTest(readJson("ci/mutation-targets.json"), readJson("tests/Concurrency.Tests/rewrite.coyote.json"));
const planOf = (...changed: string[]): CiPlan => plan(changed, false, projects, () => true, [], files);

describe("the checks a change of the pipeline runs", () => {
  it("are the ones that read the changed file, with the tests of the pipeline", () => {
    assert.deepEqual(planOf("ci/src/checks/mutation.ts").groups, ["quality", "mutation", "static"]);
    assert.deepEqual(planOf("ci/src/checks/deployment.ts").groups, ["quality", "deployment", "static"]);
    assert.deepEqual(planOf("ci/src/checks/platform.ts").groups, ["quality", "platform", "static"]);
    assert.deepEqual(planOf("ci/src/checks/release.ts").groups, ["quality", "static"]);
  });

  it("follow the files a check imports or names", () => {
    assert.deepEqual(planOf("ci/src/mutationScope.ts").groups, ["quality", "mutation", "static"]);
    assert.deepEqual(planOf("ci/mutation-targets.json").groups, ["quality", "mutation", "static"]);
    assert.deepEqual(planOf("ci/src/contractingMigrations.ts").groups, ["quality", "contracts", "static"]);
    assert.deepEqual(planOf("ci/squawk.toml").groups, ["quality", "contracts", "static"]);
  });

  it("are the tests of the pipeline alone for the planner, its commands and the other workflows", () => {
    for (const path of ["ci/plan/changedLines.ts", "ci/test/ciPlan.test.ts", "ci/cli/redMainCommand.ts", "ci/stage-budget.json", ".github/workflows/release-please.yml"]) {
      assert.deepEqual(planOf(path).groups, ["quality", "static"], path);
    }
  });

  it("are every group when what they all share changes, or a file no rule knows", () => {
    for (const path of ["ci/src/index.ts", "ci/src/sarifReports.ts", "ci/src/checks/imageVersions.ts", "ci/engine.toml", "ci/package.json", "dagger.json", ".github/workflows/ci.yml", ".github/actions/any/action.yml", "ci/src/unknown.ts"]) {
      assert.deepEqual(planOf(path).groups, pipelineGroups, path);
    }
  });

  it("prove the mutation and the desk on their canaries, unless the change has code of its own to mutate", () => {
    const mutation = planOf("ci/src/checks/mutation.ts");
    assert.deepEqual([mutation.mutatedProjects, mutation.mutatedFiles, mutation.mutatedDeskFiles, mutation.testedProjects], [pipelineCanaryProject, "*", "", ""]);
    const deskMutation = planOf("ci/src/checks/deskMutation.ts");
    assert.deepEqual([deskMutation.groups, deskMutation.mutatedDeskFiles], [["quality", "desk-mutation", "static"], pipelineDeskCanaryFile]);
    assert.deepEqual([planOf("ci/src/checks/deskChecks.ts").groups, planOf("ci/src/checks/deskChecks.ts").mutatedDeskFiles], [["quality", "desk", "static"], ""]);
    const withCode = planOf("ci/src/checks/mutation.ts", "src/Quoting/Quoting.Entities/QuoteStream.cs", "web/packages/desk-kit/src/quotes/strategies.ts");
    assert.deepEqual([withCode.mutatedProjects, withCode.mutatedFiles, withCode.mutatedDeskFiles], ["Quoting.Entities", "src/Quoting/Quoting.Entities/QuoteStream.cs", "packages/desk-kit/src/quotes/strategies.ts"]);
  });

  it("run every .NET test when the way tests run changes, inspect every file when the inspection changes, audit the images when their recipe changes", () => {
    assert.equal(planOf("ci/src/checks/quality.ts").testedProjects, "*");
    assert.deepEqual(["quality", "deskTests", "deskChecks", "mutation"].map((name) => planOf(`ci/src/checks/${name}.ts`).measuresDesk), [true, true, true, false]);
    assert.equal(planOf("ci/src/checks/deskChecks.ts").testedProjects, "");
    const contracts = planOf("ci/src/codeInspection.ts");
    assert.deepEqual([contracts.inspectsCode, contracts.mutatedFiles, contracts.mutatedProjects], [true, "*", ""]);
    assert.ok(planOf(imageRecipeFile).auditsDependencies);
  });

  it("compile the desktop shell when its check changes, not when another one does", () => {
    assert.equal(planOf(desktopShellCheckFile).checksDesktopShell, true);
    assert.equal(planOf("ci/src/checks/mutation.ts").checksDesktopShell, false);
    assert.match(files.get(desktopShellCheckFile) ?? "", /export function desktopShell\(/);
  });
});

describe("the files of the checks", () => {
  it("exist, and every group a pull request can run names its own", () => {
    assert.deepEqual(Object.keys(checkFilesByGroup), pipelineGroups);
    for (const name of Object.values(checkFilesByGroup).flat()) {
      assert.ok(files.has(`ci/src/checks/${name}.ts`), name);
    }
  });

  it("belong to a group or to the entry point, so none is forgotten", () => {
    const reached = filesReachedFrom(["ci/src/index.ts"], files);
    assert.deepEqual([...files.keys()].filter((path) => path.startsWith("ci/src/checks/") && !reached.has(path)), []);
    assert.equal(groupsOfPipelineChange("ci/src/index.ts", files), "every group");
  });

  it("keep the recipe of the images apart from the tests and the scanners", () => {
    const recipe = [...filesReachedFrom([imageRecipeFile], files)].map((path) => path.split("/").pop()).sort();
    assert.deepEqual(recipe, ["containerizedServices.ts", "deskWorkspace.ts", "dotnetWorkspace.ts", "imageRecipes.ts", "imageVersions.ts", "pipeline.ts"]);
  });
});

describe("the simulated platform", () => {
  it("does not run for a test or a story of the desk alone, and runs for its end-to-end scenarios", () => {
    for (const path of ["web/packages/desk-kit/src/quotes/strategies.test.ts", "web/apps/cockpit/src/App.test.tsx", "web/apps/cockpit/src/shell/lazyShellViews.testkit.ts", "web/packages/desk-kit/src/quotes/QuoteTicket.stories.tsx"]) {
      assert.ok(!planOf(path).groups.includes("platform"), path);
    }
    assert.ok(planOf("web/e2e/desk.spec.ts").groups.includes("platform") && planOf("web/apps/cockpit/src/App.tsx").groups.includes("platform"));
  });

  it("builds the images again when the shared compilation of the services changes", () => {
    const { groups } = planOf("deploy/base-images/services.proj");
    assert.ok(groups.includes("images") && groups.includes("platform"));
    assert.ok(recipeRoots.some((root) => "deploy/base-images/services.proj".startsWith(`${root}/`)));
  });
});
