import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import type { ReactNode } from "react";
import { MarketsView } from "./MarketsView";
import type { VenueHealthMessage } from "./venueHealth";

function withQueries(children: ReactNode) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return <QueryClientProvider client={client}>{children}</QueryClientProvider>;
}

const binanceQuotedNow = (): VenueHealthMessage => ({
  Venue: "binance",
  SpotPrice: 60_000,
  SpotQuotedAtUnixMilliseconds: Date.now() - 3_000,
  IsSpotFresh: true,
  OptionsQuotedAtUnixMilliseconds: Date.now() - 4_000,
  QuotedExpiries: 9,
  AreOptionsFresh: true,
});

describe("markets view", () => {
  beforeEach(() =>
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 404 })),
    ),
  );
  afterEach(() => vi.unstubAllGlobals());

  it("shows the spot index and the option quotes of the underlying, read from the venues of that underlying", async () => {
    const binance = binanceQuotedNow();
    const readVenueHealth = vi.fn(async () => [binance]);
    render(withQueries(<MarketsView underlyingSymbol="ETH" readVenueHealth={readVenueHealth} />));

    const spotIndex = screen.getByRole("region", { name: i18next.t("markets.spotIndex") });
    const optionQuotes = screen.getByRole("region", { name: i18next.t("markets.optionQuotes") });
    expect(within(spotIndex).getByText(`${i18next.t("markets.spotIndex")} · ETH`)).toHaveClass("panel-title");
    expect(within(spotIndex).getByText(i18next.t("markets.spotIndexHint"))).toBeInTheDocument();
    expect(within(optionQuotes).getByText(`${i18next.t("markets.optionQuotes")} · ETH`)).toHaveClass("panel-title");
    expect(within(optionQuotes).getByText(i18next.t("markets.optionQuotesHint"))).toBeInTheDocument();

    await waitFor(() =>
      expect(within(spotIndex).getByRole("table").querySelector("tbody tr[data-state='contributes']")).not.toBeNull(),
    );
    expect(readVenueHealth).toHaveBeenCalledWith("ETH");
    expect(within(optionQuotes).getByRole("table").querySelector("tbody tr[data-state='fresh']")).not.toBeNull();
    expect(
      within(spotIndex).getByRole("table").querySelector("tbody tr[data-state='contributes'] td:nth-child(4)"),
    ).toHaveTextContent(i18next.t("markets.seconds", { seconds: 3 }));
  });

  it("lists every venue as silent while the venues have not answered yet", () => {
    render(withQueries(<MarketsView underlyingSymbol="BTC" readVenueHealth={() => new Promise(() => {})} />));

    const spotIndex = screen.getByRole("region", { name: i18next.t("markets.spotIndex") });
    const optionQuotes = screen.getByRole("region", { name: i18next.t("markets.optionQuotes") });
    expect(
      within(spotIndex).getByRole("table").querySelectorAll("tbody tr[data-state='silent']").length,
    ).toBeGreaterThan(0);
    expect(
      within(optionQuotes).getByRole("table").querySelectorAll("tbody tr[data-state='none']").length,
    ).toBeGreaterThan(0);
  });

  it("says the spot index is unavailable when the venues cannot be read, and keeps the option quotes listed", async () => {
    render(
      withQueries(
        <MarketsView underlyingSymbol="BTC" readVenueHealth={async () => Promise.reject(new Error("hub down"))} />,
      ),
    );

    const spotIndex = screen.getByRole("region", { name: i18next.t("markets.spotIndex") });
    const alert = await within(spotIndex).findByRole("alert");
    expect(alert).toHaveClass("empty-state--error");
    expect(alert).toHaveTextContent(i18next.t("markets.unavailable"));
    expect(alert).toHaveTextContent(i18next.t("markets.unavailableHint"));
    expect(within(spotIndex).queryByRole("table")).not.toBeInTheDocument();
    expect(
      within(screen.getByRole("region", { name: i18next.t("markets.optionQuotes") })).getByRole("table"),
    ).toBeInTheDocument();
  });

  it("offers no source nor calibration by itself, and shows what the cockpit adds under the tables", () => {
    const { container, rerender } = render(
      withQueries(<MarketsView underlyingSymbol="BTC" readVenueHealth={async () => []} />),
    );

    expect(container.querySelector(".markets-view")?.children).toHaveLength(1);
    expect(screen.queryByRole("button")).not.toBeInTheDocument();

    rerender(
      withQueries(
        <MarketsView underlyingSymbol="BTC" readVenueHealth={async () => []}>
          <p>sources</p>
        </MarketsView>,
      ),
    );

    expect(container.querySelector(".markets-view > .markets-view-tables")).not.toBeNull();
    expect(container.querySelector(".markets-view")?.children).toHaveLength(2);
    expect(container.querySelector(".markets-view-tables + p")).toHaveTextContent("sources");
  });
});
