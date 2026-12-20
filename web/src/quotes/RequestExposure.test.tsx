import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import type { DeskQuotingMessage } from "./quoteStreams";
import { quoteStream } from "./quoteStreams.testkit";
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
  AbsenceHaltAtUnixMilliseconds: null,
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

  it("shows nothing without the desk status or before the request is valued", () => {
    const { rerender } = render(<RequestExposure stream={priced} desk={null} />);
    expect(screen.queryByRole("region")).toBeNull();

    rerender(<RequestExposure stream={quoteStream({ DeskPricing: null })} desk={desk} />);
    expect(screen.queryByRole("region")).toBeNull();
  });
});
