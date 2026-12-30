import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { MarketCards } from "./MarketCards";
import type { SpotHistoryMessage } from "./spotHistory";

const spaced = (text: string | null | undefined) => text?.replace(/\s/g, " ") ?? "";

const histories: Record<string, SpotHistoryMessage> = {
  BTC: { SampledAtUnixMilliseconds: [1, 2], Prices: [57_000, 59_000], PriceADayBefore: 57_000, Spot: 60_000 },
  ETH: { SampledAtUnixMilliseconds: [1], Prices: [3_000], PriceADayBefore: null, Spot: null },
};

const volatilityOfAWeek = 0.5;

function cards(onOpen = vi.fn()) {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MarketCards
        onOpen={onOpen}
        readUnderlyings={async () => ["BTC", "ETH"]}
        readSpotHistory={async (underlying) => histories[underlying] as SpotHistoryMessage}
        readTerms={async (underlying) =>
          underlying === "BTC" ? [{ YearsToExpiry: 7 / 365, AtTheMoneyVolatility: volatilityOfAWeek }] : []
        }
      />
    </QueryClientProvider>,
  );
  return onOpen;
}

const cardOf = (underlying: string) =>
  screen.findByRole("button", { name: new RegExp(i18next.t("client.markets.open", { underlying })) });

describe("markets of the client as cards", () => {
  it("shows each underlying with its spot, its change over a day and its day drawn", async () => {
    cards();
    const formatters = formattersFor("fr");

    const bitcoin = await cardOf("BTC");
    expect(
      await within(bitcoin).findByText((text) => spaced(text) === spaced(formatters.price.format(60_000))),
    ).toBeInTheDocument();
    expect(
      within(bitcoin).getByText(
        (text) => spaced(text) === spaced(formatters.percentChange.format(60_000 / 57_000 - 1)),
      ),
    ).toHaveClass("market-card-change--up");
    expect(bitcoin.querySelector(".market-card-sparkline--up path")?.getAttribute("d")?.split(" ")).toHaveLength(3);

    const ether = await cardOf("ETH");
    expect(await within(ether).findByText(i18next.t("client.markets.noChange"))).toHaveClass(
      "market-card-change--flat",
    );
    expect(
      within(ether).getByText((text) => spaced(text) === spaced(formatters.price.format(3_000))),
    ).toBeInTheDocument();
  });

  it("tells the volatility and the move expected within a week, or that they are unknown", async () => {
    cards();
    const { volatility } = formattersFor("fr");
    const move = volatility.format(volatilityOfAWeek * Math.sqrt(7 / 365));

    const bitcoin = await cardOf("BTC");
    await waitFor(() =>
      expect(spaced(bitcoin.textContent)).toContain(spaced(i18next.t("marketFigures.within", { move, count: 7 }))),
    );
    expect(spaced(bitcoin.textContent)).toContain(spaced(volatility.format(volatilityOfAWeek)));
    expect((await cardOf("ETH")).textContent).toContain(`${i18next.t("marketFigures.expectedMove")}—`);
  });

  it("opens the trade page of the underlying picked", async () => {
    const onOpen = cards();

    fireEvent.click(await cardOf("ETH"));

    expect(onOpen).toHaveBeenCalledWith("ETH");
  });
});
