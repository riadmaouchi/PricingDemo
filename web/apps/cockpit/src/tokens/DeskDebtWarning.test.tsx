import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { render, screen } from "@testing-library/react";
import i18next from "i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { DeskDebtWarning } from "./DeskDebtWarning";
import type { WaitingTrade } from "./tokenLedger";

addCockpitViewMessages();

const units = formattersFor("fr").units;
const boughtBy = (buyer: string, premium: number): WaitingTrade => ({
  tradeId: `${buyer}-${premium}`,
  buyer,
  seller: buyer === "desk" ? "client-7" : "desk",
  underlyingSymbol: "BTC",
  expiryDate: "2027-01-29",
  strike: 62_000,
  right: "Put",
  quantity: 2,
  premium,
  tradedAt: "2026-12-27T01:30:00Z",
});
const owed = (count: number, tokens: number) =>
  i18next.t("tokens.settlements.deskOwes", { count, tokens: units.format(tokens) });

describe("warning on what the desk owes its clients", () => {
  it("adds up the premiums of the desk, without counting what clients owe, and follows each reading", () => {
    const first = [boughtBy("client-7", 431.25), boughtBy("desk", 100.5), boughtBy("desk", 20)];
    const shown = render(<DeskDebtWarning waitingTrades={first} />);
    expect(screen.getByRole("alert")).toHaveTextContent(owed(2, 120.5), { normalizeWhitespace: false });

    shown.rerender(<DeskDebtWarning waitingTrades={[...first]} />);
    expect(screen.getByRole("alert")).toHaveTextContent(owed(2, 120.5), { normalizeWhitespace: false });

    shown.rerender(<DeskDebtWarning waitingTrades={[boughtBy("desk", 20)]} />);
    expect(screen.getByRole("alert")).toHaveTextContent(owed(1, 20), { normalizeWhitespace: false });
  });

  it("is silent when only clients owe a premium", () => {
    render(<DeskDebtWarning waitingTrades={[boughtBy("client-7", 431.25)]} />);
    expect(screen.queryByRole("alert")).toBeNull();
  });
});
