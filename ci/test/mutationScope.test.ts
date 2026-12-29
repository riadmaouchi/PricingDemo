import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { mutatedFileNameOf, mutatePatternOf, mutationScopeOf, mutationSessionsOf, strykerConfigOf, strykerOptionsOf, subjectNameOf, targetsOfGroup } from "../src/mutationScope.ts";

const gateway = { testProject: "tests/Gateway.Tests", project: "Gateway.csproj" };

describe("mutation scope", () => {
  it("names the subject of a test file", () => {
    assert.equal(subjectNameOf("tests/Gateway.Tests/Hubs/ClientBoardViewTests.cs"), "ClientBoardView.cs");
    assert.equal(subjectNameOf("tests/Pricing.Entities.Tests/CompositeSpotPropertiesTests.cs"), "CompositeSpot.cs");
    assert.equal(subjectNameOf("tests/Pricing.Entities.Tests/SmileProperties.cs"), "Smile.cs");
    assert.equal(subjectNameOf("tests/Gateway.Tests/Tests.cs"), null);
    assert.equal(subjectNameOf("tests/Gateway.Tests/DeskWire/WireNames.cs"), null);
  });

  it("shares whole projects out between the groups, and leaves the changed files of a pull request together", () => {
    const grains = { testProject: "tests/Pricing.Grains.Tests", project: "Quoting.Grains.csproj", ownGroup: "mutation-quoting-grains" };
    const targets = [gateway, grains];
    assert.deepEqual(targetsOfGroup(targets, "mutation", "*"), [gateway]);
    assert.deepEqual(targetsOfGroup(targets, "mutation-quoting-grains", "*"), [grains]);
    assert.deepEqual(targetsOfGroup(targets, "mutation", "src/Quoting/Quoting.Grains/HedgeOrderGrain.cs"), targets);
    assert.deepEqual(targetsOfGroup(targets, "", "*"), targets);
  });

  it("mutates the whole project on a full run", () => {
    assert.deepEqual(mutationScopeOf(gateway, "*"), { kind: "wholeProject" });
  });

  it("mutates the changed sources of the project and the subjects of its changed tests, never the whole project", () => {
    const scope = mutationScopeOf(
      gateway,
      "src/Gateway/Gateway/Hubs/ClientOptionChainHub.cs,tests/Gateway.Tests/Hubs/ClientBoardViewTests.cs,src/Pricing/Pricing.Entities/OptionChain.cs",
    );
    assert.deepEqual(scope, { kind: "files", names: ["ClientBoardView.cs", "ClientOptionChainHub.cs"] });
  });

  it("mutates nothing when only tests without a named subject changed", () => {
    assert.deepEqual(mutationScopeOf(gateway, "tests/Gateway.Tests/DeskWire/WireNames.cs"), { kind: "nothing" });
  });

  it("mutates the whole project when no C# file of it changed, as for a project file", () => {
    assert.deepEqual(mutationScopeOf(gateway, "src/Pricing/Pricing.Entities/OptionChain.cs"), { kind: "wholeProject" });
  });

  it("never mutates the composition of a host, which unit tests do not run", () => {
    assert.deepEqual(mutationScopeOf(gateway, "src/Gateway/Gateway/Program.cs,src/Gateway/Gateway/RequestLimits/SharedTokenBuckets.cs"), {
      kind: "files",
      names: ["SharedTokenBuckets.cs"],
    });
    assert.deepEqual(mutationScopeOf(gateway, "src/Gateway/Gateway/Program.cs"), { kind: "nothing" });
  });

  it("never mutates the service registrations of a pull request, unless a test names them", () => {
    const grains = { testProject: "tests/Pricing.Grains.Tests", project: "Quoting.Grains.csproj" };
    const registrations = "src/Quoting/Quoting.Grains/QuotingGrainsServiceCollectionExtensions.cs#25-25";

    assert.deepEqual(mutationScopeOf(grains, registrations), { kind: "nothing" });
    assert.deepEqual(mutationScopeOf(grains, `${registrations},src/Quoting/Quoting.Grains/QuoteStreamGrain.cs#28-28`), {
      kind: "files",
      names: ["QuoteStreamGrain.cs{28..28}"],
    });
    assert.deepEqual(mutationScopeOf(grains, "tests/Pricing.Grains.Tests/QuotingGrainsServiceCollectionExtensionsTests.cs"), {
      kind: "files",
      names: ["QuotingGrainsServiceCollectionExtensions.cs"],
    });
  });
});

