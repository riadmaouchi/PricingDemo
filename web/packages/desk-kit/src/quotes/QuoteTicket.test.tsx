import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { useEffect } from "react";
import { deskTestInstant } from "../../../../testSetup";
import type { TraderBoard } from "../chains/traderBoard";
import { formattersFor } from "../i18n/deskLanguage";
import type { QuoteAcceptanceMessage } from "../wire/deskWire.generated";
import { holdToTradeInMilliseconds } from "./ClientSideButton";
import { QuoteTicket } from "./QuoteTicket";
import { type QuoteRequestClient, QuoteRequestClientContext } from "./quoteRequestClient";
import type { QuotedOptionRequest, QuoteStreamMessage } from "./quoteStreams";
import { quoteStream } from "./quoteStreams.testkit";
import { QuoteTicketsProvider, useQuoteTickets } from "./quoteTickets";

const formatters = formattersFor("fr");
const shown = (text: string) => text.replace(/\s+/g, " ");
const christmasPut: QuotedOptionRequest = {
  optionId: "put-60000",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: 60_000,
  right: "Put",
};

function OpenOnMount({ option }: { option: QuotedOptionRequest }) {
  const { open } = useQuoteTickets();
  useEffect(() => open(option), [open, option]);
  return null;
}

function ticketFor(option: QuotedOptionRequest = christmasPut, board: TraderBoard | null = null) {
  const watchers = new Map<string, (view: QuoteStreamMessage) => void>();
  const stopWatching = vi.fn();
  const client = {
    requestStream: vi.fn(async () =>
      quoteStream({ QuoteVersion: 0, Bid: null, Ask: null, ValidUntilUnixMilliseconds: null }),
    ),
    watchStream: vi.fn((requestId: string, onView: (view: QuoteStreamMessage) => void) => {
      watchers.set(requestId, onView);
      return stopWatching;
    }),
    accept: vi.fn(
      async (): Promise<QuoteAcceptanceMessage> => ({
        IsAccepted: true,
        Rejection: null,
        TradeId: "trade-1",
        Price: "3615",
        AcceptableQuantity: null,
      }),
    ),
    acceptPart: vi.fn(
      async (): Promise<QuoteAcceptanceMessage> => ({
        IsAccepted: true,
        Rejection: null,
        TradeId: "trade-1",
        Price: "3615",
        AcceptableQuantity: null,
      }),
    ),
    cancel: vi.fn(async () => {}),
    watchBlotter: vi.fn(() => () => {}),
    adjustAutomaticPricing: vi.fn(async () => {}),
    shiftVolatility: vi.fn(async () => {}),
    priceManually: vi.fn(async () => {}),
    priceByLeg: vi.fn(async () => {}),
    pull: vi.fn(async () => {}),
    resume: vi.fn(async () => {}),
    reject: vi.fn(async () => {}),
    requestStrategy: vi.fn(async () => quoteStream()),
    haltQuoting: vi.fn(async () => 0),
    resumeQuoting: vi.fn(async () => {}),
    askLimitRaise: vi.fn(async () => null),
    approveLimitRaise: vi.fn(async () => null),
    endLimitRaise: vi.fn(async () => null),
    describeDesk: vi.fn(async () => ({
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
    })),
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
  const view = render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>
        <QuoteTicketsProvider>
          <OpenOnMount option={option} />
          <QuoteTicket board={board} />
        </QuoteTicketsProvider>
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return {
    client,
    stopWatching,
    view,
    push: (stream: QuoteStreamMessage) => act(() => watchers.get(stream.RequestId)?.(stream)),
  };
}

const ticket = () => screen.getByRole("region", { name: /^Ticket/ });
const requestButton = () => screen.getByRole("button", { name: i18next.t("quotes.request") });
const quantityInput = () => screen.getByLabelText(i18next.t("quotes.quantity"));

async function streaming(stream: Partial<QuoteStreamMessage> = {}) {
  const opened = ticketFor();
  fireEvent.click(requestButton());
  await waitFor(() => expect(opened.client.watchStream).toHaveBeenCalled());
  opened.push(quoteStream(stream));
  return opened;
}

describe("quote ticket", () => {
  beforeEach(() =>
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 404 })),
    ),
  );
  afterEach(() => vi.unstubAllGlobals());

  it("names the option, says it is ready and offers a quantity of one", () => {
    ticketFor();
    const title = `BTC ${formatters.expiry.format(new Date("2026-12-25T00:00:00Z"))} ${formatters.strike.format(60_000)} ${i18next.t("inspector.put")}`;

    expect(ticket()).toHaveAccessibleName(i18next.t("quotes.ticket", { option: title }));
    expect(ticket()).toHaveClass("quote-ticket");
    expect(ticket()).not.toHaveAttribute("data-request-id");
    expect(within(ticket()).getByText(i18next.t("quotes.title"))).toHaveClass("panel-title");
    expect(within(ticket()).getByText(i18next.t("quotes.ready"))).toHaveAttribute("data-variant", "secondary");
    expect(quantityInput()).toHaveValue("1");
    expect(quantityInput()).toHaveAttribute("aria-invalid", "false");
    expect(quantityInput()).toHaveAttribute("inputmode", "decimal");
    expect(within(ticket()).getByRole("button", { name: "1" })).toHaveAttribute("data-variant", "secondary");
    expect(within(ticket()).getByRole("button", { name: "5" })).toHaveAttribute("data-variant", "outline");
    expect(screen.queryByText(i18next.t("quotes.invalidQuantity"))).toBeNull();
    expect(requestButton()).toBeEnabled();
  });

  it("opened to close a position, starts at the size of the position and says which side closes it", () => {
    ticketFor({ ...christmasPut, closes: { side: "Sell", contracts: 3 } });

    expect(quantityInput()).toHaveValue("3");
    expect(within(ticket()).getByText(i18next.t("quotes.closing.sell", { contracts: "3" }))).toHaveClass(
      "quote-closing-hint",
    );
  });

  it("stops saying which side closes the position once the price was asked for", async () => {
    ticketFor({ ...christmasPut, closes: { side: "Sell", contracts: 3 } });
    fireEvent.click(requestButton());

    await waitFor(() => expect(ticket()).toHaveAttribute("data-request-id"));
    expect(within(ticket()).queryByText(i18next.t("quotes.closing.sell", { contracts: "3" }))).toBeNull();
  });

  it("opened from a request typed in words, starts at the size typed and reminds which side to hit, or none when no side was typed", () => {
    const {
      view: { unmount },
    } = ticketFor({ ...christmasPut, asked: { side: "Buy", contracts: 10 } });

    expect(quantityInput()).toHaveValue("10");
    expect(within(ticket()).getByText(i18next.t("quotes.asked.buy", { contracts: "10" }))).toHaveClass(
      "quote-closing-hint",
    );
    expect(requestButton()).toBeEnabled();
    unmount();

    ticketFor({ ...christmasPut, asked: { side: null, contracts: 2 } });
    expect(quantityInput()).toHaveValue("2");
    expect(within(ticket()).queryByText(/hit the|touchez/)).toBeNull();
  });

  it("opened on a package chosen elsewhere, requests its own legs and not those of the nearest strikes", async () => {
    const legs = [
      { optionId: "put-60000", strike: 60_000, right: "Put" as const, ratio: 1, direction: "Buy" as const },
      { optionId: "put-50000", strike: 50_000, right: "Put" as const, ratio: 1, direction: "Sell" as const },
    ];
    const option: QuotedOptionRequest = {
      ...christmasPut,
      asked: { side: "Buy", contracts: 0.4 },
      strategy: { kind: "PutSpread", legs },
    };
    const { client } = ticketFor(option);

    expect(shown(ticket().getAttribute("aria-label") ?? "")).toContain(
      shown(`+1 ${formatters.strike.format(60_000)} P / −1 ${formatters.strike.format(50_000)} P`),
    );
    fireEvent.click(requestButton());

    await waitFor(() => expect(client.requestStrategy).toHaveBeenCalledWith("Put spread", option, legs, "0.4", false));
  });

  it("opened to roll a position, starts at its size and says when no later expiry lists the option", async () => {
    ticketFor({ ...christmasPut, rolls: { side: "Buy", contracts: 4 } });

    expect(quantityInput()).toHaveValue("4");
    expect(await within(ticket()).findByText(i18next.t("quotes.rolling.noLaterExpiry"))).toHaveClass(
      "quote-closing-hint",
    );
  });

  it("opened to roll a position listed later, starts on the calendar to the next expiry and says which side rolls it", async () => {
    const laterExpiry = "2099-01-30";
    const gateway: Record<string, unknown> = {
      "/api/instruments/underlyings/BTC/expiries": ["2026-12-25", laterExpiry],
      [`/api/instruments/option-chains/BTC/${laterExpiry}`]: [
        { optionId: "put-60000-later", right: 1, strike: 60_000, expiryDate: laterExpiry },
      ],
    };
    vi.stubGlobal(
      "fetch",
      vi.fn(async (path: string) =>
        path in gateway
          ? new Response(JSON.stringify(gateway[path]), { status: 200 })
          : new Response(null, { status: 404 }),
      ),
    );

    ticketFor({
      ...christmasPut,
      chainStrikes: [{ strike: 60_000, callOptionId: "call-60000", putOptionId: "put-60000" }],
      rolls: { side: "Sell", contracts: 2 },
    });

    expect(
      await within(ticket()).findByText(
        i18next
          .t("quotes.rolling.sell", {
            contracts: "2",
            expiry: formatters.expiry.format(new Date(`${laterExpiry}T08:00:00Z`)),
          })
          .replace(/\s/g, " "),
        { normalizer: (text) => text.replace(/\s/g, " ") },
      ),
    ).toHaveClass("quote-closing-hint");
    expect(within(ticket()).getByRole("button", { name: i18next.t("quotes.strategy.Calendar") })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
  });

  it("tells the client why the desk passed in the client's own language", async () => {
    await streaming({ Status: "Rejected", RejectionReason: "reason:sizeTooLarge" });

    expect(
      await screen.findByText(
        i18next.t("quotes.rejectedBecause", { reason: i18next.t("quotes.passReasons.sizeTooLarge") }),
      ),
    ).toBeInTheDocument();
  });

  it("trades with the pointer only once the button is held, cancels on an early release, and at once from the keyboard", async () => {
    vi.spyOn(Element.prototype, "setPointerCapture").mockReturnValue(undefined);
    const { client } = await streaming();
    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout", "Date"], now: deskTestInstant });
    const buy = screen.getByRole("button", {
      name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }),
    });

    fireEvent.pointerDown(buy, { button: 0 });
    act(() => vi.advanceTimersByTime(holdToTradeInMilliseconds - 1));
    fireEvent.pointerUp(buy, { button: 0 });
    fireEvent.click(buy, { detail: 1 });
    act(() => vi.advanceTimersByTime(holdToTradeInMilliseconds));
    expect(client.accept).not.toHaveBeenCalled();

    fireEvent.pointerDown(buy, { button: 0 });
    expect(buy).toHaveAttribute("data-holding", "true");
    act(() => vi.advanceTimersByTime(holdToTradeInMilliseconds));
    expect(client.accept).toHaveBeenCalledTimes(1);
    vi.useFakeTimers({ toFake: ["Date"], now: deskTestInstant });
    await waitFor(() => expect(buy).toBeEnabled());

    fireEvent.click(buy, { detail: 0 });
    await waitFor(() => expect(client.accept).toHaveBeenCalledTimes(2));
  });

  it("keeps the hold when the page moves the button away from a still pointer, and cancels it once the pointer leaves", async () => {
    const capturePointer = vi.spyOn(Element.prototype, "setPointerCapture").mockReturnValue(undefined);
    const { client } = await streaming();
    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout", "Date"], now: deskTestInstant });
    const buy = screen.getByRole("button", {
      name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }),
    });
    vi.spyOn(buy, "getBoundingClientRect").mockReturnValue(
      DOMRect.fromRect({ x: 800, y: 480, width: 600, height: 60 }),
    );
    const pointed = { button: 0, clientX: 1_100, clientY: 510 };

    for (const [clientX, clientY] of [
      [799, 510],
      [1_401, 510],
      [1_100, 479],
      [1_100, 541],
    ]) {
      fireEvent.pointerDown(buy, pointed);
      fireEvent.pointerMove(buy, { clientX, clientY });
      expect(buy).not.toHaveAttribute("data-holding");
    }
    act(() => vi.advanceTimersByTime(holdToTradeInMilliseconds));
    expect(client.accept).not.toHaveBeenCalled();

    fireEvent.pointerDown(buy, pointed);
    fireEvent.pointerLeave(buy, pointed);
    expect(capturePointer).toHaveBeenCalled();
    act(() => vi.advanceTimersByTime(holdToTradeInMilliseconds));
    expect(client.accept).toHaveBeenCalledTimes(1);
    vi.useFakeTimers({ toFake: ["Date"], now: deskTestInstant });
  });

  it("withdraws the refusal of a hit as soon as the client tries again", async () => {
    const { client } = await streaming();
    const buy = screen.getByRole("button", {
      name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }),
    });
    client.accept.mockResolvedValueOnce({
      IsAccepted: false,
      Rejection: "StaleQuote",
      TradeId: null,
      Price: null,
      AcceptableQuantity: null,
    });
    fireEvent.click(buy, { detail: 0 });
    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("quotes.rejection.StaleQuote"));
    await waitFor(() => expect(buy).toBeEnabled());

    client.accept.mockReturnValueOnce(new Promise(() => {}));
    fireEvent.click(buy, { detail: 0 });

    await waitFor(() => expect(screen.queryByRole("alert")).not.toBeInTheDocument());
  });

  it("offers every quantity preset and picks the one the client clicks", () => {
    ticketFor();
    const presets = within(ticket()).getByRole("group", { name: i18next.t("quotes.presets") });

    expect(
      within(presets)
        .getAllByRole("button")
        .map((preset) => preset.textContent),
    ).toEqual(["1", "5", "10", "25"]);
    fireEvent.click(within(presets).getByRole("button", { name: "25" }));

    expect(quantityInput()).toHaveValue("25");
    expect(within(presets).getByRole("button", { name: "25" })).toHaveAttribute("data-variant", "secondary");
  });

  it("requests nothing for a quantity it cannot read", () => {
    const { client } = ticketFor();

    fireEvent.change(quantityInput(), { target: { value: "-2" } });

    expect(quantityInput()).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByText(i18next.t("quotes.invalidQuantity"))).toHaveClass("quote-notice");
    fireEvent.submit(requestButton().closest("form") as HTMLFormElement);
    expect(client.requestStream).not.toHaveBeenCalled();
  });

  it("disables the request while it is being sent", async () => {
    const { client } = ticketFor();
    client.requestStream.mockReturnValue(new Promise(() => {}));

    fireEvent.click(requestButton());

    await waitFor(() => expect(requestButton()).toBeDisabled());
  });

  it("explains a request the desk refuses, by its reason or by the hub's message", async () => {
    const { client } = ticketFor();
    client.requestStream.mockRejectedValueOnce(new Error("HubException: Refused: DeskHalted"));

    fireEvent.click(requestButton());

    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("quotes.refused.DeskHalted"));
    expect(screen.getByRole("alert")).toHaveClass("quote-notice");

    client.requestStream.mockRejectedValueOnce(new Error("HubException: hub unavailable"));
    fireEvent.click(requestButton());

    await waitFor(() =>
      expect(screen.getByRole("alert")).toHaveTextContent(i18next.t("quotes.failed", { reason: "hub unavailable" })),
    );
    expect(requestButton()).toBeEnabled();
  });

  it("waits for a first price, then shows the quantity, both sides and the version with its validity", async () => {
    const { push } = await streaming({ QuoteVersion: 0, Bid: null, Ask: null, ValidUntilUnixMilliseconds: null });

    expect(screen.getByTestId("quote-validity")).toHaveTextContent(i18next.t("quotes.waiting"));
    expect(
      screen.getAllByRole("button", { name: i18next.t("quotes.noPrice") }).map((side) => side.hasAttribute("disabled")),
    ).toEqual([true, true]);
    expect(ticket()).toHaveAttribute("data-request-id", "request-1");
    expect(within(ticket()).getByText(i18next.t("quotes.status.Streaming"))).toHaveAttribute("data-variant", "default");
    expect(
      within(ticket()).getByText(shown(`${i18next.t("quotes.quantity")} ${formatters.amount.format(10)}`)),
    ).toHaveClass("quote-option");

    push(quoteStream({ QuoteVersion: 4, ValidUntilUnixMilliseconds: Date.now() + 1_500 }));

    const buy = screen.getByRole("button", {
      name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }),
    });
    const sell = screen.getByRole("button", {
      name: i18next.t("quotes.sell", { price: formatters.price.format(3_590) }),
    });
    expect(buy).toBeEnabled();
    expect(buy).toHaveClass("quote-side", "quote-side--buy");
    expect(sell).toHaveClass("quote-side--sell");
    expect(within(buy).getByText(i18next.t("quotes.buyLabel"))).toHaveClass("quote-side-label");
    expect(within(sell).getByText(i18next.t("quotes.sellLabel"))).toHaveClass("quote-side-label");
    expect(buy.querySelector(".quote-side-price")?.textContent).toBe(formatters.price.format(3_615));
    expect(
      screen
        .getAllByRole("button")
        .filter((button) => button.classList.contains("quote-side"))
        .map((side) => side.classList[side.classList.length - 1]),
    ).toContain("quote-side--sell");
    expect(screen.getByTestId("quote-validity")).toHaveTextContent(
      shown(
        `${i18next.t("quotes.version", { version: 4 })} · ${i18next.t("quotes.validFor", { seconds: formatters.amount.format(1.5) })}`,
      ),
    );
    expect(screen.getByTestId("quote-size")).toHaveTextContent(i18next.t("quotes.sizeCovered"));
    expect(screen.getByTestId("quote-screen")).toHaveTextContent(
      shown(i18next.t("quotes.screen", { bid: formatters.price.format(3_600), ask: formatters.price.format(3_620) })),
    );
  });

  it("says nothing of a screen when the desk may not show the venues' market to its clients", async () => {
    await streaming({ ScreenBid: null, ScreenAsk: null, SizeTicksOnBid: 0, SizeTicksOnAsk: 0 });

    expect(await screen.findByTestId("quote-validity")).toBeInTheDocument();
    expect(screen.queryByTestId("quote-screen")).toBeNull();
    expect(screen.queryByTestId("quote-size")).toBeNull();
  });

  it("says what moves the value of the option with the greeks of its own chain only", () => {
    const christmasBoard = {
      UnderlyingSymbol: "BTC",
      ExpiryDate: "2026-12-25",
      Composition: { OptionIds: ["put-60000"], IsCall: [false], Strikes: [60_000] },
      MeasureNames: ["Delta", "Gamma", "Vega", "Theta"],
      Measures: [[-0.25], [0], [100], [-365]],
      Forward: 100_000,
      SpotPrice: 100_000,
    } as unknown as TraderBoard;

    const sameChain = ticketFor(christmasPut, christmasBoard);
    const sensitivities = screen.getByRole("region", { name: i18next.t("client.sensitivities.title") });
    expect(within(sensitivities).getAllByRole("definition")[0]).toHaveTextContent(
      i18next.t("client.sensitivities.loses", { amount: formatters.price.format(250) }),
    );
    sameChain.view.unmount();

    ticketFor(christmasPut, { ...christmasBoard, ExpiryDate: "2027-03-26" } as TraderBoard);
    expect(screen.queryByRole("region", { name: i18next.t("client.sensitivities.title") })).toBeNull();
  });

  it("draws the payoff of the option at expiry, its shape before the price and its risk at the price", async () => {
    const first = ticketFor();

    const before = screen.getByRole("figure", { name: i18next.t("quotes.payoff.title") });
    expect(before).toHaveTextContent(i18next.t("quotes.payoff.beforeThePrice"));
    expect(within(before).getByRole("img", { name: i18next.t("quotes.payoff.chart") })).toBeInTheDocument();
    first.view.unmount();

    await streaming({ Ask: "3615", Quantity: "10" });

    const atThePrice = screen.getByRole("figure", { name: i18next.t("quotes.payoff.title") });
    expect(shown(atThePrice.querySelector("figcaption")?.textContent ?? "")).toBe(
      shown(i18next.t("quotes.payoff.atThePrice", { price: formatters.price.format(3_615) })),
    );
    expect(atThePrice.querySelector(".payoff-summary-loss")?.textContent).toBe(formatters.price.format(-36_150));
    expect(atThePrice.querySelector(".payoff-summary-gain")?.textContent).toBe(formatters.price.format(563_850));
    expect(shown(atThePrice.querySelector(".payoff-summary div:last-child dd")?.textContent ?? "")).toBe(
      shown(formatters.strike.format(56_385)),
    );
  });

  it("counts the hundred units of an index contract in the payoff and in the premium of the receipt", async () => {
    const opened = ticketFor({ ...christmasPut, underlyingSymbol: "SPX", strike: 7_400 });
    fireEvent.click(requestButton());
    await waitFor(() => expect(opened.client.watchStream).toHaveBeenCalled());
    opened.push(quoteStream({ UnderlyingSymbol: "SPX", Ask: "80", Quantity: "2" }));

    const payoff = screen.getByRole("figure", { name: i18next.t("quotes.payoff.title") });
    expect(payoff.querySelector(".payoff-summary-loss")?.textContent).toBe(formatters.price.format(-16_000));

    opened.push(
      quoteStream({ UnderlyingSymbol: "SPX", Status: "Accepted", TradeSide: "Buy", TradePrice: "80", Quantity: "2" }),
    );
    const premium = await screen.findByText(i18next.t("quotes.receipt.premium"));
    expect(premium.nextElementSibling?.textContent).toBe(formatters.price.format(16_000));
  });

  it("lists the sell side before the buy side", async () => {
    await streaming();

    const sides = screen.getAllByRole("button").filter((button) => button.classList.contains("quote-side"));
    expect(sides.map((side) => side.classList.contains("quote-side--sell"))).toEqual([true, false]);
  });

  it("flashes the price of a side that moves", async () => {
    const { push } = await streaming({ Ask: "3615" });

    push(quoteStream({ Ask: "3625", QuoteVersion: 2 }));

    const buy = screen.getByRole("button", {
      name: i18next.t("quotes.buy", { price: formatters.price.format(3_625) }),
    });
    expect(buy).toHaveAttribute("data-flash", "up");
    expect(buy).toHaveClass("quote-side--flash-up");
  });

  it("shows a pulled price as waiting, without a hittable side", async () => {
    await streaming({ Status: "Pulled" });

    expect(screen.getByTestId("quote-validity")).toHaveTextContent(i18next.t("quotes.waiting"));
    expect(
      screen.getByRole("button", { name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }) }),
    ).toBeDisabled();
  });

  it("tells why a hit was refused, a missing reason as a stream no longer open", async () => {
    const { client } = await streaming();
    client.accept.mockResolvedValueOnce({
      IsAccepted: false,
      Rejection: null,
      TradeId: null,
      Price: null,
      AcceptableQuantity: null,
    });

    fireEvent.click(
      screen.getByRole("button", { name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }) }),
    );

    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("quotes.rejection.NotStreaming"));
  });

  it("offers the part of the request the desk can trade, hit in one click at the price shown", async () => {
    const { client } = await streaming();
    client.accept.mockResolvedValueOnce({
      IsAccepted: false,
      Rejection: "PremiumTooLarge",
      TradeId: null,
      Price: null,
      AcceptableQuantity: "2",
    });

    fireEvent.click(
      screen.getByRole("button", { name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }) }),
    );

    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("quotes.rejection.PremiumTooLarge"));
    expect(screen.getByText(/^Le desk peut traiter 2 des/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: i18next.t("quotes.partial.buy", { quantity: "2" }) }));

    await waitFor(() => expect(client.acceptPart).toHaveBeenCalledWith("request-1", 1, "Buy", "3615", "2"));
    expect(screen.queryByRole("button", { name: i18next.t("quotes.partial.buy", { quantity: "2" }) })).toBeNull();
  });

  it("offers nothing when the desk can trade no part of the request", async () => {
    const { client } = await streaming();
    client.accept.mockResolvedValueOnce({
      IsAccepted: false,
      Rejection: "NetDeltaTooLarge",
      TradeId: null,
      Price: null,
      AcceptableQuantity: null,
    });

    fireEvent.click(
      screen.getByRole("button", { name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }) }),
    );

    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("quotes.rejection.NetDeltaTooLarge"));
    expect(document.querySelector(".quote-partial-offer")).toBeNull();
    expect(client.acceptPart).not.toHaveBeenCalled();
  });

  it("explains a hit that fails, and clears the notice once a hit goes through", async () => {
    const { client } = await streaming();
    client.accept.mockRejectedValueOnce(new Error("HubException: connection lost"));
    const buy = () =>
      screen.getByRole("button", { name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }) });

    fireEvent.click(buy());
    expect(await screen.findByRole("alert")).toHaveTextContent(
      i18next.t("quotes.failed", { reason: "connection lost" }),
    );

    fireEvent.click(buy());

    await waitFor(() => expect(screen.queryByRole("alert")).toBeNull());
    expect(client.accept).toHaveBeenLastCalledWith("request-1", 1, "Buy", "3615");
  });

  it("sells at the bid", async () => {
    const { client } = await streaming();

    fireEvent.click(
      screen.getByRole("button", { name: i18next.t("quotes.sell", { price: formatters.price.format(3_590) }) }),
    );

    await waitFor(() => expect(client.accept).toHaveBeenCalledWith("request-1", 1, "Sell", "3590"));
  });

  it.each([
    ["3612", "improvedBy", 3, "1"],
    ["3615", "atSeenPrice", 0, "0"],
    ["3617", "worseBy", 2, "-1"],
  ] as const)(
    "tells on the receipt how a trade at %s stands against the price clicked",
    async (tradePrice, text, gap, sign) => {
      const { client, push } = await streaming();

      fireEvent.click(
        screen.getByRole("button", { name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }) }),
      );
      await waitFor(() => expect(client.accept).toHaveBeenCalledWith("request-1", 1, "Buy", "3615"));
      push(quoteStream({ Status: "Accepted", TradeSide: "Buy", TradePrice: tradePrice }));

      const saved = await screen.findByText(i18next.t("quotes.receipt.againstSeen"));
      expect(saved.nextElementSibling).toHaveTextContent(
        i18next.t(`quotes.receipt.${text}`, { amount: formatters.price.format(gap) }).replace(/\s/g, " "),
        { normalizeWhitespace: true },
      );
      expect(saved.nextElementSibling).toHaveAttribute("data-improvement", sign);
    },
  );

  it("tells on the receipt where the trade stands against the screen mid it was priced against", async () => {
    const { push } = await streaming();

    push(quoteStream({ Status: "Accepted", TradeSide: "Buy", TradePrice: "3612", ScreenMidAtTrade: "3605" }));

    const label = await screen.findByText(i18next.t("quotes.receipt.againstScreenMid"));
    expect(label.nextElementSibling).toHaveTextContent(
      i18next.t("quotes.receipt.aboveScreenMid", { amount: formatters.price.format(7) }).replace(/\s/g, " "),
      { normalizeWhitespace: true },
    );
  });

  it("tells on the receipt a trade at the screen mid and one below it", async () => {
    const { push } = await streaming();

    push(quoteStream({ Status: "Accepted", TradeSide: "Sell", TradePrice: "3605", ScreenMidAtTrade: "3605" }));
    const label = await screen.findByText(i18next.t("quotes.receipt.againstScreenMid"));
    expect(label.nextElementSibling).toHaveTextContent(i18next.t("quotes.receipt.atScreenMid"));

    push(quoteStream({ Status: "Accepted", TradeSide: "Sell", TradePrice: "3600", ScreenMidAtTrade: "3605" }));
    await waitFor(() =>
      expect(screen.getByText(i18next.t("quotes.receipt.againstScreenMid")).nextElementSibling).toHaveTextContent(
        i18next.t("quotes.receipt.belowScreenMid", { amount: formatters.price.format(5) }).replace(/\s/g, " "),
        { normalizeWhitespace: true },
      ),
    );
  });

  it("lets the client hit or cancel only what the server allows, even on a streaming price", async () => {
    const { push } = await streaming();

    push(quoteStream({ Status: "Streaming", Actions: ["Cancel"] }));

    await waitFor(() =>
      expect(
        screen.getByRole("button", { name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }) }),
      ).toBeDisabled(),
    );
    expect(screen.getByRole("button", { name: i18next.t("quotes.cancel") })).toBeEnabled();

    push(quoteStream({ Status: "Streaming", Actions: ["Hit"] }));

    await waitFor(() => expect(screen.queryByRole("button", { name: i18next.t("quotes.cancel") })).toBeNull());
  });

  it("explains a cancellation that fails", async () => {
    const { client } = await streaming();
    client.cancel.mockRejectedValueOnce(new Error("HubException: gone"));

    fireEvent.click(screen.getByRole("button", { name: i18next.t("quotes.cancel") }));

    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("quotes.failed", { reason: "gone" }));
  });

  it("shows nothing to hit once the request is settled without a trade, and starts over on demand", async () => {
    const { push, client } = await streaming();
    client.accept.mockRejectedValueOnce(new Error("HubException: late"));
    fireEvent.click(
      screen.getByRole("button", { name: i18next.t("quotes.buy", { price: formatters.price.format(3_615) }) }),
    );
    await screen.findByRole("alert");

    push(quoteStream({ Status: "Accepted", TradeSide: "Buy", TradePrice: null }));

    expect(screen.queryByRole("status")).toBeNull();
    expect(screen.queryByRole("button", { name: i18next.t("quotes.cancel") })).toBeNull();
    expect(within(ticket()).getByText(i18next.t("quotes.status.Accepted"))).toHaveAttribute(
      "data-variant",
      "secondary",
    );

    fireEvent.click(screen.getByRole("button", { name: i18next.t("quotes.newRequest") }));

    expect(screen.queryByRole("alert")).toBeNull();
    expect(requestButton()).toBeInTheDocument();
  });

  it("names a rejection without a reason", async () => {
    await streaming({ Status: "Rejected", RejectionReason: null });

    expect(screen.getByRole("status").textContent).toBe(i18next.t("quotes.rejectedBecause", { reason: "" }));
    expect(screen.getByRole("status")).toHaveClass("quote-rejected");
  });

  it("names a trade with its side, quantity and price", async () => {
    await streaming({ Status: "Accepted", TradeSide: "Sell", TradePrice: "3590" });

    const traded = screen.getByRole("status");
    expect(traded).toHaveClass("quote-traded");
    expect(traded).toHaveTextContent(
      shown(
        i18next.t("quotes.traded", {
          side: i18next.t("quotes.side.Sell"),
          quantity: formatters.amount.format(10),
          price: formatters.price.format(3_590),
        }),
      ),
    );
  });

  it("names a strategy request by its legs and the strategy it is", async () => {
    await streaming({
      StrategyName: "Put spread",
      Legs: [
        { OptionId: "low", Strike: "55000", Right: "Put", Ratio: 1, Direction: "Sell", ExpiryDate: null },
        { OptionId: "high", Strike: "60000", Right: "Put", Ratio: 1, Direction: "Buy", ExpiryDate: null },
      ],
    });

    expect(within(ticket()).getByText(new RegExp(i18next.t("quotes.strategy.PutSpread")))).toHaveClass(
      "quote-ticket-title",
    );
  });

  it("names an unknown strategy as an option", async () => {
    await streaming({
      StrategyName: "Iron condor",
      Legs: [
        { OptionId: "low", Strike: "55000", Right: "Put", Ratio: 1, Direction: "Sell", ExpiryDate: null },
        { OptionId: "high", Strike: "60000", Right: "Put", Ratio: 1, Direction: "Buy", ExpiryDate: null },
      ],
    });

    expect(
      within(ticket()).getByText(new RegExp(`^BTC .* ${i18next.t("quotes.strategy.Option")} `)),
    ).toBeInTheDocument();
  });

  it("stops watching the request when the ticket leaves the desk", async () => {
    const { view, stopWatching } = await streaming();

    view.unmount();

    expect(stopWatching).toHaveBeenCalled();
  });

  it("shows the steps of the request, the live price being the current one", async () => {
    await streaming({});

    const steps = await screen.findByRole("list", { name: i18next.t("quotes.lifecycle.label") });
    expect(
      within(steps)
        .getAllByRole("listitem")
        .map((step) => step.firstChild?.textContent),
    ).toEqual([
      i18next.t("quotes.lifecycle.requested"),
      i18next.t("quotes.lifecycle.priced"),
      i18next.t("quotes.lifecycle.traded"),
    ]);
    expect(within(steps).getByText(i18next.t("quotes.lifecycle.priced")).parentElement).toHaveAttribute(
      "aria-current",
      "step",
    );
  });

  it("asks for the delta to be hedged when the client ticks it, and shows the hedge leg of the trade", async () => {
    const { client, push } = ticketFor();

    fireEvent.click(screen.getByRole("checkbox", { name: i18next.t("quotes.deltaHedge.choice") }));
    fireEvent.click(requestButton());

    await waitFor(() => expect(client.requestStream).toHaveBeenCalledWith(christmasPut, "1", true));
    await waitFor(() => expect(client.watchStream).toHaveBeenCalled());
    push(quoteStream({ HedgesDelta: true }));
    expect(await within(ticket()).findByText(i18next.t("quotes.deltaHedge.pending"))).toBeInTheDocument();
    push(
      quoteStream({
        HedgesDelta: true,
        Status: "Accepted",
        TradeSide: "Buy",
        TradePrice: "3615",
        DeltaHedge: { Side: "Buy", Units: "0.4", Price: "60000" },
      }),
    );
    const hedgeLine = await within(ticket()).findByText(
      new RegExp(`${i18next.t("quotes.deltaHedge.sides.Buy")} 0,4 BTC`),
    );
    expect(hedgeLine).toHaveClass("delta-hedge-line");
    expect(within(ticket()).queryByText(i18next.t("quotes.deltaHedge.pending"))).toBeNull();
  });

  it("asks for no hedge unless the client ticks it", async () => {
    const { client } = ticketFor();

    fireEvent.click(requestButton());

    await waitFor(() => expect(client.requestStream).toHaveBeenCalledWith(christmasPut, "1", false));
  });
});
