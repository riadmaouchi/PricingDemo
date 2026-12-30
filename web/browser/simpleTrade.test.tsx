import { QuoteTicketsProvider } from "@pricing/desk-kit/quotes/quoteTickets";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { page, userEvent } from "vitest/browser";
import { SimpleTrade } from "../apps/client/src/client/SimpleTrade";
import { boardOfAnExpectation, simpleTradeInstant } from "../apps/client/src/client/simpleTradeMarket.testkit";
import { addClientMessages } from "../apps/client/src/i18n/clientMessages";

addClientMessages();

const history = { SampledAtUnixMilliseconds: [], Prices: [59_000, 60_000], PriceADayBefore: 59_000, Spot: 60_100 };

describe("the simple mode in a real browser", () => {
  it.each([360, 390, 1280])(
    "aims at a price with the arrow keys and the pointer, without overflowing at %i px",
    async (width) => {
      await page.viewport(width, 844);
      render(
        <QueryClientProvider client={new QueryClient()}>
          <QuoteTicketsProvider>
            <div className="client-app">
              <main className="client-main">
                <SimpleTrade
                  board={boardOfAnExpectation()}
                  now={simpleTradeInstant}
                  canRequestPrices
                  readSpotHistory={async () => history}
                />
              </main>
            </div>
          </QuoteTicketsProvider>
        </QueryClientProvider>,
      );
      const slider = screen.getByRole("slider") as HTMLInputElement;
      const first = Number(slider.value);

      slider.focus();
      await userEvent.keyboard("{ArrowUp}");
      expect(Number(slider.value)).toBeGreaterThan(first);
      await userEvent.keyboard("{ArrowDown}{ArrowDown}");
      expect(Number(slider.value)).toBeLessThan(first);

      const box = slider.getBoundingClientRect();
      await userEvent.click(slider, { position: { x: box.width / 2, y: box.height - 60 } });
      expect(Number(slider.value)).toBeLessThan(60_100);
      expect(screen.getByRole("button", { name: "It falls" })).toHaveAttribute("aria-pressed", "true");
      const label = document.querySelector(".horizon-target-price") as HTMLElement;
      const middle = label.getBoundingClientRect().top + label.getBoundingClientRect().height / 2;
      expect(Math.abs(middle - (box.bottom - 60))).toBeLessThan(12);
      expect(document.documentElement.scrollWidth).toBeLessThanOrEqual(width);
    },
  );
});
