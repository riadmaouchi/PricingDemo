import { describe, expect, it } from "vitest";
import {
  changeOf,
  deskMarksChangeOf,
  deskMarksDraftOf,
  deskMarksRejectionOf,
  draftOf,
  inputSourceOf,
  pricingInputsQueryKey,
  pricingParametersQueryKey,
  pricingParametersRevisionsQueryKey,
  type UnderlyingPricingParameters,
} from "./pricingParameters";

const parameters: UnderlyingPricingParameters = {
  underlyingSymbol: "BTC",
  volatility: 0.5525,
  riskFreeRate: 0.0412,
  dividendYield: 0,
  version: 7,
  updatedAt: "2026-12-03T09:00:00Z",
  forcesVolatility: true,
  forcesCarry: false,
  origin: "Trader",
  changedBy: "alice",
};

describe("pricing parameters draft", () => {
  it("shows the parameters as percents with what they force", () => {
    expect(draftOf(parameters)).toEqual({
      volatilityPercent: "55.25",
      riskFreeRatePercent: "4.12",
      dividendYieldPercent: "0",
      forcesVolatility: true,
      forcesCarry: false,
      reason: "",
    });
  });

  it("turns a draft back into fractions for the version it was read from, accepting a decimal comma", () => {
    const outcome = changeOf({ ...draftOf(parameters), volatilityPercent: "60,5", forcesCarry: true }, 7);

    expect(outcome).toEqual({
      change: {
        volatility: 0.605,
        riskFreeRate: 0.0412,
        dividendYield: 0,
        expectedVersion: 7,
        forcesVolatility: true,
        forcesCarry: true,
        reason: null,
      },
      problems: [],
    });
  });

  it.each([
    [{ volatilityPercent: "0" }, ["volatility"]],
    [{ volatilityPercent: "500.1" }, ["volatility"]],
    [{ volatilityPercent: "abc" }, ["volatility"]],
    [{ riskFreeRatePercent: "-10.1" }, ["riskFreeRate"]],
    [{ riskFreeRatePercent: "100.1" }, ["riskFreeRate"]],
    [{ dividendYieldPercent: "" }, ["dividendYield"]],
    [
      { volatilityPercent: "", riskFreeRatePercent: "x", dividendYieldPercent: "101" },
      ["volatility", "riskFreeRate", "dividendYield"],
    ],
  ])("refuses %o and names every field outside its range", (edit, problems) => {
    expect(changeOf({ ...draftOf(parameters), ...edit }, 7)).toEqual({ change: null, problems });
  });

  it("reads a figure surrounded by spaces and refuses anything around the figure", () => {
    expect(changeOf({ ...draftOf(parameters), volatilityPercent: " 55 " }, 7).problems).toEqual([]);
    expect(changeOf({ ...draftOf(parameters), volatilityPercent: "a55" }, 7).problems).toEqual(["volatility"]);
    expect(changeOf({ ...draftOf(parameters), volatilityPercent: "55a" }, 7).problems).toEqual(["volatility"]);
    expect(changeOf({ ...draftOf(parameters), volatilityPercent: "5." }, 7).problems).toEqual(["volatility"]);
  });

  it("accepts the bounds themselves", () => {
    const outcome = changeOf(
      { ...draftOf(parameters), volatilityPercent: "500", riskFreeRatePercent: "-10", dividendYieldPercent: "100" },
      7,
    );

    expect(outcome.problems).toEqual([]);
  });

  it("reads any unknown engine source as the desk parameters", () => {
    expect(
      ["Smile", "PutCallParity", "Futures", "ForcedByTheDesk", "Parameters", "Something"].map(inputSourceOf),
    ).toEqual(["Smile", "PutCallParity", "Futures", "ForcedByTheDesk", "Parameters", "Parameters"]);
  });
});

describe("pricing parameters cache", () => {
  it("keeps the inputs of each chain, the parameters of each underlying and the history of each version apart", () => {
    expect(pricingInputsQueryKey("BTC", "2026-12-25")).toEqual(["pricing-inputs", "BTC", "2026-12-25"]);
    expect(pricingParametersQueryKey("ETH")).toEqual(["pricing-parameters", "ETH"]);
    expect(pricingParametersRevisionsQueryKey("ETH", 4)).toEqual(["pricing-parameters", "ETH", "revisions", 4]);
  });
});

describe("desk marks rejections", () => {
  it("names the refusals of the desk guards and nothing else", () => {
    expect(["ReasonRequired", "ChangeTooLarge", "ReasonTooLong", "OutOfRange"].map(deskMarksRejectionOf)).toEqual([
      "ReasonRequired",
      "ChangeTooLarge",
      "ReasonTooLong",
      "OutOfRange",
    ]);
    expect(deskMarksRejectionOf("VersionConflict")).toBeNull();
    expect(deskMarksRejectionOf(null)).toBeNull();
  });
});

describe("desk marks draft", () => {
  it("reads points, accepts the bounds and names every field beyond them", () => {
    expect(deskMarksChangeOf({ atTheMoneyShift: " 1,5 ", skewShift: "-20", reason: "" })).toEqual({
      atTheMoneyShift: 1.5,
      skewShift: -20,
      reason: null,
      problems: [],
    });
    expect(deskMarksChangeOf({ atTheMoneyShift: "3", skewShift: "0", reason: "  earnings  " })).toEqual({
      atTheMoneyShift: 3,
      skewShift: 0,
      reason: "earnings",
      problems: [],
    });
    expect(deskMarksChangeOf({ atTheMoneyShift: "30", skewShift: "20", reason: "" }).problems).toEqual([]);
    expect(deskMarksChangeOf({ atTheMoneyShift: "30.5", skewShift: "x", reason: "" }).problems).toEqual([
      "atTheMoneyShift",
      "skewShift",
    ]);
    expect(deskMarksChangeOf({ atTheMoneyShift: "-31", skewShift: "20.1", reason: "" }).problems).toEqual([
      "atTheMoneyShift",
      "skewShift",
    ]);
  });

  it("shows the marks the desk holds", () => {
    expect(
      deskMarksDraftOf({ ExpiryDate: "2027-03-26", AtTheMoneyShift: 2, SkewShift: -0.5, Version: 3, Revisions: [] }),
    ).toEqual({
      atTheMoneyShift: "2",
      skewShift: "-0.5",
      reason: "",
    });
  });
});
