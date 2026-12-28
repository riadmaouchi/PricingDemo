import { startDeskTranslations } from "@pricing/desk-kit/i18n/deskLanguage";
import type { BrowserAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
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

function renderPegs(readPegs: () => Promise<StablecoinPeg[]>, alerts?: BrowserAlerts) {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const view = render(
    <QueryClientProvider client={queries}>
      <StablecoinPegs readPegs={readPegs} {...(alerts ? { alerts } : {})} />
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

  it("warns the trader once when a peg gets worse, in the page and outside it when it is hidden", async () => {
    const warned = vi.spyOn(toast, "warning");
    vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
    const alerts: BrowserAlerts = {
      permission: () => "granted",
      requestPermission: async () => "granted",
      show: vi.fn(),
    };
    let pegs = [pegOf("USDC", "Held")];
    const { readAgain } = renderPegs(async () => pegs, alerts);
    await screen.findByRole("group");
    expect(warned).not.toHaveBeenCalled();

    pegs = [pegOf("USDC", "Strained", -0.003)];
    await readAgain();
    await waitFor(() => expect(screen.getByRole("group")).toHaveTextContent(/-0,30/));
    pegs = [pegOf("USDC", "Strained", -0.004)];
    await readAgain();
    await waitFor(() => expect(screen.getByRole("group")).toHaveTextContent(/-0,40/));
    pegs = [pegOf("USDC", "Lost", -0.12)];
    await readAgain();

    await waitFor(() => expect(screen.getByRole("group")).toHaveAttribute("data-status", "Lost"));
    expect(warned.mock.calls.map(([text]) => String(text).includes("USDC"))).toEqual([true, true]);
    expect(warned.mock.calls[0]?.[0]).toMatch(/-0,30/);
    expect(warned.mock.calls[1]?.[0]).toMatch(/-12,00/);
    expect(alerts.show).toHaveBeenCalledTimes(2);
    expect(alerts.show).toHaveBeenLastCalledWith(
      i18next.t("stablecoinPegs.title"),
      warned.mock.calls[1]?.[0],
      "peg-USDC",
    );
  });
});
