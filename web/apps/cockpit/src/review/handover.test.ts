import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { describe, expect, it } from "vitest";
import type { DeskPosition } from "../positions/positionMarks";
import { draftOf, type ProposedLine, saysSomething, sensitivePositionsOf } from "./handover";

const now = Date.UTC(2026, 11, 3, 10);

const deskWith = (deltas: Record<string, string>) =>
  ({
    Exposure: Object.entries(deltas).map(([UnderlyingSymbol, DollarDelta]) => ({
      UnderlyingSymbol,
      DollarDelta,
      VegaPerVolatilityPoint: "0",
    })),
    NetVegaPerVolatilityPoint: "100",
    MaximumNetDollarDeltaPerUnderlying: "100",
    MaximumNetVegaPerVolatilityPoint: "100",
    WorstStressLoss: "0",
    MaximumStressLoss: "100",
    LargestExpiryVega: null,
    MaximumNetVegaPerExpiry: "100",
    LargestNearExpiryLoss: null,
    NearExpiryLossToWarnAt: "100",
  }) as unknown as DeskQuotingMessage;

const held = (optionId: string, underlyingSymbol: string, expiryDate: string, netQuantity: number): DeskPosition => ({
  optionId,
  underlyingSymbol,
  expiryDate,
  strike: 60_000,
  right: "Call",
  netQuantity,
  averageOpenPrice: 1,
  realizedProfitAndLoss: 0,
  tradeCount: 1,
  lastTradedAt: null,
});

const line = (key: string, subject = key, detail = "2 contracts"): ProposedLine => ({
  key,
  kind: "Position",
  subject,
  detail,
});

describe("handover of the desk", () => {
  it("names the positions about to expire, then those of an underlying close to its limit, the largest first", () => {
    const sensitive = sensitivePositionsOf(
      [
        held("small", "BTC", "2027-01-29", 3),
        held("large", "BTC", "2027-01-29", -30),
        held("quiet", "ETH", "2027-01-29", 500),
        held("soon", "ETH", "2026-12-05", 1),
        held("later", "ETH", "2026-12-06", 1),
        held("closed", "BTC", "2026-12-04", 0),
        held("expired", "BTC", "2026-12-03", 5),
      ],
      deskWith({ BTC: "-80", ETH: "79" }),
      now,
    );

    expect(sensitive.map(({ position, reason }) => [position.optionId, reason])).toEqual([
      ["soon", "nearExpiry"],
      ["large", "deltaLimit"],
      ["small", "deltaLimit"],
    ]);
  });

  it("names ten positions at most", () => {
    const positions = Array.from({ length: 11 }, (_, index) => held(`${index}`, "BTC", "2026-12-04", index + 1));

    expect(sensitivePositionsOf(positions, deskWith({}), now)).toHaveLength(10);
  });

  it("sends the text trimmed and the lines the trader kept, within what the gateway accepts", () => {
    const draft = draftOf(
      "id",
      "  Watch  ",
      [line("a"), line("b"), line("c", "s".repeat(201), "d".repeat(201))],
      new Set(["b"]),
    );

    expect(draft).toEqual({
      id: "id",
      text: "Watch",
      lines: [
        { kind: "Position", subject: "a", detail: "2 contracts" },
        { kind: "Position", subject: "s".repeat(200), detail: "d".repeat(200) },
      ],
    });
    const many = Array.from({ length: 51 }, (_, index) => line(`${index}`));
    expect(draftOf("id", "", many, new Set()).lines).toHaveLength(50);
  });

  it("says something with a text or a line", () => {
    expect(saysSomething({ text: "", lines: [] })).toBe(false);
    expect(saysSomething({ text: "a", lines: [] })).toBe(true);
    expect(saysSomething({ text: "", lines: [line("a")] })).toBe(true);
  });
});
