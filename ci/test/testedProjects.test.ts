import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { type DotnetProject, everyTestProject, projectOwning, referencesOf, testedProjects } from "../plan/testedProjects.ts";

const projects: DotnetProject[] = [
  { directory: "src/Pricing/Pricing.Entities", references: [] },
  { directory: "src/Pricing/Pricing.UseCases", references: ["src/Pricing/Pricing.Entities"] },
  { directory: "src/Instruments/Instruments.Api", references: [] },
  { directory: "tests/Pricing.Entities.Tests", references: ["src/Pricing/Pricing.Entities"] },
  { directory: "tests/Pricing.UseCases.Tests", references: ["src/Pricing/Pricing.UseCases"] },
  { directory: "tests/Concurrency.Scenarios", references: ["src/Pricing/Pricing.UseCases"] },
  { directory: "tests/Concurrency.Tests", references: ["tests/Concurrency.Scenarios"] },
  { directory: "tests/Instruments.Api.IntegrationTests", references: ["src/Instruments/Instruments.Api"] },
];

describe("tested projects", () => {
  it("tests every project that depends, even through others, on a changed project", () => {
    assert.equal(testedProjects(["src/Pricing/Pricing.Entities/OptionChain.cs"], projects), "tests/Concurrency.Scenarios,tests/Concurrency.Tests,tests/Pricing.Entities.Tests,tests/Pricing.UseCases.Tests");
    assert.equal(testedProjects(["src/Instruments/Instruments.Api/Program.cs"], projects), "tests/Instruments.Api.IntegrationTests");
    assert.equal(testedProjects(["tests/Pricing.Entities.Tests/OptionChainTests.cs"], projects), "tests/Pricing.Entities.Tests");
  });

  it("tests nothing for a change outside the .NET code, and everything for a shared .NET input", () => {
    assert.equal(testedProjects(["web/src/App.tsx", "deploy/helm/pricing-platform/values.yaml", "docs/quality.md", "eng/render-deployment.sh"], projects), "");
    for (const shared of ["Directory.Build.props", "Directory.Packages.props", "global.json", "tests/Directory.Build.props", "tests/TestCalendar/TestClock.cs", "tests/ContainerReadiness/ValkeyAnswersPing.cs", "src/BannedSymbols.txt", "api/instruments-api.json", ".editorconfig"]) {
      assert.equal(testedProjects([shared], projects), everyTestProject, shared);
    }
  });

  it("finds the deepest project owning a file", () => {
    assert.equal(projectOwning("src/Pricing/Pricing.Entities/Valuation/Greeks.cs", projects)?.directory, "src/Pricing/Pricing.Entities");
    assert.equal(projectOwning("src/Pricing/README.md", projects), undefined);
  });

  it("reads the project references of a project file, relative to its directory", () => {
    const projectFile = '<Project><ItemGroup><ProjectReference Include="..\\..\\src\\Pricing\\Pricing.Entities\\Pricing.Entities.csproj" /><ProjectReference Include="../Concurrency.Scenarios/Concurrency.Scenarios.csproj"/></ItemGroup></Project>';

    assert.deepEqual(referencesOf("tests/Concurrency.Tests", projectFile), ["src/Pricing/Pricing.Entities", "tests/Concurrency.Scenarios"]);
  });
});
