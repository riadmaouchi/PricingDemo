import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { QuoteTicketsProvider, useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, beforeAll, describe, expect, it, vi } from "vitest";
import { addClientMessages } from "../i18n/clientMessages";
import { boardOfAnExpectation, simpleTradeInstant } from "./simpleTradeMarket.testkit";

vi.mock("./ClientTicket", () => ({
  ClientTicket: () => {
    const { ticket } = useQuoteTickets();
    return <output data-testid="ticket">{ticket ? JSON.stringify(ticket.option) : ""}</output>;
  },
}));
vi.mock("./SimpleChain", () => ({ SimpleChain: () => <p>whole chain</p> }));

const { SimpleTrade } = await import("./SimpleTrade");
const { ClientTradePage, tradeModeStorageKey } = await import("./ClientTradePage");

const readSpotHistory = vi.fn(async () => ({
  SampledAtUnixMilliseconds: [1, 2],
  Prices: [59_000, 59_500],
  PriceADayBefore: 59_000,
  Spot: 60_100,
}));
const formatters = formattersFor("fr");
const spaced = (text: string | null | undefined) => text?.replace(/\s/g, " ") ?? "";
const targetSlider = () => screen.getByRole("slider", { name: i18next.t("simpleTrade.target") });
const ideaNames = () => screen.getAllByRole("heading", { level: 3 }).map((heading) => heading.textContent);
const viewButton = (view: "up" | "down" | "move") =>
  screen.getByRole("button", { name: i18next.t(`simpleTrade.views.${view}`) });

function open(board: TraderBoard | null = boardOfAnExpectation(), canRequestPrices = true) {
  const page = (shown: TraderBoard | null) => (
    <QueryClientProvider client={new QueryClient()}>
      <QuoteTicketsProvider>
        <SimpleTrade
          board={shown}
          now={simpleTradeInstant}
          canRequestPrices={canRequestPrices}
          readSpotHistory={readSpotHistory}
        />
      </QuoteTicketsProvider>
    </QueryClientProvider>
  );
  const view = render(page(board));
  return { show: (next: TraderBoard | null) => view.rerender(page(next)) };
}

beforeAll(async () => {
  addClientMessages();
  await import("./PriceRequestBar");
});
afterEach(() => window.localStorage.clear());

