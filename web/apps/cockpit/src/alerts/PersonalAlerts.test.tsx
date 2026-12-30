import type { BrowserAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { type MarketReading, type PersonalAlert, personalAlertsStorageKey } from "./alertRules";
import { PersonalAlertsPanel, PersonalAlertWatch } from "./PersonalAlerts";

const waiting: PersonalAlert = {
  id: "kept",
  measure: "spot",
  underlyingSymbol: "BTC",
  direction: "above",
  level: 60_000,
  reachedAt: null,
};

const stored = () => JSON.parse(window.localStorage.getItem(personalAlertsStorageKey) ?? "[]") as PersonalAlert[];

const desk: DeskQuotingMessage = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  HaltedBy: null,
  Reason: null,
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "4000000", VegaPerVolatilityPoint: "0" }],
  NetVegaPerVolatilityPoint: "0",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "150000",
  AbsenceHaltAtUnixMilliseconds: null,
  LiftedHalts: [],
  LimitRaises: [],
  Hedges: null,
  WorstStressLoss: "0",
  MaximumStressLoss: "1000000",
  LargestExpiryVega: null,
  MaximumNetVegaPerExpiry: "150000",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100000",
  AwaitedHedges: null,
  PresentTraders: null,
  SignsAs: null,
};

function shown(readMarket: (symbol: string) => Promise<MarketReading>, describeDesk = async () => desk) {
  const browserAlerts: BrowserAlerts = {
    permission: () => "granted",
    requestPermission: async () => "granted",
    show: vi.fn(),
  };
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={{ describeDesk } as unknown as QuoteRequestClient}>
        <PersonalAlertWatch readMarket={readMarket} browserAlerts={browserAlerts} />
        <PersonalAlertsPanel />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return browserAlerts;
}

const choose = (label: string, value: string) =>
  fireEvent.change(screen.getByLabelText(i18next.t(label)), { target: { value } });

const add = () => fireEvent.click(screen.getByRole("button", { name: i18next.t("personalAlerts.add") }));

describe("personal alerts", () => {
  beforeEach(() => {
    window.localStorage.clear();
    vi.spyOn(toast, "warning");
    vi.spyOn(toast, "error");
  });
  afterEach(() => vi.restoreAllMocks());

  it("warns once when the level is reached and keeps it as reached", async () => {
    window.localStorage.setItem(personalAlertsStorageKey, JSON.stringify([waiting]));
    vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
    const browserAlerts = shown(async () => ({ spot: 60_500, volatility: null }));

    await waitFor(() => expect(screen.getByRole("listitem")).toHaveAttribute("data-reached", "true"));
    expect(toast.warning).toHaveBeenCalledTimes(1);
    expect(browserAlerts.show).toHaveBeenCalledTimes(1);
    expect(stored()[0]?.reachedAt).not.toBeNull();
  });

  it("adds a volatility alert in percent on the underlying typed, then removes it", async () => {
    const readMarket = vi.fn(async () => ({ spot: 1, volatility: 0.4 }));
    shown(readMarket);
    expect(screen.getByText(i18next.t("personalAlerts.none"))).toBeInTheDocument();

    choose("personalAlerts.measure", "volatility");
    choose("personalAlerts.underlying", " eth ");
    choose("personalAlerts.direction", "below");
    choose("personalAlerts.levelInPercent", "35,5");
    add();

    expect(stored()).toEqual([
      expect.objectContaining({ measure: "volatility", underlyingSymbol: "ETH", direction: "below", level: 0.355 }),
    ]);
    await waitFor(() => expect(readMarket).toHaveBeenCalledWith("ETH"));
    expect(toast.warning).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: /^Retirer/ }));
    expect(stored()).toEqual([]);
  });

  it("warns on the most used limit of the desk without reading any market", async () => {
    const readMarket = vi.fn(async () => ({ spot: 1, volatility: null }));
    shown(readMarket);
    choose("personalAlerts.measure", "limit");
    expect(screen.queryByLabelText(i18next.t("personalAlerts.underlying"))).toBeNull();
    choose("personalAlerts.levelInPercent", "75");
    add();

    await waitFor(() => expect(toast.warning).toHaveBeenCalledTimes(1));
    expect(readMarket).not.toHaveBeenCalled();
  });

  it("refuses a level or an underlying it cannot read, and stays silent while the readings fail", async () => {
    window.localStorage.setItem(
      personalAlertsStorageKey,
      JSON.stringify([waiting, { ...waiting, id: "limit", measure: "limit", underlyingSymbol: null, level: 0.1 }]),
    );
    const readMarket = vi.fn(() => Promise.reject(new Error("offline")));
    const describeDesk = vi.fn(() => Promise.reject(new Error("offline")));
    shown(readMarket, describeDesk);
    choose("personalAlerts.level", "abc");
    add();
    choose("personalAlerts.level", "10");
    choose("personalAlerts.underlying", " ");
    add();

    expect(toast.error).toHaveBeenCalledTimes(2);
    expect(stored()).toHaveLength(2);
    await waitFor(() => expect(describeDesk).toHaveBeenCalled());
    expect(toast.warning).not.toHaveBeenCalled();
  });

  it("follows what another tab changed", async () => {
    shown(async () => ({ spot: null, volatility: null }));
    act(() => {
      window.dispatchEvent(new StorageEvent("storage", { key: "other", newValue: JSON.stringify([waiting]) }));
    });
    expect(screen.queryByRole("listitem")).toBeNull();
    act(() => {
      window.dispatchEvent(
        new StorageEvent("storage", { key: personalAlertsStorageKey, newValue: JSON.stringify([waiting]) }),
      );
    });
    expect(await screen.findByRole("listitem")).toBeInTheDocument();
  });

  it("shares its list with the panel of a workspace, whichever of the two changes it", async () => {
    render(
      <section aria-label="workspace">
        <PersonalAlertsPanel />
      </section>,
    );
    shown(async () => ({ spot: 50_000, volatility: null }));
    const workspace = within(screen.getByRole("region", { name: "workspace" }));

    fireEvent.change(workspace.getByLabelText(i18next.t("personalAlerts.level")), { target: { value: "70000" } });
    fireEvent.click(workspace.getByRole("button", { name: i18next.t("personalAlerts.add") }));

    expect(await screen.findAllByRole("listitem")).toHaveLength(2);
    expect(stored()).toHaveLength(1);
  });
});
