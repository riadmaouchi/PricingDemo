import { act, fireEvent, render, screen } from "@testing-library/react";
import i18next from "i18next";
import { applyTraderBoardMessage } from "../chains/traderBoard";
import { traderBoardMessage } from "../chains/traderBoardMessages.testkit";
import { formattersFor } from "../i18n/deskLanguage";
import { quoteStream } from "./quoteStreams.testkit";
import { TicketPayoff } from "./TicketPayoff";

const application = applyTraderBoardMessage(
  null,
  traderBoardMessage({ values: { BidPrice: [100, 40], AskPrice: [120, 50] } }),
);
const board = "board" in application ? application.board : null;
const price = (amount: number) => formattersFor("fr").price.format(amount);
const option = {
  legs: [{ strike: 60_000, right: "Call", ratio: 1, direction: "Buy" }] as const,
  underlyingSymbol: "BTC",
  quantity: 2,
  board,
};
const sideButton = (side: "ifIBuy" | "ifISell") =>
  screen.queryByRole("radio", { name: i18next.t(`quotes.payoff.${side}`) });
const sentences = () => screen.getAllByRole("listitem").map((item) => item.textContent);

describe("payoff of the ticket on the side the client looks at", () => {
  it("estimates what a buyer pays and what a seller receives before any request", () => {
    render(<TicketPayoff {...option} firstSide="Buy" stream={null} />);
    expect(sentences()[0]).toBe(i18next.t("quotes.payoff.sentence.estimated.pays", { amount: price(240) }));
    expect(sentences()[1]).toBe(i18next.t("quotes.payoff.sentence.mostLoss", { amount: price(240) }));
    expect(screen.queryByText(i18next.t("quotes.payoff.withoutWhatYouHold"))).toBeNull();

    fireEvent.click(sideButton("ifISell") as HTMLElement);
    expect(sentences()[0]).toBe(i18next.t("quotes.payoff.sentence.estimated.receives", { amount: price(200) }));
    expect(sentences()[1]).toBe(i18next.t("quotes.payoff.sentence.unlimitedLoss"));
    expect(screen.getByText(i18next.t("quotes.payoff.estimated", { price: price(100) }))).toBeInTheDocument();
    expect(screen.getByText(i18next.t("quotes.payoff.withoutWhatYouHold"))).toBeInTheDocument();

    fireEvent.click(sideButton("ifISell") as HTMLElement);
    expect(sideButton("ifISell")).toBeChecked();
  });

  it("reads the firm price of the side, then only the trade once it is done", async () => {
    const streaming = quoteStream({ Bid: "90", Ask: "130" });
    const { rerender } = render(<TicketPayoff {...option} firstSide="Sell" stream={streaming} />);
    expect(screen.getByText(i18next.t("quotes.payoff.soldAtThePrice", { price: price(90) }))).toBeInTheDocument();

    fireEvent.click(sideButton("ifIBuy") as HTMLElement);
    expect(sentences()[0]).toBe(i18next.t("quotes.payoff.sentence.firm.pays", { amount: price(260) }));

    const traded = quoteStream({ Status: "Accepted", TradeSide: "Sell", TradePrice: "95", Bid: null, Ask: null });
    rerender(<TicketPayoff {...option} firstSide="Sell" stream={traded} />);
    expect(sideButton("ifIBuy")).toBeNull();
    expect(sentences()[0]).toBe(i18next.t("quotes.payoff.sentence.firm.receives", { amount: price(190) }));

    await act(() => i18next.changeLanguage("en"));
    expect(screen.getByText(/^Sold at/)).toBeInTheDocument();
    await act(() => i18next.changeLanguage("fr"));
  });

  it("draws the shape alone without a price nor a chain", () => {
    render(<TicketPayoff {...option} board={null} firstSide="Buy" stream={quoteStream({ Bid: null, Ask: null })} />);

    expect(screen.getByText(i18next.t("quotes.payoff.beforeThePrice"))).toBeInTheDocument();
    expect(screen.queryAllByRole("listitem")).toHaveLength(0);
  });
});
