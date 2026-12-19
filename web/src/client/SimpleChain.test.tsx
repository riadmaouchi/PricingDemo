import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { applyTraderBoardMessage, type TraderBoard, type TraderBoardMessage } from "../chains/traderBoard";
import { traderBoardMessage } from "../chains/traderBoardMessages.testkit";
import { formattersFor } from "../i18n/deskLanguage";
import { QuoteTicketsProvider, useQuoteTickets } from "../quotes/quoteTickets";
import { SimpleChain } from "./SimpleChain";

vi.mock("../quotes/QuoteTicket", () => ({ QuoteTicket: () => null }));

const now = Date.UTC(2026, 11, 3, 10, 0, 0);
const strikes = [40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90, 95].map((strike) => strike * 1_000);

function boardOf(overrides: Partial<TraderBoardMessage> = {}): TraderBoard {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      SpotPrice: 60_100,
      Forward: 60_200,
      SpotQuotedAtUnixMilliseconds: now - 1_000,
      ValuedAtUnixMilliseconds: now - 1_000,
      Composition: {
        OptionIds: strikes.map((strike) => `c-${strike}`),
        IsCall: strikes.map(() => true),
        Strikes: strikes,
      },
      values: { BidPrice: strikes.map(() => 100), AskPrice: strikes.map(() => 120) },
      ...overrides,
    }),
  );
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

function TicketProbe() {
  const { ticket } = useQuoteTickets();
  return <output data-testid="ticket">{ticket ? `${ticket.option.right} ${ticket.option.strike}` : ""}</output>;
}

function view(board: TraderBoard | null, canRequestPrices = true) {
  render(
    <QuoteTicketsProvider>
      <SimpleChain board={board} now={now} canRequestPrices={canRequestPrices} />
      <TicketProbe />
    </QuoteTicketsProvider>,
  );
}

const strikesShown = () =>
  within(screen.getByRole("table"))
    .getAllByRole("rowheader")
    .map((cell) => cell.textContent);

describe("simple chain of the client", () => {
  it("shows the ten strikes nearest the forward first, then every strike on demand", () => {
    view(boardOf());

    expect(strikesShown()).toHaveLength(10);
    expect(strikesShown()).not.toContain(formattersFor("fr").strike.format(95_000));
    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.chain.everyStrike") }));
    expect(strikesShown()).toHaveLength(12);
  });

  it("opens a ticket on the option whose price the client taps", () => {
    view(boardOf());

    fireEvent.click(
      screen.getAllByRole("button", { name: new RegExp(formattersFor("fr").strike.format(60_000)) })[0] as HTMLElement,
    );

    expect(screen.getByTestId("ticket")).toHaveTextContent("Call 60000");
  });

  it("shows prices without buttons when the client cannot request them or the market is unreliable", () => {
    view(boardOf({ IsSpotStale: true }));

    expect(screen.getAllByRole("status").map((status) => status.textContent)).toContain(
      i18next.t("client.chain.unreliable"),
    );
    expect(screen.queryAllByRole("button", { name: /60/ })).toHaveLength(0);
  });

  it("waits for the chain", () => {
    view(null);

    expect(screen.getByText(i18next.t("client.chain.waiting"))).toBeInTheDocument();
  });
});
