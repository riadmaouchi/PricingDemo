import type { VenueHealthMessage } from "@pricing/desk-kit/desk/venueHealth";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage, QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { Router } from "wouter";
import { memoryLocation } from "wouter/memory-location";
import type { EconomicCalendar } from "../news/marketNews";
import { useInboxFocus } from "../quotes/inboxFocus";
import type { StablecoinPeg } from "../quotes/pegStatus";
import { traderAlertStorageKey } from "../quotes/traderAlerts";
import { personalAlertsStorageKey } from "./alertRules";
import { DeskAlerts } from "./DeskAlerts";

const desk = {
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "1000000", VegaPerVolatilityPoint: "0" }],
  NetVegaPerVolatilityPoint: "0",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "150000",
  WorstStressLoss: "0",
  MaximumStressLoss: "5000000",
  LargestExpiryVega: null,
  MaximumNetVegaPerExpiry: "150000",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100000",
} as unknown as DeskQuotingMessage;

const deskAt = (dollarDelta: string, changes: Partial<DeskQuotingMessage> = {}): DeskQuotingMessage => ({
  ...desk,
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: dollarDelta, VegaPerVolatilityPoint: "0" }],
  ...changes,
});

const venueOf = (changes: Partial<VenueHealthMessage>) =>
  ({
    Venue: "deribit",
    IsSpotFresh: true,
    SpotQuotedAtUnixMilliseconds: Date.now(),
    AreOptionsFresh: true,
    OptionsQuotedAtUnixMilliseconds: Date.now(),
    ...changes,
  }) as VenueHealthMessage;

const pegOf = (Status: StablecoinPeg["Status"], Deviation: number): StablecoinPeg => ({
  Token: "USDC",
  ReferenceCurrency: "USD",
  PriceInReference: 1 + Deviation,
  Deviation,
  QuotedAtUnixMilliseconds: 0,
  Status,
});

function FocusedRequest() {
  return <output data-testid="focused">{useInboxFocus()?.requestId ?? ""}</output>;
}

function show(
  market: { health?: VenueHealthMessage[]; pegs?: StablecoinPeg[]; calendar?: EconomicCalendar } = {},
  streams: QuoteStreamMessage[] = [],
  firstDesk = desk,
) {
  const answers = { health: [venueOf({})], pegs: [pegOf("Held", 0)], ...market };
  vi.stubGlobal("fetch", async () =>
    answers.calendar ? Response.json(answers.calendar) : new Response(null, { status: 502 }),
  );
  const client = {
    watchBlotter: (follow: (views: QuoteStreamMessage[]) => void) => {
      follow(streams);
      return () => {};
    },
  } as unknown as QuoteRequestClient;
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const place = memoryLocation({ path: "/positions", record: true });
  const chime = vi.fn();
  const browserAlerts = {
    permission: () => "granted" as const,
    requestPermission: async () => "granted" as const,
    show: vi.fn(),
  };
  const screenWith = (shownDesk: DeskQuotingMessage) => (
    <QueryClientProvider client={queries}>
      <QuoteRequestClientContext.Provider value={client}>
        <Router hook={place.hook}>
          <DeskAlerts
            desk={shownDesk}
            readVenueHealth={async () => answers.health}
            readPegs={async () => answers.pegs}
            browserAlerts={browserAlerts}
            chime={chime}
          />
          <FocusedRequest />
        </Router>
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>
  );
  const view = render(screenWith(firstDesk));
  return {
    answers,
    chime,
    browserAlerts,
    place,
    deskBecomes: (next: DeskQuotingMessage) => view.rerender(screenWith(next)),
    readAgain: () => act(() => queries.refetchQueries()),
    everythingRead: () => waitFor(() => expect(queries.isFetching()).toBe(0)),
  };
}

