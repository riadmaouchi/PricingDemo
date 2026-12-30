import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import type { BrowserAlerts } from "@pricing/desk-kit/quotes/browserAlerts";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { addClientMessages } from "../i18n/clientMessages";
import { addMarketMessages } from "../i18n/marketMessages";
import { ClientNotificationsProvider } from "./ClientNotifications";
import { NotificationCentre } from "./NotificationCentre";
import { PriceAlertsPanel } from "./PriceAlertsPanel";
import { PriceAlertWatch } from "./PriceAlertWatch";
import { mostPriceAlerts, type PriceAlert, priceAlertsStorageKey, readPriceAlerts } from "./priceAlerts";

await import("./NotificationCentrePopover");
vi.mock("sonner", () => ({ toast: vi.fn() }));
vi.mock("@pricing/desk-kit/quotes/quoteTickets", () => ({ useQuoteTickets: () => ({ open: vi.fn() }) }));

addClientMessages();
addMarketMessages();

const spots: { BTC: number | null; ETH: number | null } = { BTC: null, ETH: null };
const readSpotHistory = async (underlyingSymbol: string) => ({
  SampledAtUnixMilliseconds: [],
  Prices: [],
  PriceADayBefore: null,
  Spot: underlyingSymbol === "BTC" ? spots.BTC : spots.ETH,
});
const withoutBrowserAlerts: BrowserAlerts = {
  permission: () => "unsupported",
  requestPermission: async () => "unsupported",
  show: () => {},
};
const level = (value: number) => formattersFor("fr").price.format(value);
const kept = () => readPriceAlerts(window.localStorage.getItem(priceAlertsStorageKey));
const keep = (alerts: readonly PriceAlert[]) =>
  window.localStorage.setItem(priceAlertsStorageKey, JSON.stringify(alerts));
const risingAlert: PriceAlert = {
  id: "alert-1",
  underlyingSymbol: "BTC",
  direction: "above",
  level: 61_000,
  reachedAt: null,
};

function site() {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const onShowChain = vi.fn();
  render(
    <QueryClientProvider client={queries}>
      <ClientNotificationsProvider alerts={withoutBrowserAlerts}>
        <NotificationCentre onShowChain={onShowChain} />
        <PriceAlertsPanel underlyings={["BTC", "ETH"]} readSpotHistory={readSpotHistory} />
        <PriceAlertWatch readSpotHistory={readSpotHistory} />
      </ClientNotificationsProvider>
    </QueryClientProvider>,
  );
  return { queries, onShowChain };
}

const firstPriceRead = (queries: QueryClient) =>
  waitFor(() => expect(queries.getQueryData(["spot-history", "BTC"])).toBeDefined());
const levelField = () => screen.getByLabelText(i18next.t("priceAlerts.reaches"));
const addButton = () => screen.getByRole("button", { name: i18next.t("priceAlerts.add") });

describe("price alerts on the markets page of a client", () => {
  beforeEach(() => {
    window.localStorage.clear();
    vi.mocked(toast).mockClear();
    spots.BTC = 60_000;
    spots.ETH = 3_000;
  });

  it("creates an alert on the side of the price where its level is, then removes it", async () => {
    site();
    expect(addButton()).toBeDisabled();
    fireEvent.change(screen.getByLabelText(i18next.t("priceAlerts.when")), { target: { value: "ETH" } });
    fireEvent.change(levelField(), { target: { value: "2500,5" } });
    await waitFor(() => expect(addButton()).toBeEnabled());
    fireEvent.click(addButton());

    const text = i18next.t("priceAlerts.below", { underlying: "ETH", level: level(2_500.5) });
    const list = screen.getByRole("list", { name: i18next.t("priceAlerts.title") });
    expect(within(list).getByRole("listitem")).toHaveTextContent(text.replace(/\s/g, " "));
    expect(kept()).toMatchObject([{ underlyingSymbol: "ETH", direction: "below", level: 2_500.5, reachedAt: null }]);
    expect(levelField()).toHaveValue("");

    fireEvent.click(within(list).getByRole("button"));
    expect(kept()).toEqual([]);
    expect(screen.queryByRole("list", { name: i18next.t("priceAlerts.title") })).toBeNull();
  });

  it("refuses an alert without a level, without a price of the market, or beyond the most it keeps", async () => {
    spots.BTC = null;
    keep(Array.from({ length: mostPriceAlerts - 1 }, (_, index) => ({ ...risingAlert, id: `alert-${index}` })));
    const { queries } = site();
    await firstPriceRead(queries);
    fireEvent.change(levelField(), { target: { value: "62000" } });
    fireEvent.submit(levelField());
    expect(kept()).toHaveLength(mostPriceAlerts - 1);

    spots.BTC = 60_000;
    await act(() => queries.invalidateQueries());
    await waitFor(() => expect(addButton()).toBeEnabled());
    fireEvent.click(addButton());
    expect(kept()).toHaveLength(mostPriceAlerts);
    expect(screen.getByText(i18next.t("priceAlerts.full", { count: mostPriceAlerts }))).toBeInTheDocument();
    fireEvent.change(levelField(), { target: { value: "62000" } });
    expect(addButton()).toBeDisabled();
  });

  it("tells the client once when the price is reached, and opens the market from the notification", async () => {
    keep([risingAlert]);
    const { queries, onShowChain } = site();
    await firstPriceRead(queries);
    expect(toast).not.toHaveBeenCalled();

    spots.BTC = 61_200;
    await act(() => queries.invalidateQueries());
    const text = i18next.t("client.notifications.priceReached.above", { underlying: "BTC", level: level(61_000) });
    await waitFor(() => expect(toast).toHaveBeenCalledWith(text));
    expect(kept()[0]?.reachedAt).toBeGreaterThan(0);

    spots.BTC = 61_500;
    await act(() => queries.invalidateQueries());
    expect(toast).toHaveBeenCalledTimes(1);

    fireEvent.click(
      screen.getByRole("button", { name: i18next.t("client.notifications.openWithUnread", { count: 1 }) }),
    );
    const centre = await screen.findByRole("dialog");
    fireEvent.click(within(centre).getByRole("button", { name: new RegExp(text.slice(0, 12)) }));
    expect(onShowChain).toHaveBeenCalledWith({ underlyingSymbol: "BTC", expiryDate: "" });
  });

  it("follows the alerts changed in another tab and the language of the client", async () => {
    site();
    const alerts = JSON.stringify([{ ...risingAlert, reachedAt: Date.UTC(2026, 11, 3, 9) }]);
    act(() => {
      window.dispatchEvent(new StorageEvent("storage", { key: "another-key", newValue: alerts }));
    });
    expect(screen.queryByRole("listitem")).toBeNull();
    act(() => {
      window.dispatchEvent(new StorageEvent("storage", { key: priceAlertsStorageKey, newValue: alerts }));
    });
    expect(screen.getByRole("listitem")).toHaveAttribute("data-reached", "true");

    await act(() => i18next.changeLanguage("en"));
    expect(screen.getByText("BTC rises to 61,000.00")).toBeInTheDocument();
    await act(() => i18next.changeLanguage("fr"));
  });

  it("keeps working without alerts when the browser refuses its storage", async () => {
    const refused = vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("refused");
    });
    site();
    fireEvent.change(levelField(), { target: { value: "62000" } });
    await waitFor(() => expect(addButton()).toBeEnabled());
    fireEvent.click(addButton());

    expect(screen.queryByRole("listitem")).toBeNull();
    refused.mockRestore();
  });
});