describe("mutation sessions", () => {
  it("gives the runner's processes to the projects mutated together, never fewer than two each", () => {
    const together = (count: number) => Array.from({ length: count }, () => gateway);

    assert.equal(mutationSessionsOf(gateway, together(1), 4), 4);
    assert.equal(mutationSessionsOf(gateway, together(2), 4), 2);
    assert.equal(mutationSessionsOf(gateway, together(5), 4), 2);
  });

  it("gives every process to the one slow project, the others being over long before it", () => {
    const grains = { ...gateway, project: "Quoting.Grains.csproj", coverageAnalysis: "perTestInIsolation" as const };

    assert.equal(mutationSessionsOf(grains, [gateway, grains, gateway], 4), 4);
    assert.equal(mutationSessionsOf(gateway, [gateway, grains, gateway], 4), 2);
    assert.equal(mutationSessionsOf(grains, [grains, grains], 4), 2);
  });

  it("runs the tests on the Microsoft Testing Platform, and per test in isolation through a config file where a target asks", () => {
    assert.deepEqual(strykerOptionsOf(gateway), ["--test-runner", "mtp", "--break-at", "80"]);
    assert.equal(strykerConfigOf(gateway), null);
    const isolated = { ...gateway, breakAt: 56, coverageAnalysis: "perTestInIsolation" as const };
    assert.deepEqual(strykerOptionsOf(isolated), ["--test-runner", "mtp", "--config-file", "stryker-isolation.json", "--break-at", "56"]);
    assert.deepEqual(JSON.parse(strykerConfigOf(isolated) ?? "{}"), { "stryker-config": { "coverage-analysis": "perTestInIsolation" } });
  });
  it("mutates only the lines a pull request changed in a source, and a whole file when a test names it", () => {
    const grains = { testProject: "tests/Pricing.Grains.Tests", project: "Quoting.Grains.csproj" };

    assert.deepEqual(
      mutationScopeOf(grains, "src/Quoting/Quoting.Grains/QuoteBlotterGrain.cs#29-29+177-184,src/Quoting/Quoting.Grains/QuoteStreamActions.cs#1-25"),
      { kind: "files", names: ["QuoteBlotterGrain.cs{177..184}", "QuoteBlotterGrain.cs{29..29}", "QuoteStreamActions.cs{1..25}"] },
    );
    assert.deepEqual(
      mutationScopeOf(grains, "src/Quoting/Quoting.Grains/FollowedRequests.cs#10-12,tests/Pricing.Grains.Tests/FollowedRequestsTests.cs"),
      { kind: "files", names: ["FollowedRequests.cs"] },
    );
    assert.deepEqual(mutationScopeOf(grains, "src/Quoting/Quoting.Grains/QuoteBlotterGrain.cs#bad"), { kind: "files", names: ["QuoteBlotterGrain.cs"] });
    assert.equal(mutatedFileNameOf("QuoteBlotterGrain.cs{29..29}"), "QuoteBlotterGrain.cs");
    assert.equal(mutatedFileNameOf("QuoteBlotterGrain.cs"), "QuoteBlotterGrain.cs");
  });

  it("gives Stryker.NET the characters of the changed lines, since it reads a span as characters and not as lines", () => {
    const source = "first\nsecond\nthird\nfourth";
    const mutatedText = (name: string, text: string) => {
      const [, first, last] = /\{(\d+)\.\.(\d+)\}$/.exec(mutatePatternOf(name, text)) ?? [];
      return text.replace(/^\uFEFF/, "").slice(Number(first), Number(last));
    };

    assert.equal(mutatePatternOf("Smile.cs{2..3}", source), "**/Smile.cs{6..19}");
    assert.equal(mutatedText("Smile.cs{1..1}", source), "first\n");
    assert.equal(mutatedText("Smile.cs{2..3}", source), "second\nthird\n");
    assert.equal(mutatedText("Smile.cs{4..4}", source), "fourth");
    assert.equal(mutatedText("Smile.cs{2..2}", `\uFEFF${source}`), "second\n");
    assert.equal(mutatePatternOf("Smile.cs", source), "**/Smile.cs");
  });
});
