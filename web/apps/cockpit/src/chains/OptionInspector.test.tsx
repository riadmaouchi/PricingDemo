import type { OptionSideValues, StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { OptionInspector } from "./OptionInspector";

const formatters = formattersFor("fr");
const shown = (text: string) => text.replace(/\s+/g, " ");

function side(overrides: Partial<OptionSideValues> = {}): OptionSideValues {
  return {
    TheoreticalValue: 2_450,
    Delta: 0.52,
    Gamma: 0.0001,
    Vega: 85.2,
    Theta: -41.3,
    Rho: 12.4,
    BidPrice: 2_400,
    AskPrice: 2_500,
    BidImpliedVolatility: 0.541,
    MidImpliedVolatility: 0.548,
    AskImpliedVolatility: 0.556,
    MarkImpliedVolatility: 0.549,
    TickSize: 5,
    BidAmount: 32.3,
    AskAmount: 23.1,
    ModelVolatility: 0.55,
    BidVenue: Number.NaN,
    AskVenue: Number.NaN,
    DeskFairValue: Number.NaN,
    DeskVolatility: Number.NaN,
    ...overrides,
  };
}

function row(overrides: Partial<StrikeRow> = {}): StrikeRow {
  return {
    strike: 60_000,
    moneyness: "at-the-money",
    call: side(),
    put: null,
    callOptionId: "call-60",
    putOptionId: "put-60",
    ...overrides,
  };
}

const marketMeasures = [
  "TheoreticalValue",
  "BidPrice",
  "AskPrice",
  "BidAmount",
  "AskAmount",
  "FairVersusMid",
  "BidImpliedVolatility",
  "MidImpliedVolatility",
  "AskImpliedVolatility",
  "ModelVolatility",
  "MarkImpliedVolatility",
];
const greekMeasures = ["Delta", "Gamma", "Vega", "Theta", "Rho"];
const call = () => i18next.t("inspector.call");
const put = () => i18next.t("inspector.put");

function inspector() {
  return screen.getByRole("region", { name: i18next.t("inspector.region") });
}

function measureRow(measure: string): HTMLElement {
  const found = within(inspector())
    .getAllByRole("row")
    .find((candidate) => within(candidate).queryByRole("rowheader")?.textContent === i18next.t(`measures.${measure}`));
  if (!found) {
    throw new Error(`no row ${measure}`);
  }
  return found;
}

const valuesOf = (measure: string) =>
  within(measureRow(measure))
    .getAllByRole("cell")
    .map((cell) => cell.textContent);
const gauge = (label: string) => screen.getByTestId(`position-${label}`);

describe("option inspector", () => {
  it("asks for a strike when none is picked", () => {
    render(<OptionInspector row={null} underlyingSymbol="BTC" expiryLabel="25 déc. 26" />);

    expect(within(inspector()).getByText(i18next.t("inspector.title"))).toHaveClass("panel-title");
    expect(within(inspector()).getByText(i18next.t("inspector.hint"))).toHaveClass("panel-hint");
    expect(within(inspector()).queryByRole("table")).toBeNull();
  });

  it("names the option and badges the moneyness, the at-the-money strike first", () => {
    const { rerender } = render(<OptionInspector row={row()} underlyingSymbol="ETH" expiryLabel="25 déc. 26" />);

    expect(within(inspector()).getByText(shown(`ETH · 25 déc. 26 · ${formatters.price.format(60_000)}`))).toHaveClass(
      "inspector-title",
    );
    expect(within(inspector()).getByText(i18next.t("inspector.moneyness.at-the-money"))).toHaveAttribute(
      "data-variant",
      "default",
    );

    rerender(
      <OptionInspector row={row({ moneyness: "in-the-money-put" })} underlyingSymbol="ETH" expiryLabel="25 déc. 26" />,
    );

    expect(within(inspector()).getByText(i18next.t("inspector.moneyness.in-the-money-put"))).toHaveAttribute(
      "data-variant",
      "secondary",
    );
  });

  it("offers no price request without a way to request one", () => {
    render(<OptionInspector row={row()} underlyingSymbol="BTC" expiryLabel="25 déc. 26" />);

    expect(screen.queryByText(i18next.t("quotes.requestLabel"))).toBeNull();
  });

  it("requests a price on the call or the put of the strike, only for the rights the chain lists", () => {
    const onRequestQuote = vi.fn();
    const strike = formatters.strike.format(60_000);
    const { rerender } = render(
      <OptionInspector row={row()} underlyingSymbol="BTC" expiryLabel="25 déc. 26" onRequestQuote={onRequestQuote} />,
    );

    expect(screen.getByText(i18next.t("quotes.requestLabel"))).toHaveClass("inspector-quote-requests-label");
    const callRequest = screen.getByRole("button", { name: i18next.t("quotes.requestFor", { right: call(), strike }) });
    const putRequest = screen.getByRole("button", { name: i18next.t("quotes.requestFor", { right: put(), strike }) });
    expect(callRequest).toHaveTextContent(call());
    expect(callRequest).toHaveClass("inspector-request", "inspector-request--call");
    expect(putRequest).toHaveTextContent(put());
    expect(putRequest).toHaveClass("inspector-request--put");

    fireEvent.click(callRequest);
    fireEvent.click(putRequest);

    expect(onRequestQuote.mock.calls).toEqual([["call"], ["put"]]);

    rerender(
      <OptionInspector
        row={row({ putOptionId: undefined })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
        onRequestQuote={onRequestQuote}
      />,
    );
    expect(screen.queryByRole("button", { name: i18next.t("quotes.requestFor", { right: put(), strike }) })).toBeNull();
    expect(
      screen.getByRole("button", { name: i18next.t("quotes.requestFor", { right: call(), strike }) }),
    ).toBeInTheDocument();

    rerender(
      <OptionInspector
        row={row({ callOptionId: undefined })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
        onRequestQuote={onRequestQuote}
      />,
    );
    expect(
      screen.queryByRole("button", { name: i18next.t("quotes.requestFor", { right: call(), strike }) }),
    ).toBeNull();
  });

  it("lists the market measures first, then the greeks on their tab, and stays on a tab clicked twice", () => {
    render(<OptionInspector row={row()} underlyingSymbol="BTC" expiryLabel="25 déc. 26" />);
    const shownMeasures = () =>
      within(inspector())
        .getAllByRole("rowheader")
        .map((header) => header.textContent);
    const tabs = inspector().querySelector(`[aria-label="${i18next.t("inspector.tabs")}"]`) as HTMLElement;
    expect(tabs).toHaveClass("inspector-tabs");

    expect(shownMeasures()).toEqual(marketMeasures.map((measure) => i18next.t(`measures.${measure}`)));
    expect(
      within(inspector())
        .getAllByRole("columnheader")
        .map((header) => header.textContent),
    ).toEqual([i18next.t("inspector.measure"), call(), put()]);
    expect(screen.getByRole("region", { name: i18next.t("position.title") })).toBeInTheDocument();

    fireEvent.click(within(tabs).getByRole("radio", { name: i18next.t("inspector.greeksTab") }));

    expect(shownMeasures()).toEqual(greekMeasures.map((measure) => i18next.t(`measures.${measure}`)));
    expect(screen.queryByRole("region", { name: i18next.t("position.title") })).toBeNull();

    fireEvent.click(within(tabs).getByRole("radio", { name: i18next.t("inspector.greeksTab") }));

    expect(shownMeasures()).toEqual(greekMeasures.map((measure) => i18next.t(`measures.${measure}`)));

    fireEvent.click(within(tabs).getByRole("radio", { name: i18next.t("inspector.marketTab") }));

    expect(shownMeasures()).toEqual(marketMeasures.map((measure) => i18next.t(`measures.${measure}`)));
  });

  it("formats each measure as a trader reads it, and a dash for a side the chain does not list", () => {
    render(<OptionInspector row={row()} underlyingSymbol="BTC" expiryLabel="25 déc. 26" />);

    expect(valuesOf("TheoreticalValue")).toEqual([formatters.price.format(2_450), "—"]);
    expect(valuesOf("BidPrice")).toEqual([formatters.price.format(2_400), "—"]);
    expect(valuesOf("AskPrice")).toEqual([formatters.price.format(2_500), "—"]);
    expect(valuesOf("BidAmount")).toEqual([formatters.amount.format(32.3), "—"]);
    expect(valuesOf("AskAmount")).toEqual([formatters.amount.format(23.1), "—"]);
    expect(valuesOf("FairVersusMid")).toEqual([formatters.price.format(0), "—"]);
    expect(valuesOf("MidImpliedVolatility")).toEqual([formatters.volatility.format(0.548), "—"]);
    expect(valuesOf("ModelVolatility")).toEqual([formatters.volatility.format(0.55), "—"]);

    fireEvent.click(within(inspector()).getByRole("radio", { name: i18next.t("inspector.greeksTab") }));

    expect(valuesOf("Delta")).toEqual([formatters.greek.format(0.52), "—"]);
    expect(valuesOf("Gamma")).toEqual([formatters.gamma.format(0.0001), "—"]);
    expect(valuesOf("Vega")).toEqual([formatters.price.format(85.2), "—"]);
    expect(valuesOf("Theta")).toEqual([formatters.price.format(-41.3), "—"]);
    expect(valuesOf("Rho")).toEqual([formatters.price.format(12.4), "—"]);
  });

  it("measures the theoretical value against the mid of the market", () => {
    render(
      <OptionInspector
        row={row({ call: side({ TheoreticalValue: 2_480 }), put: side({ BidPrice: 0 }) })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
      />,
    );

    expect(valuesOf("FairVersusMid")).toEqual([formatters.price.format(30), "—"]);
  });

  it("places the fair value inside the spread of each side, with its gap in ticks and in volatility points", () => {
    render(
      <OptionInspector
        row={row({ put: side({ TheoreticalValue: 2_475, ModelVolatility: 0.6 }) })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
      />,
    );

    const callGauge = gauge(call());
    expect(within(callGauge).getByText(call())).toHaveClass("position-gauge-side");
    expect(within(callGauge).getByText(i18next.t("position.inside"))).toHaveClass(
      "position-gauge-place",
      "position-gauge-place--inside",
    );
    expect(callGauge.querySelector(".position-gauge-fair")).toHaveStyle({ left: "50%" });
    expect(callGauge.querySelector(".position-gauge-track")).toHaveAttribute("aria-hidden", "true");
    expect(
      within(callGauge).getByText(shown(i18next.t("position.ticks", { ticks: formatters.price.format(0) }))),
    ).toBeInTheDocument();
    expect(
      within(callGauge).getByText(
        shown(i18next.t("position.volatilityPoints", { points: formatters.price.format((0.55 - 0.548) * 100) })),
      ),
    ).toBeInTheDocument();

    const putGauge = gauge(put());
    expect(putGauge.querySelector(".position-gauge-fair")).toHaveStyle({ left: "62.5%" });
    expect(
      within(putGauge).getByText(shown(i18next.t("position.ticks", { ticks: formatters.price.format(5) }))),
    ).toBeInTheDocument();
  });

  it("says when the fair value is above the ask or below the bid, keeping the mark on the edge of the gauge", () => {
    render(
      <OptionInspector
        row={row({ call: side({ TheoreticalValue: 2_900 }), put: side({ TheoreticalValue: 2_000 }) })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
      />,
    );

    expect(within(gauge(call())).getByText(i18next.t("position.aboveAsk"))).toHaveClass(
      "position-gauge-place--aboveAsk",
    );
    expect(gauge(call()).querySelector(".position-gauge-fair")).toHaveStyle({ left: "100%" });
    expect(within(gauge(put())).getByText(i18next.t("position.belowBid"))).toHaveClass(
      "position-gauge-place--belowBid",
    );
    expect(gauge(put()).querySelector(".position-gauge-fair")).toHaveStyle({ left: "0%" });
  });

  it("keeps the mark exactly on the ask and on the bid", () => {
    render(
      <OptionInspector
        row={row({ call: side({ TheoreticalValue: 2_500 }), put: side({ TheoreticalValue: 2_400 }) })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
      />,
    );

    expect(within(gauge(call())).getByText(i18next.t("position.inside"))).toBeInTheDocument();
    expect(gauge(call()).querySelector(".position-gauge-fair")).toHaveStyle({ left: "75%" });
    expect(within(gauge(put())).getByText(i18next.t("position.inside"))).toBeInTheDocument();
    expect(gauge(put()).querySelector(".position-gauge-fair")).toHaveStyle({ left: "25%" });
  });

  it("cannot place a side without a two-way market nor a tick size", () => {
    render(
      <OptionInspector
        row={row({ call: side({ BidPrice: 0, AskPrice: 0, TickSize: 0, MidImpliedVolatility: Number.NaN }) })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
      />,
    );

    const unplaced = gauge(call());
    expect(within(unplaced).getByText(i18next.t("position.unknown"))).toHaveClass("position-gauge-place--unknown");
    expect(unplaced.querySelector(".position-gauge-fair")).toBeNull();
    expect(within(unplaced).getAllByText("—")).toHaveLength(2);
    expect(within(unplaced).getByText(i18next.t("signal.noMarket"))).toHaveClass(
      "position-signal",
      "position-signal--none",
    );

    const absent = gauge(put());
    expect(within(absent).getByText(i18next.t("position.unknown"))).toBeInTheDocument();
    expect(within(absent).getAllByText("—")).toHaveLength(2);
  });

  it("reads the desk volatility first, then the model volatility of the strike, then the chain's", () => {
    render(
      <OptionInspector
        row={row({ call: side({ DeskVolatility: 0.6 }), put: side({ ModelVolatility: 0 }) })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
        modelVolatility={0.5}
      />,
    );

    expect(
      within(gauge(call())).getByText(
        shown(i18next.t("position.volatilityPoints", { points: formatters.price.format((0.6 - 0.548) * 100) })),
      ),
    ).toBeInTheDocument();
    expect(
      within(gauge(put())).getByText(
        shown(i18next.t("position.volatilityPoints", { points: formatters.price.format((0.5 - 0.548) * 100) })),
      ),
    ).toBeInTheDocument();
  });

  it("signals a trade at the threshold, with its size, price and edge", () => {
    render(
      <OptionInspector
        row={row({ call: side({ TheoreticalValue: 2_520, AskAmount: 7 }) })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
        signalThresholdInTicks={4}
      />,
    );

    const signal = within(gauge(call())).getByText(
      shown(
        i18next.t("signal.buyDetail", {
          amount: formatters.amount.format(7),
          price: formatters.price.format(2_500),
          edge: formatters.amount.format(4),
          missing: formatters.amount.format(0),
        }),
      ),
    );
    expect(signal).toHaveClass("position-signal", "position-signal--buy");
  });

  it("tells how far a trade is from the threshold when its edge is not enough", () => {
    render(
      <OptionInspector
        row={row({ call: side({ TheoreticalValue: 2_390, BidAmount: Number.NaN }) })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
        signalThresholdInTicks={5}
      />,
    );

    const distance = within(gauge(call())).getByText(
      shown(
        i18next.t("signal.sellDistance", {
          amount: "—",
          price: formatters.price.format(2_400),
          edge: formatters.amount.format(2),
          missing: formatters.amount.format(3),
        }),
      ),
    );
    expect(distance).toHaveClass("position-signal", "position-signal--near-sell");
  });

  it("measures an edge inside the spread as a distance, never as a signal", () => {
    render(<OptionInspector row={row()} underlyingSymbol="BTC" expiryLabel="25 déc. 26" signalThresholdInTicks={0} />);

    const near = within(gauge(call())).getByText(
      shown(
        i18next.t("signal.buyDistance", {
          amount: formatters.amount.format(23.1),
          price: formatters.price.format(2_500),
          edge: formatters.amount.format(10),
          missing: formatters.amount.format(10),
        }),
      ),
    );
    expect(near).toHaveClass("position-signal--near-buy");
  });

  it("signals nothing on a market the desk does not trust", () => {
    render(
      <OptionInspector
        row={row({ call: side({ TheoreticalValue: 2_600 }) })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
        isMarketReliable={false}
      />,
    );

    expect(within(gauge(call())).getByText(i18next.t("signal.noMarket"))).toBeInTheDocument();
  });

  it("reports a crossed market as an arbitrage once it pays the fees, and as within the fees otherwise", () => {
    const crossed = side({ BidPrice: 2_600, AskPrice: 2_400, BidVenue: 0, AskVenue: 1, BidAmount: 3, AskAmount: 5 });
    const barelyCrossed = side({ BidPrice: 2_401, AskPrice: 2_400, BidVenue: 0, AskVenue: 1 });
    render(
      <OptionInspector
        row={row({ call: crossed, put: barelyCrossed })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
        spotPrice={60_000}
        venueNames={["deribit", "okx"]}
      />,
    );

    const arbitrage = screen.getByTestId(`crossed-${call()}`);
    expect(arbitrage).toHaveClass("crossed-market", "crossed-market--arbitrage");
    expect(arbitrage).toHaveTextContent("OKX");
    expect(arbitrage).toHaveTextContent("Deribit");
    expect(arbitrage.textContent).toContain(formatters.price.format(2_600));
    expect(arbitrage.textContent).toContain(formatters.price.format(2_400));

    const withinFees = screen.getByTestId(`crossed-${put()}`);
    expect(withinFees).toHaveClass("crossed-market--within-fees");
    expect(withinFees.textContent).toBe(
      i18next.t("crossed.withinFees", {
        side: put(),
        buyVenue: "OKX",
        buyPrice: formatters.price.format(2_400),
        sellVenue: "Deribit",
        sellPrice: formatters.price.format(2_401),
        fees: formatters.price.format(
          Math.min(0.0003 * 60_000, 0.125 * 2_400) + Math.min(0.0003 * 60_000, 0.125 * 2_401),
        ),
        net: formatters.price.format(
          1 - (Math.min(0.0003 * 60_000, 0.125 * 2_400) + Math.min(0.0003 * 60_000, 0.125 * 2_401)),
        ),
      }),
    );
  });

  it("reports no crossed market without a spot to price the fees", () => {
    render(
      <OptionInspector
        row={row({ call: side({ BidPrice: 2_600, AskPrice: 2_400 }) })}
        underlyingSymbol="BTC"
        expiryLabel="25 déc. 26"
      />,
    );

    expect(screen.queryByTestId(`crossed-${call()}`)).toBeNull();
  });
});