const badge = () => screen.getByRole("button", { name: /^Alertes \(/ });
const openList = () => {
  fireEvent.click(badge());
  return within(screen.getByRole("region", { name: i18next.t("deskAlerts.title") }));
};
const plain = (text: string | null | undefined) => (text ?? "").replace(/\s/g, " ");

describe("the alerts of the desk", () => {
  beforeEach(() => {
    window.localStorage.clear();
    vi.spyOn(toast, "warning");
    vi.spyOn(toast, "info");
  });
  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it("says when there is nothing to report", async () => {
    const { everythingRead } = show();
    await everythingRead();

    expect(badge()).toHaveTextContent("Alertes (0)");
    expect(badge()).toHaveAttribute("data-severity", "none");
    expect(openList().getByText(i18next.t("deskAlerts.none"))).toBeInTheDocument();
    expect(screen.getByRole("dialog")).toHaveFocus();
  });

  it("lists every kind in one place, what presses first, each with the screen where to act", async () => {
    window.localStorage.setItem(
      personalAlertsStorageKey,
      JSON.stringify([
        { id: "a", measure: "spot", underlyingSymbol: "ETH", direction: "above", level: 3_000, reachedAt: Date.now() },
        { id: "b", measure: "limit", underlyingSymbol: null, direction: "above", level: 0.7, reachedAt: Date.now() },
        { id: "c", measure: "spot", underlyingSymbol: "SOL", direction: "above", level: 1, reachedAt: 0 },
      ]),
    );
    const { everythingRead } = show(
      {
        health: [
          venueOf({ Venue: "binance", IsSpotFresh: false, SpotQuotedAtUnixMilliseconds: Date.now() - 300_000 }),
          venueOf({ Venue: "acme", IsSpotFresh: false, SpotQuotedAtUnixMilliseconds: Date.now() - 300_000 }),
        ],
        pegs: [pegOf("Lost", -0.12)],
        calendar: {
          events: [
            { kind: "Inflation", scheduledAt: new Date(Date.now() + 1_800_000).toISOString(), source: "test" },
            { kind: "Employment", scheduledAt: new Date(Date.now() + 300_000).toISOString(), source: "test" },
          ],
          unavailableKinds: [],
        },
      },
      [],
      deskAt("4500000", { WorstStressLoss: "5500000" }),
    );
    await everythingRead();

    const lines = (await waitFor(() => {
      expect(badge()).toHaveTextContent("Alertes (10)");
      return openList().getAllByRole("listitem");
    })) as HTMLElement[];
    expect(badge()).toHaveAttribute("data-severity", "urgent");
    expect(
      lines.map((line) => [
        line.getAttribute("data-severity"),
        plain(line.querySelector('[data-testid="desk-alert-text"]')?.textContent),
        within(line).getByRole("link").getAttribute("href"),
      ]),
    ).toEqual([
      ["urgent", expect.stringMatching(/au-delà de sa limite/), "/positions"],
      ["urgent", expect.stringMatching(/^BTC : aucune plateforme/), "/markets"],
      ["urgent", expect.stringMatching(/USDC a perdu sa parité/), "/markets"],
      ["watch", expect.stringMatching(/BTC.* à plus de 80 %/), "/station"],
      ["watch", "Binance ne répond plus sur BTC", "/markets"],
      ["watch", "acme ne répond plus sur BTC", "/markets"],
      ["watch", expect.stringMatching(/ETH au-dessus de/), "/chain/ETH"],
      ["watch", expect.stringMatching(/Limite la plus utilisée/), "/positions"],
      ["watch", expect.stringMatching(/5 min/), "/news"],
      ["coming", expect.stringMatching(/30 min/), "/news"],
    ]);
    expect(toast.warning).not.toHaveBeenCalled();
  });

  it("leads to the request about to expire, and closes the list", async () => {
    const { place, everythingRead } = show({}, [
      quoteStream({ RequestId: "soon", ExpiresAtUnixMilliseconds: Date.now() + 9_000 }),
      quoteStream({ RequestId: "later", ExpiresAtUnixMilliseconds: Date.now() + 90_000 }),
    ]);
    await everythingRead();
    const list = openList();
    expect(list.getAllByRole("listitem")).toHaveLength(1);

    fireEvent.click(list.getByRole("link", { name: i18next.t("deskAlerts.answer") }));

    expect(screen.getByTestId("focused")).toHaveTextContent("soon");
    expect(place.history).toEqual(["/positions", "/requests"]);
    await waitFor(() => expect(screen.queryByRole("region", { name: i18next.t("deskAlerts.title") })).toBeNull());
  });

  it("announces what gets worse once, and rings only for what presses", async () => {
    window.localStorage.setItem(traderAlertStorageKey, JSON.stringify({ sound: true, quiet: false }));
    vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
    const { answers, deskBecomes, readAgain, everythingRead, chime, browserAlerts } = show();
    await everythingRead();

    deskBecomes(deskAt("4500000"));
    expect(toast.warning).toHaveBeenCalledTimes(1);
    expect(chime).not.toHaveBeenCalled();
    deskBecomes(deskAt("4600000"));
    expect(toast.warning).toHaveBeenCalledTimes(1);

    deskBecomes(deskAt("5100000"));
    expect(toast.warning).toHaveBeenCalledTimes(2);
    expect(chime).toHaveBeenCalledTimes(1);

    answers.pegs = [pegOf("Strained", -0.003)];
    await readAgain();
    await waitFor(() => expect(toast.warning).toHaveBeenCalledTimes(3));
    expect(chime).toHaveBeenCalledTimes(1);
    expect(browserAlerts.show).toHaveBeenLastCalledWith(
      i18next.t("deskAlerts.title"),
      expect.stringMatching(/USDC s'écarte/),
      "peg-USDC",
    );
  });

  it("stays silent while the trader left the sound off", async () => {
    const { deskBecomes, everythingRead, chime } = show();
    await everythingRead();

    deskBecomes(deskAt("5100000"));

    expect(toast.warning).toHaveBeenCalledTimes(1);
    expect(chime).not.toHaveBeenCalled();
  });

  it("tells an event ahead without the tone of a warning, and follows the language", async () => {
    const { answers, readAgain, everythingRead } = show({ calendar: { events: [], unavailableKinds: [] } });
    await everythingRead();
    answers.calendar = {
      events: [{ kind: "Inflation", scheduledAt: new Date(Date.now() + 1_800_000).toISOString(), source: "test" }],
      unavailableKinds: [],
    };
    await readAgain();
    await waitFor(() => expect(toast.info).toHaveBeenCalledTimes(1));
    expect(toast.warning).not.toHaveBeenCalled();

    await act(() => i18next.changeLanguage("en"));
    expect(screen.getByRole("button", { name: "Alerts (1)" })).toBeInTheDocument();
    await act(() => i18next.changeLanguage("fr"));
  });
});
