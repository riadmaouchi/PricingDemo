import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { QuoteTicketsProvider, useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { describe, expect, it, vi } from "vitest";
import { addClientMessages } from "../i18n/clientMessages";

addClientMessages();

const streamed = vi.hoisted(() => ({ board: null as unknown, selections: [] as unknown[] }));

vi.mock("@pricing/desk-kit/chains/useOptionChainStream", () => ({
  useOptionChainStream: (selection: unknown) => {
    streamed.selections.push(selection);
    return { board: streamed.board };
  },
}));

const { PriceRequestBar } = await import("./PriceRequestBar");

function boardOf(): TraderBoard {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      Composition: {
        OptionIds: ["c-70", "p-70", "c-75"],
        IsCall: [true, false, true],
        Strikes: [70_000, 70_000, 75_000],
      },
      values: { BidPrice: [1_000, 900, 600], AskPrice: [1_100, 950, 650] },
    }),
  );
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

function OpenedTicket() {
  const { ticket } = useQuoteTickets();
  return (
    <output data-testid="opened">
      {ticket ? JSON.stringify({ optionId: ticket.option.optionId, asked: ticket.option.asked }) : ""}
    </output>
  );
}

function renderBar(readExpiries = vi.fn(async () => ["2026-12-04", "2026-12-25", "2027-01-29"])) {
  const onShowChain = vi.fn();
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteTicketsProvider>
        <PriceRequestBar onShowChain={onShowChain} readExpiries={readExpiries} />
        <OpenedTicket />
      </QuoteTicketsProvider>
    </QueryClientProvider>,
  );
  return { onShowChain, readExpiries };
}

function ask(text: string) {
  fireEvent.change(screen.getByLabelText(i18next.t("client.inWords.label")), { target: { value: text } });
  fireEvent.click(screen.getByRole("button", { name: i18next.t("client.inWords.read") }));
}

describe("a price asked for in words", () => {
  it("opens the ticket on the listed option it understood, at the size and side typed, and never asks for a price itself", async () => {
    streamed.board = boardOf();
    const { onShowChain, readExpiries } = renderBar();

    ask("buy 10 BTC 25 Dec 70k calls");
    const open = await screen.findByRole("button", { name: i18next.t("client.inWords.openTicket") });

    expect(readExpiries).toHaveBeenCalledWith("BTC");
    expect(screen.getByTestId("opened")).toHaveTextContent("");
    fireEvent.click(open);
    expect(screen.getByTestId("opened")).toHaveTextContent(
      JSON.stringify({ optionId: "c-70", asked: { side: "Buy", contracts: 10 } }),
    );
    expect(onShowChain).toHaveBeenCalledWith({ underlyingSymbol: "BTC", expiryDate: "2026-12-25" });
  });

  it("names what is missing instead of guessing", () => {
    streamed.board = boardOf();
    renderBar();

    ask("achat 10 calls 70k");

    expect(
      screen.getByText(
        i18next.t("client.inWords.missing", {
          fields: [i18next.t("client.inWords.fields.underlying"), i18next.t("client.inWords.fields.expiry")].join(", "),
        }),
      ),
    ).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: i18next.t("client.inWords.openTicket") })).toBeNull();
  });

  it("names the nearest listed strikes when the one typed is not listed", async () => {
    streamed.board = boardOf();
    renderBar();

    ask("buy BTC 25 dec 72k call");

    await waitFor(() => expect(screen.getByText(/72/)).toBeInTheDocument());
    expect(screen.queryByRole("button", { name: i18next.t("client.inWords.openTicket") })).toBeNull();
  });

  it("says when no expiry of the underlying matches the month typed", async () => {
    streamed.board = boardOf();
    renderBar();

    ask("buy BTC june 70k call");

    expect(await screen.findByText(i18next.t("client.inWords.noExpiry", { underlying: "BTC" }))).toBeInTheDocument();
  });

  it("says when nothing is listed on the underlying typed", async () => {
    streamed.board = boardOf();
    renderBar(vi.fn(async () => []));

    ask("buy XYZ dec 70k call");

    expect(
      await screen.findByText(i18next.t("client.inWords.noUnderlying", { underlying: "XYZ" })),
    ).toBeInTheDocument();
  });

  it("waits for the chain asked for before naming the option", async () => {
    streamed.board = null;
    renderBar();

    ask("buy BTC 25 dec 70k call");

    expect(await screen.findByText(i18next.t("client.inWords.waiting"))).toBeInTheDocument();
  });
});
