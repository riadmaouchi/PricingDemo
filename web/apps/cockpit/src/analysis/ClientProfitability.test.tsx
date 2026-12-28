import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { describe, expect, it, vi } from "vitest";
import { ClientProfitability } from "./ClientProfitability";
import type { ClientProfitLine } from "./clientProfits";

const lines: ClientProfitLine[] = [
  {
    clientId: "ada",
    trades: 25,
    measuredTrades: 20,
    marginAtTrade: 1_000,
    marketMove: -400,
    tradedDollarDelta: 2_000_000,
  },
  { clientId: "bob", trades: 1, measuredTrades: 1, marginAtTrade: 300, marketMove: 200, tradedDollarDelta: 0 },
];

function shown(read: (now: number, days: number) => Promise<ClientProfitLine[]>) {
  const client = {
    describeAutoPricingRules: async () => ({ Rules: [], ClientTiers: [{ ClientId: "ada", Tier: "Gold" }] }),
  } as unknown as QuoteRequestClient;
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>
        <ClientProfitability read={read} />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
}

const rowsOf = (table: HTMLElement) =>
  within(table)
    .getAllByRole("row")
    .slice(1)
    .map((row) => [...row.querySelectorAll("th, td")].map((cell) => (cell.textContent ?? "").replace(/\s/g, " ")));

describe("ClientProfitability", () => {
  it("shows what each tier and client earned once the market moved and the hedge was paid", async () => {
    shown(async () => lines);

    const table = await screen.findByRole("table");
    expect(rowsOf(table)).toEqual([
      ["Gold", "20 / 25", "1 000", "-400", "-1 000", "-400", "× 1,40"],
      ["ada", "20 / 25", "1 000", "-400", "-1 000", "-400", "× 1,40"],
      [i18next.t("clientProfits.withoutTier"), "1 / 1", "300", "200", "0", "500", "—"],
      ["bob", "1 / 1", "300", "200", "0", "500", "—"],
    ]);
  });

  it("counts the hedging cost the trader assumes, between zero and the highest", async () => {
    shown(async () => lines);
    const table = await screen.findByRole("table");
    const cost = screen.getByLabelText(i18next.t("clientProfits.hedgeCostAssumed"));

    fireEvent.change(cost, { target: { value: "1" } });
    expect(rowsOf(table).find(([name]) => name === "ada")?.[5]).toBe("400");
    fireEvent.change(cost, { target: { value: "1000" } });
    expect(cost).toHaveValue(100);
    fireEvent.change(cost, { target: { value: "" } });
    expect(cost).toHaveValue(0);
  });

  it("reads the period chosen, and says when there is nothing or no answer", async () => {
    const read = vi.fn(async (_now: number, days: number) => {
      if (days === 30) {
        throw new Error("unreachable");
      }
      return [];
    });
    shown(read);
    expect(await screen.findByText(i18next.t("clientProfits.none"))).toBeInTheDocument();

    fireEvent.click(screen.getByRole("radio", { name: i18next.t("clientProfits.days", { count: 30 }) }));

    await waitFor(() => expect(screen.getByRole("alert")).toHaveTextContent(i18next.t("clientProfits.unavailable")));
    expect(read.mock.calls.map(([, days]) => days)).toEqual([7, 30]);
  });
});
