// @vitest-environment jsdom

import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import { deskLanguageStorageKey, formattersFor, preferredDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { en, fr } from "@pricing/desk-kit/i18n/messages";
import { LanguageSwitcher } from "@pricing/desk-kit/shell/LanguageSwitcher";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { OptionInspector } from "../chains/OptionInspector";

const atTheMoney: StrikeRow = {
  strike: 60_000,
  moneyness: "at-the-money",
  call: {
    TheoreticalValue: 2_450.5,
    Delta: 0.52,
    Gamma: 0.0001,
    Vega: 85.2,
    Theta: -41.3,
    Rho: 12.4,
    BidPrice: 2_400,
    AskPrice: 2_480,
    BidImpliedVolatility: 0.541,
    MidImpliedVolatility: 0.548,
    AskImpliedVolatility: 0.556,
    MarkImpliedVolatility: 0.549,
    TickSize: 5,
    BidAmount: 32.3,
    AskAmount: 23.1,
    ModelVolatility: 0.55,
    BidVenue: Number.NaN,
    AskVenue: Number.NaN,
    DeskFairValue: Number.NaN,
    DeskVolatility: Number.NaN,
  },
  put: null,
};

function keysOf(messages: object, prefix = ""): string[] {
  return Object.entries(messages).flatMap(([key, value]) =>
    typeof value === "object" && value !== null ? keysOf(value, `${prefix}${key}.`) : [`${prefix}${key}`],
  );
}

describe("desk language", () => {
  beforeEach(() => window.localStorage.clear());
  afterEach(cleanup);

  it("keeps the language the trader chose, otherwise follows the browser, otherwise French", () => {
    expect(preferredDeskLanguage("en", ["fr-FR"])).toBe("en");
    expect(preferredDeskLanguage(null, ["de-DE", "en-GB"])).toBe("en");
    expect(preferredDeskLanguage("klingon", ["de-DE"])).toBe("fr");
  });

  it("translates every message into English, with the same placeholders", () => {
    expect(keysOf(en)).toEqual(keysOf(fr));
    const placeholders = (text: string) => [...text.matchAll(/\{\{(\w+)\}\}/g)].map((match) => match[1]).sort();
    const valueAt = (messages: object, key: string) =>
      key.split(".").reduce<unknown>((node, part) => (node as Record<string, unknown>)[part], messages) as string;
    for (const key of keysOf(fr)) {
      expect(placeholders(valueAt(en, key)), key).toEqual(placeholders(valueAt(fr, key)));
    }
  });

  it("formats prices and expiries the way each language writes them", () => {
    expect(formattersFor("fr").price.format(60_120.5)).toMatch(/^60\s120,50$/);
    expect(formattersFor("en").price.format(60_120.5)).toBe("60,120.50");
    expect(formattersFor("fr").rate.format(0.0412)).toMatch(/^4,12\s%$/);
    expect(formattersFor("en").rate.format(-0.001)).toBe("-0.10%");
    expect(formattersFor("fr").volatilityPoints.format(1)).toBe("+1,0");
    expect(formattersFor("en").volatilityPoints.format(-2.5)).toBe("-2.5");
    expect(formattersFor("en").volatilityPoints.format(0)).toBe("0.0");
    expect(describeExpiry("2026-12-25", formattersFor("en").expiry)).toMatch(/^Dec 25, ’?26$/);
  });

  it("switches the whole desk to English and remembers it", async () => {
    render(
      <QueryClientProvider client={new QueryClient()}>
        <LanguageSwitcher />
        <OptionInspector row={atTheMoney} underlyingSymbol="BTC" expiryLabel="25 déc. 26" />
      </QueryClientProvider>,
    );
    expect(screen.getByRole("region", { name: "Détail de l'option" })).toHaveTextContent("À la monnaie");

    fireEvent.click(screen.getByRole("radio", { name: "EN" }));

    await waitFor(() =>
      expect(screen.getByRole("region", { name: "Option detail" })).toHaveTextContent("At the money"),
    );
    expect(screen.getByRole("row", { name: /^Theoretical\s+\d/ })).toHaveTextContent("2,450.50");
    expect(document.documentElement.lang).toBe("en");
    expect(window.localStorage.getItem(deskLanguageStorageKey)).toBe("en");
  });
});

vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn() } }));

describe("greek display", () => {
  it("keeps the significant digits of a bitcoin gamma instead of rounding it to zero", async () => {
    const { formattersFor } = await import("@pricing/desk-kit/i18n/deskLanguage");
    const { gamma, greek } = formattersFor("fr");

    expect(gamma.format(0.0000451)).toBe("0,0000451");
    expect(gamma.format(0.00000001234)).toBe("0,0000");
    expect(greek.format(-0.00000012)).toBe("-0,0000");
    expect(greek.format(0.5555)).toBe("0,5555");
  });
});
