import { QuoteTicketsProvider } from "@pricing/desk-kit/quotes/quoteTickets";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { page } from "vitest/browser";
import { SimpleTrade } from "../apps/client/src/client/SimpleTrade";
import { boardOfAnExpectation, simpleTradeInstant } from "../apps/client/src/client/simpleTradeMarket.testkit";
import { addClientMessages } from "../apps/client/src/i18n/clientMessages";

addClientMessages();

const history = { SampledAtUnixMilliseconds: [], Prices: [], PriceADayBefore: null, Spot: 60_100 };

describe("the strategies of the ticket in a real browser", () => {
  it.each([360, 390, 1280])("are all whole inside the ticket at %i px", async (width) => {
    await page.viewport(width, 844);
    render(
      <QueryClientProvider client={new QueryClient()}>
        <QuoteTicketsProvider>
          <SimpleTrade
            board={boardOfAnExpectation()}
            now={simpleTradeInstant}
            canRequestPrices
            readSpotHistory={async () => history}
          />
        </QuoteTicketsProvider>
      </QueryClientProvider>,
    );
    fireEvent.click(screen.getAllByRole("button", { name: /^Request a price: / })[0] as HTMLElement);

    const strategies = await screen.findByRole("group", { name: "Strategy" });
    const ticket = (strategies.closest(".client-ticket") as HTMLElement).getBoundingClientRect();
    const buttons = within(strategies).getAllByRole("button");
    expect(buttons.length).toBeGreaterThan(4);
    for (const button of buttons) {
      expect(button.getBoundingClientRect().right).toBeLessThanOrEqual(ticket.right);
    }
  });
});
