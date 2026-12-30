// @vitest-environment jsdom

import { QuoteTicket } from "@pricing/desk-kit/quotes/QuoteTicket";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage, QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { QuoteTicketsProvider, useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { flashOf, priceFlashDurationInMilliseconds, usePriceFlash } from "@pricing/desk-kit/quotes/usePriceFlash";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, fireEvent, render, renderHook, screen, waitFor, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { recentDecisionCount } from "./DecisionHistory";
import { QuoteBlotter } from "./QuoteBlotter";

const deskState: { status: DeskQuotingMessage } = {
  status: {
    IsHalted: false,
    HaltedAtUnixMilliseconds: null,
    HaltedBy: null,
    Reason: null,
    Exposure: [],
    NetVegaPerVolatilityPoint: "0",
    MaximumNetDollarDeltaPerUnderlying: "5000000",
    MaximumNetVegaPerVolatilityPoint: "250000",
    WorstStressLoss: "0",
    MaximumStressLoss: "5000000",
    LargestExpiryVega: null,
    MaximumNetVegaPerExpiry: "150000",
    LargestNearExpiryLoss: null,
    NearExpiryLossToWarnAt: "100000",
    AwaitedHedges: null,
    PresentTraders: null,
    SignsAs: null,
    AbsenceHaltAtUnixMilliseconds: null,
    LiftedHalts: [],
    LimitRaises: [],
    Hedges: null,
  },
};

function fakeClient() {
  const watchers = new Map<string, (view: QuoteStreamMessage) => void>();
  let blotter: ((views: QuoteStreamMessage[]) => void) | null = null;
  const client = {
    requestStream: vi.fn(async () =>
      quoteStream({ QuoteVersion: 0, Bid: null, Ask: null, ValidUntilUnixMilliseconds: null }),
    ),
    watchStream: vi.fn((requestId: string, onView: (view: QuoteStreamMessage) => void) => {
      watchers.set(requestId, onView);
      return () => watchers.delete(requestId);
    }),
    accept: vi.fn(async () => ({
      IsAccepted: true,
      Rejection: null,
      TradeId: "trade-1",
      Price: "3615",
      AcceptableQuantity: null,
    })),
    acceptPart: vi.fn(async () => ({
      IsAccepted: true,
      Rejection: null,
      TradeId: "trade-1",
      Price: "3615",
      AcceptableQuantity: null,
    })),
    cancel: vi.fn(async () => {}),
    watchBlotter: vi.fn((onViews: (views: QuoteStreamMessage[]) => void) => {
      blotter = onViews;
      return () => {
        blotter = null;
      };
    }),
    adjustAutomaticPricing: vi.fn(async () => {}),
    shiftVolatility: vi.fn(async () => {}),
    priceManually: vi.fn(async () => {}),
    priceByLeg: vi.fn(async () => {}),
    pull: vi.fn(async () => {}),
    resume: vi.fn(async () => {}),
    reject: vi.fn(async () => {}),
    requestStrategy: vi.fn(async () => quoteStream({ StrategyName: "Call spread" })),
    haltQuoting: vi.fn(async () => 2),
    resumeQuoting: vi.fn(async () => {}),
    askLimitRaise: vi.fn(async () => null),
    approveLimitRaise: vi.fn(async () => null),
    endLimitRaise: vi.fn(async () => null),
    describeDesk: vi.fn(async () => deskState.status),
    reportPresence: vi.fn(async () => {}),
    takeOn: vi.fn(async () => {}),
    handOver: vi.fn(async () => {}),
    release: vi.fn(async () => {}),
    describeAutoPricingRules: vi.fn(async () => ({
      Rules: [],
      IsFromConfiguration: true,
      ChangedBy: null,
      ChangedAtUnixMilliseconds: null,
      ClientTiers: [],
    })),
    setAutoPricingRules: vi.fn(async () => null),
    setClientTier: vi.fn(async () => null),
    hedge: vi.fn(async () => ({ IsExecuted: false, Refusal: "NoVenuePrice", Hedge: null })),
    startParentOrder: vi.fn(async () => Promise.reject(new Error("no parent order in this view"))),
    describeParentOrders: vi.fn(async () => []),
    stopOwnParentOrder: vi.fn(),
    describeDeskParentOrders: vi.fn(async () => []),
    pauseParentOrder: vi.fn(async () => Promise.reject(new Error("no parent order in this view"))),
    resumeParentOrder: vi.fn(async () => Promise.reject(new Error("no parent order in this view"))),
    stopParentOrder: vi.fn(async () => Promise.reject(new Error("no parent order in this view"))),
    startHedgeOrder: vi.fn(async () => Promise.reject(new Error("no hedge order in this view"))),
    pauseHedgeOrder: vi.fn(async () => Promise.reject(new Error("no hedge order in this view"))),
    resumeHedgeOrder: vi.fn(async () => Promise.reject(new Error("no hedge order in this view"))),
    cancelHedgeOrder: vi.fn(async () => Promise.reject(new Error("no hedge order in this view"))),
    describeHedgeOrders: vi.fn(async () => []),
    describeDeskStress: vi.fn(),
    describeValueAtRisk: vi.fn(),
    describeHedgeResult: vi.fn(),
    proposeStressHedges: vi.fn(),
    describeTradeRisk: vi.fn(async () => null),
    estimateHedgeCost: vi.fn(async () => ({ AtOnce: null, OverTime: null })),
  } satisfies QuoteRequestClient;
  return {
    client,
    push: (view: QuoteStreamMessage) => act(() => watchers.get(view.RequestId)?.(view)),
    pushBlotter: (views: QuoteStreamMessage[]) => act(() => blotter?.(views)),
  };
}

const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

function withClient(client: QuoteRequestClient, children: ReactNode) {
  return (
    <QueryClientProvider client={queryClient}>
      <QuoteRequestClientContext.Provider value={client}>{children}</QuoteRequestClientContext.Provider>
    </QueryClientProvider>
  );
}

const laterExpiry = "2099-01-30";
const listedGateway: Record<string, unknown> = {
  "/api/instruments/underlyings/BTC/expiries": ["2026-12-25", laterExpiry, "2099-02-27"],
  [`/api/instruments/option-chains/BTC/${laterExpiry}`]: [
    { optionId: "put-60000-later", right: 1, strike: 60_000, expiryDate: laterExpiry },
    { optionId: "call-60000-later", right: 0, strike: 60_000, expiryDate: laterExpiry },
  ],
};

beforeEach(() => {
  queryClient.clear();
  vi.stubGlobal(
    "fetch",
    vi.fn(async (path: string) =>
      path in listedGateway
        ? new Response(JSON.stringify(listedGateway[path]), { status: 200 })
        : new Response(null, { status: 404 }),
    ),
  );
});

afterEach(() => vi.unstubAllGlobals());

const christmasPut = {
  optionId: "put-60000",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: 60_000,
  right: "Put" as const,
};
const christmasCall = { ...christmasPut, optionId: "call-60000", right: "Call" as const };
const christmasCallOnItsChain = {
  ...christmasCall,
  chainStrikes: [55_000, 60_000, 65_000].map((strike) => ({
    strike,
    callOptionId: `call-${strike}`,
    putOptionId: `put-${strike}`,
  })),
};

function OptionPicker() {
  const { open } = useQuoteTickets();
  return (
    <>
      <button type="button" onClick={() => open(christmasPut)}>
        pick put
      </button>
      <button type="button" onClick={() => open(christmasCall)}>
        pick call
      </button>
      <button type="button" onClick={() => open(christmasCallOnItsChain)}>
        pick call on its chain
      </button>
    </>
  );
}

describe("request for stream ticket", () => {
  afterEach(cleanup);

  function renderTicket(client: QuoteRequestClient, showTicket = true) {
    const desk = (isShown: boolean) =>
      withClient(
        client,
        <QuoteTicketsProvider>
          <OptionPicker />
          {isShown && <QuoteTicket />}
        </QuoteTicketsProvider>,
      );
    const rendered = render(desk(showTicket));
    return { ...rendered, showTicket: (isShown: boolean) => rendered.rerender(desk(isShown)) };
  }

  it("stays out of the side column until the client chooses an option", () => {
    renderTicket(fakeClient().client);

    expect(screen.queryByRole("region", { name: /^Ticket de prix/ })).toBeNull();
    expect(screen.queryByRole("region", { name: "Demande de prix" })).toBeNull();
  });

  it("builds a call spread from the clicked strike and the next one up, then asks a price for the package", async () => {
    const { client } = fakeClient();
    renderTicket(client);
    fireEvent.click(screen.getByRole("button", { name: "pick call on its chain" }));

    const picker = screen.getByRole("group", { name: "Stratégie" });
    fireEvent.click(within(picker).getByRole("button", { name: "Call spread" }));
    const ticket = screen.getByRole("region", {
      name: /Ticket de prix BTC 25 déc\. 26 Call spread \+1 60\s000 C \/ −1 65\s000 C/,
    });
    fireEvent.click(within(ticket).getByRole("button", { name: "Demander un prix" }));

    await waitFor(() =>
      expect(client.requestStrategy).toHaveBeenCalledWith(
        "Call spread",
        christmasCallOnItsChain,
        [
          { optionId: "call-60000", strike: 60_000, right: "Call", ratio: 1, direction: "Buy" },
          { optionId: "call-65000", strike: 65_000, right: "Call", ratio: 1, direction: "Sell" },
        ],
        "1",
        false,
      ),
    );
    expect(client.requestStream).not.toHaveBeenCalled();
  });

  it("draws each preset as the shape of its payoff, keeping its name as what the button says", async () => {
    const { client } = fakeClient();
    renderTicket(client);
    fireEvent.click(screen.getByRole("button", { name: "pick call on its chain" }));

    const picker = screen.getByRole("group", { name: "Stratégie" });
    const spread = await within(picker).findByRole("button", { name: "Call spread" });
    const calendar = await within(picker).findByRole("button", { name: "Calendar" });

    expect(spread.querySelector("svg.preset-picture path")?.getAttribute("d")).toMatch(/^M0\.0,/);
    expect(spread.querySelector("svg")).toHaveAttribute("aria-hidden", "true");
    expect(calendar.querySelector("svg")).toBeNull();
  });

  it("sells the clicked call and buys the same call at the next listed expiry for a calendar", async () => {
    const { client } = fakeClient();
    renderTicket(client);
    fireEvent.click(screen.getByRole("button", { name: "pick call on its chain" }));

    const picker = screen.getByRole("group", { name: "Stratégie" });
    fireEvent.click(await within(picker).findByRole("button", { name: "Calendar" }));
    const ticket = screen.getByRole("region", {
      name: /Calendar −1 25 déc\. 26 60\s000 C \/ \+1 30 janv\. 99 60\s000 C/,
    });
    fireEvent.click(within(ticket).getByRole("button", { name: "Demander un prix" }));

    await waitFor(() =>
      expect(client.requestStrategy).toHaveBeenCalledWith(
        "Calendar",
        christmasCallOnItsChain,
        [
          {
            optionId: "call-60000",
            strike: 60_000,
            right: "Call",
            ratio: 1,
            direction: "Sell",
            expiryDate: "2026-12-25",
          },
          {
            optionId: "call-60000-later",
            strike: 60_000,
            right: "Call",
            ratio: 1,
            direction: "Buy",
            expiryDate: laterExpiry,
          },
        ],
        "1",
        false,
      ),
    );
  });

  it("offers no strategy when the chain around the clicked strike is unknown", () => {
    renderTicket(fakeClient().client);
    fireEvent.click(screen.getByRole("button", { name: "pick call" }));

    expect(screen.queryByRole("group", { name: "Stratégie" })).not.toBeInTheDocument();
  });

  it("names the option so the client only chooses the quantity, then buys at the ask", async () => {
    const { client, push } = fakeClient();
    renderTicket(client);
    fireEvent.click(screen.getByRole("button", { name: "pick put" }));

    const ticket = screen.getByRole("region", { name: /Ticket de prix BTC 25 déc\. 26 60\s000 Put/ });
    fireEvent.click(within(ticket).getByRole("button", { name: "10" }));
    fireEvent.click(within(ticket).getByRole("button", { name: "Demander un prix" }));

    await waitFor(() => expect(client.requestStream).toHaveBeenCalledWith(christmasPut, "10", false));
    expect(await screen.findByText("En attente du prix…")).toBeInTheDocument();
    await waitFor(() => expect(client.watchStream).toHaveBeenCalled());
    push(
      quoteStream({
        QuoteVersion: 3,
        Bid: "3580",
        Ask: "3625",
        ValidUntilUnixMilliseconds: Date.now() + 60_000,
        SizeTicksOnBid: 3,
        SizeTicksOnAsk: 1,
      }),
    );
    expect(screen.getByTestId("quote-validity")).toHaveTextContent("Cotation n° 3");
    expect(screen.getByTestId("quote-screen")).toHaveTextContent(/Écran 3\s600,00 \/ 3\s620,00/);
    expect(screen.getByTestId("quote-size")).toHaveTextContent("Taille au-delà de l'écran : +3 t bid, +1 t ask");

    fireEvent.click(screen.getByRole("button", { name: /Acheter 3\s625,00/ }));

    await waitFor(() => expect(client.accept).toHaveBeenCalledWith("request-1", 3, "Buy", "3625"));
    push(quoteStream({ Status: "Accepted", TradeSide: "Buy", TradePrice: "3625", Bid: null, Ask: null }));
    expect(screen.getByRole("status")).toHaveTextContent(/Achat de 10 à 3\s625,00/);
    fireEvent.click(screen.getByRole("button", { name: "Nouvelle demande" }));
    expect(screen.getByRole("button", { name: "Demander un prix" })).toBeInTheDocument();
  });

  it("flashes a moving price for a moment, up or down", () => {
    vi.useFakeTimers();
    try {
      const { result, rerender } = renderHook(({ price }) => usePriceFlash(price), { initialProps: { price: 100 } });

      rerender({ price: 101 });
      expect(result.current).toBe("up");
      rerender({ price: 99 });
      expect(result.current).toBe("down");
      act(() => vi.advanceTimersByTime(priceFlashDurationInMilliseconds));
      expect(result.current).toBeNull();
      rerender({ price: 99 });
      expect(result.current).toBeNull();
    } finally {
      vi.useRealTimers();
    }
  });

  it("keeps following the stream after the ticket was hidden by another view", async () => {
    const { client, push } = fakeClient();
    const { showTicket } = renderTicket(client);
    fireEvent.click(screen.getByRole("button", { name: "pick put" }));
    fireEvent.click(screen.getByRole("button", { name: "Demander un prix" }));
    await screen.findByText("En attente du prix…");
    await waitFor(() => expect(client.watchStream).toHaveBeenCalled());

    showTicket(false);
    showTicket(true);
    push(quoteStream({ Bid: "3580", Ask: "3625", ValidUntilUnixMilliseconds: Date.now() + 60_000 }));

    expect(client.watchStream).toHaveBeenCalledTimes(2);
    expect(screen.getByRole("button", { name: /Acheter 3\s625,00/ })).toBeEnabled();
  });

  it("cancels the open stream when the client picks another option", async () => {
    const { client, push } = fakeClient();
    renderTicket(client);
    fireEvent.click(screen.getByRole("button", { name: "pick put" }));
    fireEvent.click(screen.getByRole("button", { name: "Demander un prix" }));
    await screen.findByText("En attente du prix…");
    await waitFor(() => expect(client.watchStream).toHaveBeenCalled());
    push(quoteStream({ ValidUntilUnixMilliseconds: Date.now() + 60_000 }));

    fireEvent.click(screen.getByRole("button", { name: "pick call" }));

    await waitFor(() => expect(client.cancel).toHaveBeenCalledWith("request-1"));
    expect(screen.getByRole("region", { name: /60\s000 Call/ })).toBeInTheDocument();
  });

  it("tells the client the desk rejected the request and why", async () => {
    const { client, push } = fakeClient();
    renderTicket(client);
    fireEvent.click(screen.getByRole("button", { name: "pick put" }));
    fireEvent.click(screen.getByRole("button", { name: "Demander un prix" }));
    await screen.findByText("En attente du prix…");
    await waitFor(() => expect(client.watchStream).toHaveBeenCalled());

    push(quoteStream({ Status: "Rejected", RejectionReason: "Size too large", Bid: null, Ask: null }));

    expect(screen.getByRole("status")).toHaveTextContent("Refusé par le desk : Size too large");
    expect(screen.queryByRole("button", { name: /Acheter/ })).toBeNull();
    expect(screen.getByRole("button", { name: "Nouvelle demande" })).toBeInTheDocument();
  });

  it("refuses a quantity that is not positive", () => {
    renderTicket(fakeClient().client);
    fireEvent.click(screen.getByRole("button", { name: "pick put" }));

    fireEvent.change(screen.getByLabelText("Quantité"), { target: { value: "0" } });

    expect(screen.getByText("Quantité positive attendue")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Demander un prix" })).toBeDisabled();
  });

  it("explains why a hit was refused by the desk", async () => {
    const { client, push } = fakeClient();
    client.accept.mockResolvedValue({
      IsAccepted: false,
      Rejection: "StaleQuote",
      TradeId: null,
      Price: null,
    } as never);
    renderTicket(client);
    fireEvent.click(screen.getByRole("button", { name: "pick put" }));
    fireEvent.click(screen.getByRole("button", { name: "Demander un prix" }));
    await screen.findByText("En attente du prix…");
    await waitFor(() => expect(client.watchStream).toHaveBeenCalled());
    push(quoteStream({ ValidUntilUnixMilliseconds: Date.now() + 60_000 }));

    fireEvent.click(screen.getByRole("button", { name: /Vendre 3\s590,00/ }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Le prix a changé, réessayez");
  });

  it("shows the refusal of the request itself", async () => {
    const { client } = fakeClient();
    client.requestStream.mockRejectedValue(
      new Error("HubException: A stream is requested for a quantity between 0 and 1000."),
    );
    renderTicket(client);
    fireEvent.click(screen.getByRole("button", { name: "pick put" }));

    fireEvent.click(screen.getByRole("button", { name: "Demander un prix" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Demande refusée : A stream is requested for a quantity between 0 and 1000.",
    );
  });

  it("does not let the client sell an option the desk only offers, and lets them cancel", async () => {
    const { client, push } = fakeClient();
    renderTicket(client);
    fireEvent.click(screen.getByRole("button", { name: "pick put" }));
    fireEvent.click(screen.getByRole("button", { name: "Demander un prix" }));
    await screen.findByText("En attente du prix…");
    await waitFor(() => expect(client.watchStream).toHaveBeenCalled());
    push(quoteStream({ Bid: null, Ask: "2", ValidUntilUnixMilliseconds: Date.now() + 60_000 }));

    expect(screen.getByRole("button", { name: "Pas de prix" })).toBeDisabled();
    fireEvent.click(screen.getByRole("button", { name: "Annuler la demande" }));

    await waitFor(() => expect(client.cancel).toHaveBeenCalledWith("request-1"));
  });

  it.each([
    [100, 101, "up"],
    [100, 99, "down"],
    [100, 100, null],
    [Number.NaN, 100, null],
  ])("a move from %s to %s flashes %s", (previous, next, flash) => {
    expect(flashOf(previous, next)).toBe(flash);
  });
});

describe("trader blotter", () => {
  afterEach(() => {
    cleanup();
    deskState.status = {
      IsHalted: false,
      HaltedAtUnixMilliseconds: null,
      HaltedBy: null,
      Reason: null,
      Exposure: [],
      NetVegaPerVolatilityPoint: "0",
      MaximumNetDollarDeltaPerUnderlying: "5000000",
      MaximumNetVegaPerVolatilityPoint: "250000",
      WorstStressLoss: "0",
      MaximumStressLoss: "5000000",
      LargestExpiryVega: null,
      MaximumNetVegaPerExpiry: "150000",
      LargestNearExpiryLoss: null,
      NearExpiryLossToWarnAt: "100000",
      AwaitedHedges: null,
      PresentTraders: null,
      SignsAs: null,
      AbsenceHaltAtUnixMilliseconds: null,
      LiftedHalts: [],
      LimitRaises: [],
      Hedges: null,
    };
  });

  it("halts every price with a reason, shows who halted the desk, then resumes quoting", async () => {
    const { client } = fakeClient();
    client.haltQuoting.mockImplementation(async () => {
      deskState.status = {
        IsHalted: true,
        HaltedAtUnixMilliseconds: Date.UTC(2026, 10, 27, 21, 0, 0),
        HaltedBy: "alice",
        Reason: "venue outage",
        Exposure: [],
        NetVegaPerVolatilityPoint: "0",
        MaximumNetDollarDeltaPerUnderlying: "5000000",
        MaximumNetVegaPerVolatilityPoint: "250000",
        WorstStressLoss: "0",
        MaximumStressLoss: "5000000",
        LargestExpiryVega: null,
        MaximumNetVegaPerExpiry: "150000",
        LargestNearExpiryLoss: null,
        NearExpiryLossToWarnAt: "100000",
        AwaitedHedges: null,
        PresentTraders: null,
        SignsAs: null,
        AbsenceHaltAtUnixMilliseconds: null,
        LiftedHalts: [],
        LimitRaises: [],
        Hedges: null,
      };
      return 2;
    });
    client.resumeQuoting.mockImplementation(async () => {
      deskState.status = {
        IsHalted: false,
        HaltedAtUnixMilliseconds: null,
        HaltedBy: null,
        Reason: null,
        Exposure: [],
        NetVegaPerVolatilityPoint: "0",
        MaximumNetDollarDeltaPerUnderlying: "5000000",
        MaximumNetVegaPerVolatilityPoint: "250000",
        WorstStressLoss: "0",
        MaximumStressLoss: "5000000",
        LargestExpiryVega: null,
        MaximumNetVegaPerExpiry: "150000",
        LargestNearExpiryLoss: null,
        NearExpiryLossToWarnAt: "100000",
        AwaitedHedges: null,
        PresentTraders: null,
        SignsAs: null,
        AbsenceHaltAtUnixMilliseconds: null,
        LiftedHalts: [],
        LimitRaises: [],
        Hedges: null,
      };
    });
    render(withClient(client, <QuoteBlotter />));
    fireEvent.click(await screen.findByRole("button", { name: "Couper la cotation…" }));
    const dialog = await screen.findByRole("dialog", { name: "Couper la cotation du desk" });
    const halt = within(dialog).getByRole("button", { name: "Couper tous les prix" });
    expect(halt).toBeDisabled();

    fireEvent.change(within(dialog).getByLabelText("Motif de la coupure"), { target: { value: "  venue outage " } });
    fireEvent.click(halt);

    expect(await screen.findByRole("status")).toHaveTextContent(
      /Cotation coupée par alice à .* : venue outage · 2 prix retirés/,
    );
    expect(client.haltQuoting).toHaveBeenCalledWith("venue outage");
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    fireEvent.click(screen.getByRole("button", { name: "Reprendre la cotation" }));
    expect(await screen.findByRole("button", { name: "Couper la cotation…" })).toBeInTheDocument();
    expect(client.resumeQuoting).toHaveBeenCalledOnce();
  });

  it("shows what each leg was priced with and shifts the volatility of this request by half a point", async () => {
    const { client, pushBlotter } = fakeClient();
    render(withClient(client, <QuoteBlotter />));
    pushBlotter([
      quoteStream({
        DeskPricing: {
          DeskDollarDeltaIfClientBuys: "0",
          DeskVegaIfClientBuys: "0",
          VolatilityShift: 1,
          PricedWith: [
            {
              OptionId: "option-1",
              TheoreticalValue: 3621.3,
              ModelVolatility: 0.52,
              Vega: 1000,
              Forward: 60400,
              SpotPrice: 60000,
              ParametersVersion: 7,
              VolatilitySource: "Smile",
              CarrySource: "PutCallParity",
              MarketTheoreticalValue: 3601.3,
              DeskMarksVersion: 0,
              ScreenBid: null,
              ScreenAsk: null,
            },
          ],
        },
      }),
    ]);

    const pricedWith = await screen.findByRole("region", { name: "Pricé avec" });
    const leg = within(pricedWith).getByTestId("priced-leg");
    expect(leg).toHaveTextContent("60000 C");
    expect(leg).toHaveTextContent(/52,0\s?%/);
    expect(leg).toHaveTextContent("smile du marché");
    expect(leg).toHaveTextContent("parité call-put");
    expect(pricedWith).toHaveTextContent("Paramètres du desk v7");
    expect(screen.getByRole("group", { name: "Vol" })).toHaveTextContent("+1,0 pt");

    fireEvent.click(screen.getByRole("button", { name: "Monter la volatilité de 0,5 pt" }));
    fireEvent.click(screen.getByRole("button", { name: "Monter la volatilité de 0,5 pt" }));
    fireEvent.click(screen.getByRole("button", { name: "Monter la volatilité de 0,5 pt" }));

    expect(screen.getByRole("group", { name: "Vol" })).toHaveTextContent("+2,5 pt");
    expect(client.shiftVolatility).toHaveBeenNthCalledWith(1, "request-1", 1.5);
    expect(client.shiftVolatility).toHaveBeenNthCalledWith(2, "request-1", 2);
    expect(client.shiftVolatility).toHaveBeenNthCalledWith(3, "request-1", 2.5);
    fireEvent.click(screen.getByRole("button", { name: "Baisser la volatilité de 0,5 pt" }));
    expect(client.shiftVolatility).toHaveBeenLastCalledWith("request-1", 2);
  });

  it("shows nothing priced for a request the engine has not valued yet", async () => {
    const { client, pushBlotter } = fakeClient();
    render(withClient(client, <QuoteBlotter />));
    pushBlotter([quoteStream()]);

    await screen.findByRole("group", { name: "Vol" });
    expect(screen.queryByRole("region", { name: "Pricé avec" })).toBeNull();
    expect(screen.getByRole("group", { name: "Vol" })).toHaveTextContent("0,0 pt");
  });

  it("shows an already halted desk when the trader opens the blotter", async () => {
    deskState.status = {
      IsHalted: true,
      HaltedAtUnixMilliseconds: Date.UTC(2026, 10, 27, 21, 0, 0),
      HaltedBy: "bob",
      Reason: "risk check",
      Exposure: [],
      NetVegaPerVolatilityPoint: "0",
      MaximumNetDollarDeltaPerUnderlying: "5000000",
      MaximumNetVegaPerVolatilityPoint: "250000",
      WorstStressLoss: "0",
      MaximumStressLoss: "5000000",
      LargestExpiryVega: null,
      MaximumNetVegaPerExpiry: "150000",
      LargestNearExpiryLoss: null,
      NearExpiryLossToWarnAt: "100000",
      AwaitedHedges: null,
      PresentTraders: null,
      SignsAs: null,
      AbsenceHaltAtUnixMilliseconds: null,
      LiftedHalts: [],
      LimitRaises: [],
      Hedges: null,
    };
    const { client } = fakeClient();

    render(withClient(client, <QuoteBlotter />));

    expect(await screen.findByRole("status")).toHaveTextContent(/Cotation coupée par bob .* : risk check$/);
  });

  it("explains why a halt was refused", async () => {
    const { client } = fakeClient();
    client.haltQuoting.mockRejectedValue(new Error("HubException: A halt gives a reason of at most 200 characters."));
    render(withClient(client, <QuoteBlotter />));

    fireEvent.click(await screen.findByRole("button", { name: "Couper la cotation…" }));
    const dialog = await screen.findByRole("dialog", { name: "Couper la cotation du desk" });
    fireEvent.change(within(dialog).getByLabelText("Motif de la coupure"), { target: { value: "x" } });
    fireEvent.click(within(dialog).getByRole("button", { name: "Couper tous les prix" }));

    expect(await screen.findByText(/A halt gives a reason of at most 200 characters\./)).toBeInTheDocument();
    expect(screen.getByRole("dialog", { name: "Couper la cotation du desk" })).toBeInTheDocument();
  });

  it("lists the streams and lets the trader widen, skew, pull and quote manually", async () => {
    const { client, pushBlotter } = fakeClient();
    render(withClient(client, <QuoteBlotter />));
    expect(screen.getByText("Aucune demande de prix pour l'instant.")).toBeInTheDocument();

    pushBlotter([quoteStream({ HalfSpreadInTicks: 2, SkewInTicks: 0, SizeTicksOnBid: 1, SizeTicksOnAsk: 2 })]);
    const row = screen.getByRole("row", { name: /trader-1/ });
    expect(within(row).getByText("Auto ±2 t · décalage 0 t")).toBeInTheDocument();
    expect(row).toHaveAttribute("aria-selected", "true");
    const detail = screen.getByRole("complementary", { name: "Détail de la demande" });
    expect(detail).toHaveTextContent(/Écran 3\s600,00 \/ 3\s620,00 · Auto ±2 t · décalage 0 t · taille \+1\/\+2 t/);
    expect(within(detail).getByRole("group", { name: "Écart" })).toHaveTextContent("±2 t");
    expect(within(detail).getByRole("group", { name: "Décalage" })).toHaveTextContent("0 t");

    fireEvent.click(within(detail).getByRole("button", { name: "Élargir l'écart" }));
    fireEvent.click(within(detail).getByRole("button", { name: "Décaler vers le bas" }));
    fireEvent.click(within(detail).getByRole("button", { name: /Retirer/ }));
    fireEvent.change(within(detail).getByLabelText("Bid manuel"), { target: { value: "3 580,5" } });
    fireEvent.click(within(detail).getByRole("button", { name: "Coter manuellement" }));

    await waitFor(() => expect(client.priceManually).toHaveBeenCalledWith("request-1", "3580.5", null));
    expect(client.adjustAutomaticPricing).toHaveBeenCalledWith("request-1", 3, 0);
    expect(client.adjustAutomaticPricing).toHaveBeenCalledWith("request-1", 3, -1);
    expect(client.pull).toHaveBeenCalledWith("request-1");
  });

  it("resumes a pulled stream, returns to automatic pricing and reports a refused action", async () => {
    const { client, pushBlotter } = fakeClient();
    client.resume.mockRejectedValue(new Error("HubException: This stream does not exist."));
    render(withClient(client, <QuoteBlotter />));

    pushBlotter([quoteStream({ Status: "Pulled", Mode: "Manual" })]);
    fireEvent.click(screen.getByRole("button", { name: "Revenir en automatique" }));
    fireEvent.click(screen.getByRole("button", { name: /Reprendre/ }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Action refusée : This stream does not exist.");
    expect(client.adjustAutomaticPricing).toHaveBeenCalledWith("request-1", 2, 0);
  });

  it("rejects a request with a reason and shows who decided what in its history", async () => {
    const { client, pushBlotter } = fakeClient();
    render(withClient(client, <QuoteBlotter />));
    pushBlotter([
      quoteStream({
        Decisions: [
          {
            AtUnixMilliseconds: Date.UTC(2026, 10, 27, 9, 0, 0),
            DecidedBy: "client-1",
            Kind: "Requested",
            Detail: "BTC 2026-12-25 60000 Call x 10",
          },
          { AtUnixMilliseconds: Date.UTC(2026, 10, 27, 9, 0, 5), DecidedBy: "ada", Kind: "Pulled", Detail: "" },
        ],
      }),
    ]);
    const detail = screen.getByRole("complementary", { name: "Détail de la demande" });

    expect(within(detail).getByRole("button", { name: "Refuser" })).toBeDisabled();
    fireEvent.change(within(detail).getByLabelText("Motif du refus"), { target: { value: "  Size too large  " } });
    fireEvent.click(within(detail).getByRole("button", { name: "Refuser" }));

    await waitFor(() => expect(client.reject).toHaveBeenCalledWith("request-1", "Size too large"));
    const history = screen.getByRole("list", { name: /Historique de la demande BTC 2026-12-25 60000/ });
    expect(
      within(history)
        .getAllByRole("listitem")
        .map((item) => item.textContent),
    ).toEqual([
      expect.stringMatching(/Retrait\s+par ada$/),
      expect.stringMatching(/Demande BTC 2026-12-25 60000 Call x 10 par client-1$/),
    ]);
  });

  it("shows the latest decisions of a long history and the whole history on demand", () => {
    const { client, pushBlotter } = fakeClient();
    render(withClient(client, <QuoteBlotter />));
    const repricings = Array.from({ length: recentDecisionCount + 2 }, (_, index) => ({
      AtUnixMilliseconds: Date.UTC(2026, 10, 27, 9, 0, index),
      DecidedBy: "ada",
      Kind: "AutomaticPricingAdjusted" as const,
      Detail: `version ${index + 1}`,
    }));
    pushBlotter([quoteStream({ Decisions: repricings })]);
    const history = screen.getByRole("list", { name: /Historique de la demande/ });
    const shownDetails = () =>
      within(history)
        .getAllByRole("listitem")
        .map((item) => /version (\d+)/.exec(item.textContent ?? "")?.[1]);

    expect(shownDetails()).toEqual(["8", "7", "6", "5", "4", "3"]);
    const showEverything = screen.getByRole("button", { name: "Voir les 8 décisions" });
    expect(showEverything).toHaveAttribute("aria-expanded", "false");
    fireEvent.click(showEverything);

    expect(shownDetails()).toEqual(["8", "7", "6", "5", "4", "3", "2", "1"]);
    const keepRecent = screen.getByRole("button", { name: "Ne garder que les 6 dernières" });
    expect(keepRecent).toHaveAttribute("aria-expanded", "true");
    fireEvent.click(keepRecent);
    expect(shownDetails()).toHaveLength(recentDecisionCount);
  });

  it("offers no history toggle while every decision is already shown", () => {
    const { client, pushBlotter } = fakeClient();
    render(withClient(client, <QuoteBlotter />));
    pushBlotter([
      quoteStream({
        Decisions: Array.from({ length: recentDecisionCount }, (_, index) => ({
          AtUnixMilliseconds: index,
          DecidedBy: "ada",
          Kind: "AutomaticPricingAdjusted" as const,
          Detail: `version ${index + 1}`,
        })),
      }),
    ]);

    expect(
      within(screen.getByRole("list", { name: /Historique de la demande/ })).getAllByRole("listitem"),
    ).toHaveLength(recentDecisionCount);
    expect(screen.queryByRole("button", { name: /décisions?$|dernières?$/ })).not.toBeInTheDocument();
  });

  it("opens the open request first, the one the trader picks next, and hides settled ones on demand", () => {
    const { client, pushBlotter } = fakeClient();
    render(withClient(client, <QuoteBlotter />));
    pushBlotter([
      quoteStream({
        RequestId: "settled-1",
        Status: "Accepted",
        TradeSide: "Buy",
        TradePrice: "3610",
        ExpiresAtUnixMilliseconds: 2,
      }),
      quoteStream({ RequestId: "open-1", ExpiresAtUnixMilliseconds: 1 }),
    ]);
    const detail = () => screen.getByRole("complementary", { name: "Détail de la demande" });
    const rows = () => screen.getAllByRole("row").filter((row) => row.hasAttribute("data-request-id"));

    expect(rows().map((row) => row.getAttribute("data-request-id"))).toEqual(["open-1"]);
    fireEvent.click(screen.getByRole("button", { name: "Réglées aujourd'hui · 1" }));
    expect(rows().map((row) => [row.getAttribute("data-request-id"), row.getAttribute("aria-selected")])).toEqual([
      ["open-1", "true"],
      ["settled-1", "false"],
    ]);
    expect(within(detail()).getByRole("button", { name: "Élargir l'écart" })).toBeInTheDocument();

    fireEvent.click(within(rows()[1] as HTMLElement).getByRole("button", { name: /BTC/ }));
    expect(detail()).toHaveTextContent("Demande réglée");

    fireEvent.click(screen.getByRole("radio", { name: "Ouvertes" }));
    expect(rows().map((row) => row.getAttribute("data-request-id"))).toEqual(["open-1"]);
    expect(within(detail()).getByRole("button", { name: "Élargir l'écart" })).toBeInTheDocument();
  });

  it("shows the reason of a rejected request", () => {
    const { client, pushBlotter } = fakeClient();
    render(withClient(client, <QuoteBlotter />));

    pushBlotter([quoteStream({ Status: "Rejected", RejectionReason: "Market too volatile", Bid: null, Ask: null })]);

    expect(screen.getByRole("row", { name: /trader-1/ })).toHaveTextContent("Market too volatile");
  });

  it("shows settled streams without actions", () => {
    const { client, pushBlotter } = fakeClient();
    render(withClient(client, <QuoteBlotter />));

    pushBlotter([quoteStream({ Status: "Accepted", TradeSide: "Sell", TradePrice: "3590" })]);

    const row = screen.getByRole("row", { name: /trader-1/ });
    expect(row).toHaveTextContent(/Vente 3\s590,00/);
    const detail = screen.getByRole("complementary", { name: "Détail de la demande" });
    expect(detail).toHaveTextContent("Demande réglée : plus aucune action possible.");
    const actionsOnTheRequest = within(detail)
      .queryAllByRole("button")
      .filter(
        (button) =>
          !within(detail)
            .getByRole("region", { name: /^Client / })
            .contains(button),
      );
    expect(actionsOnTheRequest).toEqual([]);
  });
});

describe("refused requests", () => {
  afterEach(cleanup);

  it("tell the client in plain words why the desk refused the request", async () => {
    const { client } = fakeClient();
    client.requestStream.mockRejectedValue(new Error("HubException: Refused: DeskHalted"));
    render(
      withClient(
        client,
        <QuoteTicketsProvider>
          <OptionPicker />
          <QuoteTicket />
        </QuoteTicketsProvider>,
      ),
    );
    fireEvent.click(screen.getByRole("button", { name: "pick call" }));

    fireEvent.click(screen.getByRole("button", { name: "Demander un prix" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Le desk a coupé tous les prix, réessayez plus tard");
  });
});
