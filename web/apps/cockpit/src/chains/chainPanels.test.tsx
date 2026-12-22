// @vitest-environment jsdom

import { ExpiryStrip } from "@pricing/desk-kit/chains/ExpiryStrip";
import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import { describeReconciliation } from "@pricing/desk-kit/desk/MarketDataProviders";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { spotDirectionBetween } from "./OptionChainBoard";
import { formatMeasure, OptionInspector } from "./OptionInspector";

const christmasRow: StrikeRow = {
  strike: 60_000,
  moneyness: "at-the-money",
  call: {
    TheoreticalValue: 2_450.5,
    Delta: 0.52,
    Gamma: 0.0001,
    Vega: 85.2,
    Theta: -41.3,
    Rho: 12.4,
    BidPrice: 2_400,
    AskPrice: 2_480,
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
  },
  put: {
    TheoreticalValue: 2_210.25,
    Delta: -0.48,
    Gamma: 0.0001,
    Vega: 85.2,
    Theta: -38.9,
    Rho: -11.2,
    BidPrice: Number.NaN,
    AskPrice: Number.NaN,
    BidImpliedVolatility: Number.NaN,
    MidImpliedVolatility: Number.NaN,
    AskImpliedVolatility: Number.NaN,
    MarkImpliedVolatility: Number.NaN,
    TickSize: Number.NaN,
    BidAmount: Number.NaN,
    AskAmount: Number.NaN,
    ModelVolatility: Number.NaN,
    BidVenue: Number.NaN,
    AskVenue: Number.NaN,
    DeskFairValue: Number.NaN,
    DeskVolatility: Number.NaN,
  },
};

describe("spot direction", () => {
  it("colours the spot by its last move and keeps the colour when it does not move", () => {
    expect(spotDirectionBetween(60_000, 60_010)).toBe("up");
    expect(spotDirectionBetween(60_000, 59_990)).toBe("down");
    expect(spotDirectionBetween(60_000, 60_000)).toBeNull();
    expect(spotDirectionBetween(undefined, 60_000)).toBeNull();
  });
});

describe("reconciliation summary", () => {
  it("names the venues that did not answer", () => {
    const summary = {
      listedChains: 2,
      revisedChains: 3,
      addedContracts: 0,
      listedOnVenues: 0,
      revisedListings: 0,
      delistedListings: 1,
    };

    expect(describeReconciliation(i18next.t, { ...summary, unavailableVenues: [] })).toBe(
      "2 nouvelles · 3 révisées · 1 délistages",
    );
    expect(describeReconciliation(i18next.t, { ...summary, unavailableVenues: ["deribit", "okx"] })).toBe(
      "2 nouvelles · 3 révisées · 1 délistages · indisponibles : deribit, okx",
    );
  });
});

describe("option inspector", () => {
  afterEach(cleanup);

  it("asks the trader to pick a strike when none is shown", () => {
    render(<OptionInspector row={null} underlyingSymbol="BTC" expiryLabel="25 déc. 26" />);

    expect(screen.getByText("Cliquez sur un strike pour voir ses valeurs.")).toBeInTheDocument();
  });

  it("shows the call and the put of the strike side by side", () => {
    render(<OptionInspector row={christmasRow} underlyingSymbol="BTC" expiryLabel="25 déc. 26" />);
    const inspector = screen.getByRole("region", { name: "Détail de l'option" });

    expect(within(inspector).getByText("À la monnaie")).toBeInTheDocument();
    const theoretical = within(inspector).getByRole("row", { name: /^Théorique\s+\d/ });
    expect(theoretical).toHaveTextContent(/2\s450,50/);
    expect(theoretical).toHaveTextContent(/2\s210,25/);
    expect(within(inspector).getByRole("row", { name: /IV mid/ })).toHaveTextContent(/54,8\s%/);
    expect(within(inspector).getByRole("row", { name: /Théorique − mid/ })).toHaveTextContent(/10,50/);
    expect(within(inspector).getByRole("row", { name: /IV bid/ })).toHaveTextContent("—");
    expect(within(inspector).queryByRole("row", { name: /Delta/ })).toBeNull();

    fireEvent.click(within(inspector).getByRole("radio", { name: "Grecs" }));

    expect(within(inspector).getByRole("row", { name: /Delta/ })).toHaveTextContent("-0,4800");
    expect(within(inspector).queryByRole("row", { name: /IV mid/ })).toBeNull();
  });

  it("shows a dash for a measure the engine has not produced", () => {
    expect(formatMeasure(Number.NaN, new Intl.NumberFormat("fr-FR"))).toBe("—");
    expect(formatMeasure(undefined, new Intl.NumberFormat("fr-FR"))).toBe("—");
  });
});

describe("expiry strip", () => {
  const expiries = ["2026-12-04", "2026-12-25", "2027-03-26"];

  beforeEach(() => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify(expiries), { status: 200 })),
    );
  });

  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
  });

  function renderStrip(expiryDate: string, onSelect: (expiryDate: string) => void) {
    return render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <ExpiryStrip underlyingSymbol="ETH" expiryDate={expiryDate} onSelect={onSelect} />
      </QueryClientProvider>,
    );
  }

  it("opens the nearest expiry as soon as the underlying is chosen", async () => {
    const onSelect = vi.fn();
    renderStrip("", onSelect);

    await waitFor(() => expect(onSelect).toHaveBeenCalledWith("2026-12-04"));
    expect(fetch).toHaveBeenCalledWith("/api/instruments/underlyings/ETH/expiries", expect.anything());
  });

  it("switches to the expiry the trader clicks", async () => {
    const onSelect = vi.fn();
    renderStrip("2026-12-04", onSelect);

    fireEvent.click(await screen.findByRole("radio", { name: /25 déc\./ }));

    expect(onSelect).toHaveBeenCalledWith("2026-12-25");
  });

  it("marks the expiry being priced", async () => {
    renderStrip("2026-12-25", vi.fn());

    expect(await screen.findByRole("radio", { name: /25 déc\./ })).toHaveAttribute("aria-checked", "true");
  });
});

describe("chain grid formatting", () => {
  it("leaves a cell empty when the market does not quote the option", async () => {
    const { chainColumns } = await import("@pricing/desk-kit/chains/ChainGrid");
    const { formattersFor } = await import("@pricing/desk-kit/i18n/deskLanguage");
    const columns = chainColumns(i18next.t, formattersFor("fr"));
    type Column = {
      colId?: string;
      valueFormatter?: (params: { value: number }) => string;
      children?: Column[];
    };
    const leavesOf = (column: Column): Column[] => (column.children ? column.children.flatMap(leavesOf) : [column]);
    const bid = leavesOf(columns[0] as Column).find((column) => column.colId === "call-BidPrice");

    expect(bid?.valueFormatter?.({ value: Number.NaN })).toBe("");
    expect(bid?.valueFormatter?.({ value: 3_600 })).toMatch(/3\s600,00/);
  });

  it("does not flash a cell whose option the market still does not quote", async () => {
    const { sameDisplayedNumber } = await import("@pricing/desk-kit/chains/ChainGrid");

    expect(sameDisplayedNumber(Number.NaN, Number.NaN)).toBe(true);
    expect(sameDisplayedNumber(3_600, 3_600)).toBe(true);
    expect(sameDisplayedNumber(Number.NaN, 3_600)).toBe(false);
  });
});
