import { startDeskTranslations } from "@pricing/desk-kit/i18n/deskLanguage";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { PegStatus, StablecoinPeg } from "./pegStatus";
import { StablecoinPegs } from "./StablecoinPegs";

startDeskTranslations();

function pegOf(token: string, status: PegStatus, deviation: number | null = 0, currency = "USD"): StablecoinPeg {
  return {
    Token: token,
    ReferenceCurrency: currency,
    PriceInReference: deviation === null ? null : 1 + deviation,
    Deviation: deviation,
    QuotedAtUnixMilliseconds: 0,
    Status: status,
  };
}

function renderPegs(readPegs: () => Promise<StablecoinPeg[]>) {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const view = render(
    <QueryClientProvider client={queries}>
      <StablecoinPegs readPegs={readPegs} />
    </QueryClientProvider>,
  );
  return { ...view, readAgain: () => act(() => queries.refetchQueries({ queryKey: ["stablecoin-pegs"] })) };
}

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

describe("StablecoinPegs", () => {
  it("shows the price and the gap of each quoted stablecoin against its own currency", async () => {
    renderPegs(async () => [
      pegOf("USDC", "Held", -0.0002),
      pegOf("EURC", "Held", 0.0001, "EUR"),
      pegOf("USDT", "Unknown", null),
    ]);

    const rows = (await screen.findAllByRole("row", { hidden: true })).slice(1);
    expect(rows.map((row) => within(row).getByRole("rowheader", { hidden: true }).textContent)).toEqual([
      "USDC",
      "EURC",
    ]);
    expect(rows[0]).toHaveTextContent(/0,9998 USD/);
    expect(rows[0]).toHaveTextContent(/-0,02/);
    expect(rows[1]).toHaveTextContent(/1,0001 EUR/);
    expect(screen.getByRole("group")).toHaveAttribute("data-status", "Held");
    expect(screen.getByRole("group")).toHaveTextContent(i18next.t("stablecoinPegs.summaryHeld"));
  });

  it("shows nothing while no stablecoin is quoted", async () => {
    const readPegs = vi.fn(async () => [pegOf("USDC", "Unknown", null)]);

    const { container } = renderPegs(readPegs);

    await waitFor(() => expect(readPegs).toHaveBeenCalled());
    expect(container).toBeEmptyDOMElement();
  });

  it("follows a peg that gets worse", async () => {
    let pegs = [pegOf("USDC", "Held")];
    const { readAgain } = renderPegs(async () => pegs);
    await screen.findByRole("group");

    pegs = [pegOf("USDC", "Lost", -0.12)];
    await readAgain();

    await waitFor(() => expect(screen.getByRole("group")).toHaveAttribute("data-status", "Lost"));
    expect(screen.getByRole("group")).toHaveTextContent(i18next.t("stablecoinPegs.summaryLost"));
  });
});