describe("simple mode of the client site", () => {
  it("waits for the chain, and says when its market cannot be read", () => {
    const { show } = open(null);
    expect(screen.getByText(i18next.t("client.chain.waiting"))).toBeInTheDocument();

    show(boardOfAnExpectation({ IsExpired: true }));
    expect(screen.getByText(i18next.t("client.chain.unreliable"))).toBeInTheDocument();
  });

  it("draws the past, the likely range and the price expected, a likely move away at first", async () => {
    open();

    await waitFor(() =>
      expect(document.querySelector(".horizon-past")?.getAttribute("points")?.split(" ")).toHaveLength(3),
    );
    expect(Number((targetSlider() as HTMLInputElement).value)).toBeGreaterThan(65_000);
    expect(ideaNames()).toEqual(
      ["call", "callSpread", "farCall"].map((name) => i18next.t(`simpleTrade.names.${name}`)),
    );
    expect(document.querySelectorAll(".horizon-target-price")).toHaveLength(1);
  });

  it("follows the price the client aims at, a fall below the spot and a move on both sides", () => {
    open();

    fireEvent.change(targetSlider(), { target: { value: "52000" } });
    expect(viewButton("down")).toHaveAttribute("aria-pressed", "true");
    expect(targetSlider()).toHaveAttribute("aria-valuetext", formatters.price.format(52_000));
    fireEvent.change(targetSlider(), { target: { value: "68000" } });
    expect(viewButton("up")).toHaveAttribute("aria-pressed", "true");

    fireEvent.click(viewButton("move"));
    expect(ideaNames()).toEqual(["straddle", "strangle"].map((name) => i18next.t(`simpleTrade.names.${name}`)));
    expect(document.querySelectorAll(".horizon-target-price")).toHaveLength(2);
    fireEvent.change(targetSlider(), { target: { value: "52000" } });
    expect(viewButton("move")).toHaveAttribute("aria-pressed", "true");

    fireEvent.click(viewButton("down"));
    expect(Number((targetSlider() as HTMLInputElement).value)).toBeLessThan(60_000);
  });

  it("draws the gain of the way the client looks at", () => {
    open();
    const profile = () => document.querySelector(".horizon-gain")?.getAttribute("points");
    const first = profile();

    fireEvent.click(
      screen.getByRole("button", {
        name: i18next.t("simpleTrade.drawNamed", { idea: i18next.t("simpleTrade.names.callSpread") }),
      }),
    );

    expect(profile()).not.toBe(first);
    expect(document.querySelectorAll('[data-drawn="true"]')).toHaveLength(1);
  });

  it("fits the budget and fills the ticket with the options and the quantity", () => {
    open();
    const budget = screen.getByLabelText(i18next.t("simpleTrade.budget"));
    fireEvent.change(budget, { target: { value: "10000" } });
    const spreadName = i18next.t("simpleTrade.names.callSpread");
    const card = screen.getByRole("heading", { name: spreadName }).closest("li") as HTMLElement;
    const loss = within(card).getByText(i18next.t("simpleTrade.figures.mostLoss")).nextElementSibling;
    expect(Number(spaced(loss?.textContent).replace(/ /g, "").replace(",", "."))).toBeGreaterThan(8_000);

    fireEvent.click(screen.getByRole("button", { name: i18next.t("simpleTrade.askNamed", { idea: spreadName }) }));
    const asked = JSON.parse(screen.getByTestId("ticket").textContent ?? "");
    expect(asked).toMatchObject({ optionId: "c-60000", side: "Buy", strategy: { kind: "CallSpread" } });
    expect(asked.asked.contracts).toBeGreaterThan(1);

    fireEvent.change(budget, { target: { value: "2" } });
    expect(
      screen.getByRole("button", { name: i18next.t("simpleTrade.askNamed", { idea: spreadName }) }),
    ).toBeDisabled();
    fireEvent.change(budget, { target: { value: "beaucoup" } });
    expect(budget).toHaveAttribute("aria-invalid", "true");
  });

  it("asks no price on a stale market nor for a reader who cannot trade, and says when no option has a price", async () => {
    const { show } = open(boardOfAnExpectation({ IsSpotStale: true }));
    expect(screen.getByText(i18next.t("client.chain.unreliable"))).toBeInTheDocument();
    expect(screen.getAllByRole("button", { name: /^Demander un prix/ })[0]).toBeDisabled();

    const board = boardOfAnExpectation();
    const volatility = board.MeasureNames.indexOf("ModelVolatility");
    show({
      ...board,
      Measures: board.Measures.map((values, index) => (index === volatility ? values : values.map(() => Number.NaN))),
    });
    expect(screen.getByText(i18next.t("simpleTrade.noIdea"))).toBeInTheDocument();
    await act(() => i18next.changeLanguage("en"));
    expect(screen.getByText(i18next.t("simpleTrade.noIdea"))).toBeInTheDocument();
    await act(() => i18next.changeLanguage("fr"));
  });

  it("shows no ticket to a reader who cannot trade", () => {
    open(boardOfAnExpectation(), false);

    expect(screen.queryByTestId("ticket")).toBeNull();
    expect(screen.queryByRole("button", { name: /^Demander un prix/ })).toBeNull();
  });
});

describe("display of the trade page", () => {
  const openPage = (offersSimpleMode: boolean) =>
    render(
      <QueryClientProvider client={new QueryClient()}>
        <QuoteTicketsProvider>
          <ClientTradePage
            board={null}
            now={simpleTradeInstant}
            canRequestPrices={false}
            onShowChain={() => {}}
            offersSimpleMode={offersSimpleMode}
          />
        </QuoteTicketsProvider>
      </QueryClientProvider>,
    );

  it("opens on the whole chain, and keeps the simple mode once chosen", async () => {
    const first = openPage(true);
    expect(screen.getByText("whole chain")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.tradeMode.simple") }));
    expect(await screen.findByText(i18next.t("client.chain.waiting"))).toBeInTheDocument();
    expect(screen.queryByText("whole chain")).toBeNull();
    first.unmount();

    openPage(true);
    expect(await screen.findByText(i18next.t("client.chain.waiting"))).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.tradeMode.expert") }));
    expect(screen.getByText("whole chain")).toBeInTheDocument();
  });

  it("offers no simple mode where the site turned it off, whatever was chosen before", () => {
    window.localStorage.setItem(tradeModeStorageKey, JSON.stringify("simple"));

    openPage(false);

    expect(screen.getByText("whole chain")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: i18next.t("client.tradeMode.simple") })).toBeNull();
  });
});
