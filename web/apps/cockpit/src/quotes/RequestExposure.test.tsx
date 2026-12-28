import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { RequestExposure } from "./RequestExposure";

const desk: DeskQuotingMessage = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  HaltedBy: null,
  Reason: null,
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-4000000", VegaPerVolatilityPoint: "-1000" }],
  NetVegaPerVolatilityPoint: "-1000",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "250000",
  WorstStressLoss: "0",
  MaximumStressLoss: "5000000",
  LargestExpiryVega: null,
  MaximumNetVegaPerExpiry: "150000",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100000",
  AwaitedHedges: null,
  AbsenceHaltAtUnixMilliseconds: null,
  LiftedHalts: [],
  LimitRaises: [],
  Hedges: null,
};

const priced = quoteStream({
  UnderlyingSymbol: "BTC",
  DeskPricing: {
    VolatilityShift: 0,
    PricedWith: [],
    DeskDollarDeltaIfClientBuys: "-1500000",
    DeskVegaIfClientBuys: "-300",
  },
});

describe("RequestExposure", () => {
  it("shows the delta and vega each side of the client would leave the desk with, beyond the limit in red", () => {
    render(<RequestExposure stream={priced} desk={desk} />);

    const section = screen.getByRole("region", { name: i18next.t("riskStrip.ifTraded") });
    const [buys, sells] = within(section).getAllByRole("listitem");
    expect(buys).toHaveTextContent(i18next.t("riskStrip.ifBuys"));
    expect(buys?.querySelector('[data-level="beyond"]')).not.toBeNull();
    expect(sells).toHaveTextContent(i18next.t("riskStrip.ifSells"));
    expect(sells?.querySelector('[data-level="beyond"]')).toBeNull();
  });

  it("draws each greek after the trade as a bar against its limit, full beyond it, named by its figure", () => {
    render(<RequestExposure stream={priced} desk={desk} />);

    const bars = screen.getAllByRole("meter");
    expect(bars).toHaveLength(4);
    const [buyDelta, buyVega, sellDelta] = bars;
    expect(buyDelta).toHaveAttribute("value", "1");
    expect(buyDelta).toHaveAttribute("data-level", "beyond");
    expect(buyDelta).toHaveAccessibleName(/5\s500\s000/);
    expect(Number(buyVega?.getAttribute("value"))).toBeCloseTo(0.0052);
    expect(Number(sellDelta?.getAttribute("value"))).toBeCloseTo(0.5);
    expect(sellDelta).toHaveAttribute("high", "1");
    expect(sellDelta).toHaveAttribute("low", "0.8");
  });

  it("shows nothing without the desk status or before the request is valued", () => {
    const { rerender } = render(<RequestExposure stream={priced} desk={null} />);
    expect(screen.queryByRole("region")).toBeNull();

    rerender(<RequestExposure stream={quoteStream({ DeskPricing: null })} desk={desk} />);
    expect(screen.queryByRole("region")).toBeNull();
  });
});
