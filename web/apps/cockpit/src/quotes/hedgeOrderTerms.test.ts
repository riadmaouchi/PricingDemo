import { hedgeOrderTermsOf, type TypedHedgeOrder } from "./hedgeOrderTerms";

const typed = (order: Partial<TypedHedgeOrder>): TypedHedgeOrder => ({
  strategy: "Twap",
  duration: "30",
  limit: "",
  participation: "10",
  shown: "",
  ...order,
});

describe("terms of a hedge worked over time", () => {
  it("needs a duration only, and keeps what other strategies ask for out of the order", () => {
    expect(hedgeOrderTermsOf(typed({ participation: "abc", shown: "abc" }), "fr")).toEqual({
      Strategy: "Twap",
      DurationInMinutes: 30,
      LimitPrice: null,
      ParticipationRate: null,
      ShownSize: null,
    });
  });

  it("reads the limit in the language of the trader", () => {
    expect(hedgeOrderTermsOf(typed({ limit: "60000,5" }), "fr")).toMatchObject({ LimitPrice: "60000.5" });
    expect(hedgeOrderTermsOf(typed({ limit: "60,000.5" }), "en")).toMatchObject({ LimitPrice: "60000.5" });
  });

  it("follows the share of the volume the trader gives", () => {
    expect(hedgeOrderTermsOf(typed({ strategy: "Pov", participation: "20" }), "fr")).toMatchObject({
      Strategy: "Pov",
      ParticipationRate: "0.2",
    });
  });

  it("rests at its limit and shows the size asked, or all of it", () => {
    const resting = typed({ strategy: "Resting", limit: "59000" });
    expect(hedgeOrderTermsOf(resting, "fr")).toMatchObject({ LimitPrice: "59000", ShownSize: null });
    expect(hedgeOrderTermsOf({ ...resting, shown: "0,5" }, "fr")).toMatchObject({ ShownSize: "0.5" });
  });

  it.each([
    ["hedgeOrderInvalid", typed({ duration: "" })],
    ["hedgeOrderInvalid", typed({ limit: "abc" })],
    ["hedgeParticipationInvalid", typed({ strategy: "Pov", participation: "80" })],
    ["hedgeRestingInvalid", typed({ strategy: "Resting" })],
    ["hedgeRestingInvalid", typed({ strategy: "Resting", limit: "59000", shown: "abc" })],
  ] as const)("is refused as %s when the trader typed %j", (refusal, order) => {
    expect(hedgeOrderTermsOf(order, "fr")).toBe(refusal);
  });
});
