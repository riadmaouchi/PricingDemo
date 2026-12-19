import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { benchmarkClassOf, benchmarksCoveringChanges } from "../plan/benchmarkSelection.ts";
import { benchmarkFilterOf } from "../src/benchmarkFilter.ts";

const benchmarks = [
  benchmarkClassOf("CompositeSpotBenchmarks.cs", "using BenchmarkDotNet.Attributes;\nusing Pricing.Entities;\n\nnamespace Pricing.Benchmarks;"),
  benchmarkClassOf("TraderBoardWireBenchmarks.cs", "using Gateway.OptionChainStreaming;\nusing static Pricing.Entities.Spot;\n"),
  benchmarkClassOf("VenueOptionTickerParsingBenchmarks.cs", "using MarketData.Adapters.Venues;\n"),
];

describe("benchmark selection", () => {
  it("reads the namespaces a benchmark class uses", () => {
    assert.deepEqual(benchmarks[1], { name: "TraderBoardWireBenchmarks", namespaces: ["Gateway.OptionChainStreaming", "Pricing.Entities.Spot"] });
  });

  it("runs the benchmarks that use a project a pull request changes, and a changed benchmark itself", () => {
    assert.deepEqual(benchmarksCoveringChanges(["src/Pricing/Pricing.Entities/CompositeSpot.cs"], benchmarks), ["CompositeSpotBenchmarks", "TraderBoardWireBenchmarks"]);
    assert.deepEqual(benchmarksCoveringChanges(["src/MarketData/MarketData.Adapters/Venues/Okx.cs", "benchmarks/Pricing.Benchmarks/CompositeSpotBenchmarks.cs"], benchmarks), [
      "CompositeSpotBenchmarks",
      "VenueOptionTickerParsingBenchmarks",
    ]);
  });

  it("runs none for changes no benchmark uses, nor for a project whose name only starts like a used one", () => {
    assert.deepEqual(benchmarksCoveringChanges(["src/Positions/Positions.Entities/OptionPosition.cs", "docs/benchmarks.md", "src/Pricing/Pricing.Entities/Pricing.Entities.csproj"], benchmarks), []);
    assert.deepEqual(benchmarksCoveringChanges(["src/Gateway/Gateway/Program.cs"], [benchmarkClassOf("X.cs", "using GatewayTools;")]), []);
  });

  it("filters BenchmarkDotNet on the selected classes, or runs everything", () => {
    assert.deepEqual(benchmarkFilterOf(["CompositeSpotBenchmarks"]), ["*.CompositeSpotBenchmarks.*"]);
    assert.deepEqual(benchmarkFilterOf([]), ["*"]);
  });
});
