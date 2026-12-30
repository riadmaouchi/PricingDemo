import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { pricedInVolatility } from "./quoteUnits.testkit";
import { TicketPrices } from "./TicketPrices";

addCockpitViewMessages();

const now = Date.parse("2026-11-25T08:00:00Z");

function ticket(stream: QuoteStreamMessage) {
  const priceManually = vi.fn<QuoteRequestClient["priceManually"]>(async () => {});
  const onFailure = vi.fn();
  const ticketOf = (shown: QuoteStreamMessage) => (
    <QuoteRequestClientContext.Provider value={{ priceManually } as unknown as QuoteRequestClient}>
      <TicketPrices stream={shown} now={now} onFailure={onFailure} />
    </QuoteRequestClientContext.Provider>
  );
  const { rerender } = render(ticketOf(stream));
  return { priceManually, onFailure, show: (shown: QuoteStreamMessage) => rerender(ticketOf(shown)) };
}

const bid = () => screen.getByRole<HTMLInputElement>("textbox", { name: i18next.t("blotter.manualBid") });
const ask = () => screen.getByRole<HTMLInputElement>("textbox", { name: i18next.t("blotter.manualAsk") });
const type = (field: HTMLElement, value: string) => fireEvent.change(field, { target: { value } });
const quoteButton = () => screen.getByRole("button", { name: i18next.t("station.prices.send") });
const choose = (unit: string) => fireEvent.click(screen.getByRole("radio", { name: unit }));
const cellsOf = (row: string) =>
  within(screen.getByRole("row", { name: new RegExp(`^${i18next.t(`station.prices.${row}`)}`) }))
    .getAllByRole("cell")
    .map((cell) =>
      ([...cell.children].map((line) => line.textContent).join(" | ") || cell.textContent).replace(/\s/g, " "),
    );

describe("the prices of the ticket", () => {
  afterEach(() => window.localStorage.clear());

  it("reads the price, the margin and the gap to the market in volatility first, dollars below", () => {
    ticket(pricedInVolatility());

    expect(cellsOf("price")).toEqual(["49,79 | 3 380,00", "50,00 | 3 393,98", "50,24 | 3 410,00"]);
    expect(cellsOf("margin")).toEqual(["+0,21 | +13,98", "", "+0,24 | +16,02"]);
    expect(cellsOf("market")).toEqual(["49,65", "", "50,53"]);
    expect(cellsOf("gapToTheMarket")).toEqual(["+0,15 | +10,00", "", "-0,30 | -20,00"]);
  });

  it("sends the dollars that the volatility typed is worth, and leaves the other side at its price", async () => {
    const { priceManually } = ticket(pricedInVolatility());

    type(ask(), "51");
    expect(bid().value).toBe("49,79");
    expect(screen.getByRole("status")).toHaveTextContent(/Envoie 3\s380,00 \/ 3\s465,00 dollars\./);
    fireEvent.click(quoteButton());

    expect(priceManually).toHaveBeenCalledExactlyOnceWith("request-1", "3380.00", "3465.00");
    await waitFor(() => expect(ask().value).toBe(""));
  });

  it("quotes one side only when the other is cleared", () => {
    const { priceManually } = ticket(pricedInVolatility());

    type(bid(), "49");
    type(ask(), "");
    fireEvent.click(quoteButton());

    expect(priceManually).toHaveBeenCalledExactlyOnceWith("request-1", "3325.00", null);
  });

  it("keeps the price typed when the unit changes, and remembers the unit", () => {
    ticket(pricedInVolatility());

    type(ask(), "51");
    choose("BTC");
    expect([bid().value, ask().value]).toEqual(["0,05633", "0,05775"]);
    choose("Dollars");
    expect([bid().value, ask().value]).toEqual(["3380,00", "3465,00"]);
    expect(window.localStorage.getItem("pricing-desk.quote-unit")).toBe("dollars");
  });

  it("never reads a volatility as dollars when the request loses its volatility while the trader types", () => {
    const { show } = ticket(pricedInVolatility());
    type(bid(), "49");

    show(quoteStream());

    expect(bid().value).toBe("49");
    expect(bid()).toHaveAttribute("aria-invalid", "true");
    expect(quoteButton()).toBeDisabled();
  });

  it("follows the market with the volatility typed until it is sent", () => {
    const { show } = ticket(pricedInVolatility());
    type(ask(), "51");
    const later = pricedInVolatility();
    const [leg] = later.DeskPricing?.PricedWith ?? [];
    if (leg && later.DeskPricing) {
      later.DeskPricing.PricedWith = [{ ...leg, TheoreticalValue: leg.TheoreticalValue + 100 }];
    }

    show(later);

    expect(screen.getByRole("status")).toHaveTextContent(/3\s565,00/);
  });

  it("refuses a price beyond the fair value and a text it cannot read", () => {
    const { priceManually } = ticket(pricedInVolatility());

    type(bid(), "52");
    expect(screen.getByRole("status")).toHaveTextContent(i18next.t("station.prices.crossesTheFair"));
    expect(quoteButton()).toBeDisabled();
    type(bid(), "fifty");
    expect(quoteButton()).toBeDisabled();
    fireEvent.submit(bid());

    expect(priceManually).not.toHaveBeenCalled();
  });

  it("fills both sides from the market", () => {
    const { priceManually } = ticket(pricedInVolatility());

    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.shortcuts.joinTheMarket") }));
    fireEvent.click(quoteButton());

    expect(priceManually).toHaveBeenCalledExactlyOnceWith("request-1", "3370.00", "3430.00");
  });

  it("says why a price was refused and keeps what was typed", async () => {
    const { priceManually, onFailure } = ticket(pricedInVolatility());
    priceManually.mockRejectedValueOnce(new Error("too late"));

    type(ask(), "51");
    fireEvent.click(quoteButton());

    await waitFor(() => expect(onFailure).toHaveBeenCalledExactlyOnceWith("too late"));
    expect(ask().value).toBe("51");
  });

  it("shows dollars alone on a request without its pricing, and no entry once it is over", () => {
    ticket(quoteStream({ Status: "Expired", Bid: null, Ask: null, TheoreticalValue: 0 }));

    expect(screen.getAllByRole("radio")).toHaveLength(1);
    expect(cellsOf("price")).toEqual(["—", "—", "—"]);
    expect(screen.queryByRole("textbox")).toBeNull();
  });

  it("warns when the price crosses the market", () => {
    ticket(pricedInVolatility({ Bid: "3440", Ask: "3460" }));
    expect(screen.getByRole("alert")).toHaveTextContent(i18next.t("blotter.throughTheMarket"));
  });
});
