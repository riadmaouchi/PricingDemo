import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { capacityProjection, footprintOf, footprintOverspent, sampleOf } from "../platformFootprint.ts";

describe("platform footprint", () => {
  it("sums each followed container over the nodes and ignores the others", () => {
    const stat = (name: string, nanoCores: number, bytes: number) => ({ attributes: { metadata: { name } }, cpu: { usageNanoCores: { value: nanoCores } }, memory: { workingSetBytes: { value: bytes } } });

    const sample = sampleOf([{ stats: [stat("gateway", 100_000_000, 100 * 2 ** 20), stat("coredns", 1, 1)] }, { stats: [stat("gateway", 50_000_000, 50 * 2 ** 20)] }, {}]);

    assert.deepEqual([...sample], [["gateway", { cores: 0.15000000000000002, mebibytes: 150 }]]);
  });

  it("averages each container over the samples", () => {
    const samples = [new Map([["gateway", { cores: 0.1, mebibytes: 150 }], ["pricing-silo", { cores: 0.2, mebibytes: 210 }]]), new Map([["gateway", { cores: 0.3, mebibytes: 170 }]])];

    assert.deepEqual(footprintOf(samples), { gateway: { cores: 0.2, mebibytes: 160 }, "pricing-silo": { cores: 0.2, mebibytes: 210 } });
  });

  it("reports a container above its memory or CPU ceiling", () => {
    const budget = { gateway: { cores: 0.1, mebibytes: 100 } };

    assert.deepEqual(footprintOverspent(budget, { gateway: { cores: 0.2, mebibytes: 131 } }), []);
    assert.deepEqual(footprintOverspent(budget, { gateway: { cores: 0.21, mebibytes: 131.1 } }), ["gateway: 131.1 MiB at rest, budget 100.0 MiB (ceiling 131.0)", "gateway: 0.21 core at rest, budget 0.1 core (ceiling 0.200)"]);
  });

  it("reports new and missing containers", () => {
    assert.deepEqual(footprintOverspent({ gateway: { cores: 0.1, mebibytes: 100 } }, { web: { cores: 0, mebibytes: 8 } }), ["web: no footprint budget yet (8.0 MiB, 0.0 core); record it with --record", "gateway: budgeted but not running"]);
  });

  it("projects feeders and silos from a measured platform", () => {
    const measurement = { listings: 1_000, instruments: 1_000, feeder: { cores_per_replica: 0.5, mebibytes_per_replica: 300, fixed_mebibytes: 100 }, silo: { cores: 2, mebibytes: 1_124, fixed_mebibytes: 100 } };

    assert.deepEqual(capacityProjection(measurement, 100_000, 1, 4), {
      instruments: 100_000,
      listings: 100_000,
      feeder_replicas: 8,
      cores_per_feeder: 12.5,
      gibibytes_per_feeder: 4.98,
      silo_cores: 200,
      silo_gibibytes: 100.1,
      silos_at_4_cores: 50,
    });
  });
});
