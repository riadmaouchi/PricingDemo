import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { mutationArtifactsOldestFirst } from "../src/latestMutationReports.ts";

const artifact = (name: string, runId: number, createdAt: string) => ({ name, runId, createdAt });

describe("latest mutation reports", () => {
  it("reads the mutation reports of every group from the oldest night to the newest, so the newest result of a project is kept", () => {
    const read = mutationArtifactsOldestFirst([
      artifact("reports-mutation", 3, "2026-12-29T02:00:00Z"),
      artifact("reports-quality", 3, "2026-12-29T02:10:00Z"),
      artifact("reports-mutation-pricing-grains", 3, "2026-12-29T03:00:00Z"),
      artifact("reports-desk-mutation", 2, "2026-12-28T02:00:00Z"),
      artifact("reports-mutation", 1, "2026-12-27T02:00:00Z"),
    ]);

    assert.deepEqual(
      read.map(({ name, runId }) => `${name} ${runId}`),
      ["reports-mutation 1", "reports-desk-mutation 2", "reports-mutation 3", "reports-mutation-pricing-grains 3"],
    );
  });
});
