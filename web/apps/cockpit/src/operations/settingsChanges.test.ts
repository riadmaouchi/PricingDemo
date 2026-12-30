import type { DeskVolatilityMarks, PricingParametersRevision } from "../chains/pricingParameters";
import { settingsChangesOf } from "./settingsChanges";

const revision = (version: number, changedAt: string, reason?: string): PricingParametersRevision => ({
  version,
  volatility: 0.55,
  riskFreeRate: 0.04,
  dividendYield: 0,
  forcesVolatility: false,
  forcesCarry: false,
  origin: "Trader",
  changedBy: "alice",
  changedAt,
  ...(reason === undefined ? {} : { reason }),
});

const marks: DeskVolatilityMarks = {
  ExpiryDate: "2026-12-25",
  AtTheMoneyShift: 1.5,
  SkewShift: 0,
  Version: 2,
  Revisions: [
    {
      Version: 2,
      AtTheMoneyShift: 1.5,
      SkewShift: -0.5,
      ChangedBy: "bob",
      ChangedAtUnixMilliseconds: Date.parse("2026-12-03T09:30:00Z"),
      Reason: "fed",
    },
  ],
};

describe("past changes of the settings", () => {
  it("lists parameters and marks together, the latest first, with who, when and why", () => {
    const changes = settingsChangesOf(
      [revision(4, "2026-12-03T09:45:00Z"), revision(3, "2026-12-03T09:00:00Z", "calm market")],
      [marks],
    );

    expect(changes.map(({ kind, by, reason }) => [kind, by, reason])).toEqual([
      ["parameters", "alice", null],
      ["marks", "bob", "fed"],
      ["parameters", "alice", "calm market"],
    ]);
    expect(changes[1]).toMatchObject({ expiryDate: "2026-12-25", atTheMoneyShift: 1.5, skewShift: -0.5 });
    expect(new Set(changes.map((change) => change.key)).size).toBe(3);
  });

  it("has nothing to list when nothing was changed", () => {
    expect(settingsChangesOf([], [{ ...marks, Revisions: [] }])).toEqual([]);
  });
});
