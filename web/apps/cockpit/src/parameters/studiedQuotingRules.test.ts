import { GatewayRequestError } from "@pricing/desk-kit/gateway/gatewayRequests";
import type { AutoPricingRulesMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import {
  firstStudyDraftOf,
  quotingRulesStudyOf,
  spreadChangeOf,
  studyFailureOf,
  studyRefreshOf,
} from "./studiedQuotingRules";

const now = Date.UTC(2026, 11, 25, 0, 30);

const desk = {
  Rules: [],
  IsFromConfiguration: true,
  ChangedBy: null,
  ChangedAtUnixMilliseconds: null,
  ClientTiers: [{ ClientId: "client", Tier: "Gold" }],
} as unknown as AutoPricingRulesMessage;

const draft = { underlyingSymbol: "BTC", firstDay: "2026-12-21", lastDay: "2026-12-24", spreadChanges: ["", "2"] };

describe("the study of pricing rules asked by a trader", () => {
  it("starts from the five days that ended yesterday", () => {
    expect(firstStudyDraftOf("BTC", now)).toEqual({
      underlyingSymbol: "BTC",
      firstDay: "2026-12-20",
      lastDay: "2026-12-24",
      spreadChanges: ["1", "2", "3"],
    });
  });

  it("replays the rules in force, then with each half spread change, under the tiers of the desk", () => {
    const study = quotingRulesStudyOf(draft, desk, now);
    expect(study).toMatchObject({
      underlyingSymbol: "BTC",
      firstDay: "2026-12-21",
      lastDay: "2026-12-24",
      clientTiers: { client: "Gold" },
      settings: [{ rules: [{ halfSpreadInTicks: 1 }] }, { rules: [{ halfSpreadInTicks: 3 }] }],
    });
    expect(typeof study === "string" ? [] : study.settings.map(({ rules }) => spreadChangeOf(rules))).toEqual([0, 2]);
    expect(spreadChangeOf([])).toBe(0);
  });

  it.each([
    [{ firstDay: "2026-12-11" }, null],
    [{ firstDay: "2026-12-10" }, "days"],
    [{ firstDay: "2026-12-24" }, null],
    [{ firstDay: "2026-12-25" }, "days"],
    [{ firstDay: "" }, "days"],
    [{ lastDay: "2026-12-25" }, "notOver"],
    [{ spreadChanges: ["-1"] }, "spreadChange"],
  ])("answers %o with %s", (changed, problem) => {
    const study = quotingRulesStudyOf({ ...draft, ...changed }, desk, now);
    expect(typeof study === "string" ? study : null).toBe(problem);
  });

  it("reads the latest study again every five seconds until it is finished", () => {
    expect(studyRefreshOf([{ isFinished: false }, { isFinished: true }])).toBe(5_000);
    expect(studyRefreshOf([{ isFinished: true }, { isFinished: false }])).toBe(false);
    expect(studyRefreshOf([])).toBe(false);
    expect(studyRefreshOf(undefined)).toBe(false);
  });

  it.each([
    [new GatewayRequestError(409, "/"), "unfinished"],
    [new GatewayRequestError(503, "/"), "unavailable"],
    [new GatewayRequestError(400, "/"), "failed"],
    [new Error("offline"), "failed"],
  ])("names the failure %s", (error, failure) => {
    expect(studyFailureOf(error)).toBe(failure);
  });
});
