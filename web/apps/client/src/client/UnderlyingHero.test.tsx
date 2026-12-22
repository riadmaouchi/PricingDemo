import { buildStrikeRows } from "@pricing/desk-kit/chains/strikeRows";
import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import type { AtTheMoneyTermPoint } from "./atTheMoneyTerms";
import type { SpotHistoryMessage } from "./spotHistory";
import { UnderlyingHero } from "./UnderlyingHero";

const now = Date.UTC(2026, 11, 20, 10, 0, 0);
const spaced = (text: string | null | undefined) => text?.replace(/\s/g, " ") ?? "";

function boardOf(spotPrice: number): TraderBoard {
  const application = applyTraderBoardMessage(null, traderBoardMessage({ SpotPrice: spotPrice }));
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

function hero(board: TraderBoard, history: SpotHistoryMessage, terms: AtTheMoneyTermPoint[] = []) {
  const readSpotHistory = vi.fn(async () => history);
  render(
    <QueryClientProvider client={new QueryClient()}>
      <UnderlyingHero
        board={board}
        rows={buildStrikeRows(board)}
        now={now}
        readSpotHistory={readSpotHistory}
        readTerms={async () => terms}
      />
    </QueryClientProvider>,
  );
  return readSpotHistory;
}

describe("underlying hero of the client", () => {
  it("shows the spot, its change over a day and its last day drawn up to the live spot", async () => {
    const readSpotHistory = hero(boardOf(60_000), {
      SampledAtUnixMilliseconds: [now - 3_600_000, now - 1_800_000],
      Prices: [58_000, 59_000],
      PriceADayBefore: 57_000,
      Spot: null,
    });

    const formatters = formattersFor("fr");
    const change = await screen.findByText(
      spaced(
        i18next.t("client.market.change", {
          amount: formatters.priceChange.format(3_000),
          ratio: formatters.percentChange.format(60_000 / 57_000 - 1),
        }),
      ),
      { normalizer: spaced },
    );
    expect(change).toHaveClass("underlying-hero-change--up");
    expect(spaced(screen.getByTestId("hero-spot").textContent)).toBe(spaced(formatters.price.format(60_000)));
    const sparklineName = spaced(
      i18next.t("client.market.sparkline", {
        lowest: formatters.price.format(58_000),
        highest: formatters.price.format(60_000),
      }),
    );
    const sparkline = screen.getByRole("img", { name: (name) => spaced(name) === sparklineName });
    expect(sparkline).toHaveClass("underlying-hero-sparkline--up");
    expect(sparkline.querySelector("path")?.getAttribute("d")?.split(" ")).toHaveLength(3);
    expect(readSpotHistory).toHaveBeenCalledWith("BTC");
  });

  it("tells a fall in the colour of a loss", async () => {
    hero(boardOf(55_000), {
      SampledAtUnixMilliseconds: [now - 60_000],
      Prices: [56_000],
      PriceADayBefore: 56_000,
      Spot: null,
    });

    await waitFor(() =>
      expect(document.querySelector(".underlying-hero-change")).toHaveClass("underlying-hero-change--down"),
    );
    expect(document.querySelector(".underlying-hero-sparkline")).toHaveClass("underlying-hero-sparkline--down");
  });

  it("shows no change and no drawing before a day of prices is kept", async () => {
    const readSpotHistory = hero(boardOf(60_000), {
      SampledAtUnixMilliseconds: [],
      Prices: [],
      PriceADayBefore: null,
      Spot: null,
    });

    await waitFor(() => expect(readSpotHistory).toHaveBeenCalled());
    expect(document.querySelector(".underlying-hero-change")).toBeNull();
    expect(screen.queryByRole("img")).toBeNull();
    expect(spaced(screen.getByTestId("hero-spot").textContent)).toBe(spaced(formattersFor("fr").price.format(60_000)));
  });

  it("shows the at-the-money volatility of the nearest expiries in days", async () => {
    const history = { SampledAtUnixMilliseconds: [], Prices: [], PriceADayBefore: null, Spot: null };
    hero(boardOf(60_000), history, [
      { YearsToExpiry: 30 / 365, AtTheMoneyVolatility: 0.52 },
      { YearsToExpiry: 7 / 365, AtTheMoneyVolatility: 0.55 },
    ]);

    const terms = await screen.findByRole("list", { name: i18next.t("client.market.terms") });
    expect(Array.from(terms.querySelectorAll("li"), (term) => term.textContent)).toEqual([
      `${i18next.t("client.market.termDays", { count: 7 })}${formattersFor("fr").volatility.format(0.55)}`,
      `${i18next.t("client.market.termDays", { count: 30 })}${formattersFor("fr").volatility.format(0.52)}`,
    ]);
  });

  it("shows no term structure for a single expiry", async () => {
    const history = { SampledAtUnixMilliseconds: [], Prices: [], PriceADayBefore: null, Spot: null };
    hero(boardOf(60_000), history, [{ YearsToExpiry: 7 / 365, AtTheMoneyVolatility: 0.55 }]);

    await screen.findByRole("region");
    expect(screen.queryByRole("list", { name: i18next.t("client.market.terms") })).toBeNull();
  });
});
