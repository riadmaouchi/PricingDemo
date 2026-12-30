import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import type { TradeRiskMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { RequestExposure } from "./RequestExposure";

const desk: DeskQuotingMessage = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  HaltedBy: null,
  Reason: null,
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-4000000", VegaPerVolatilityPoint: "-1000" }],
  NetVegaPerVolatilityPoint: "-1000",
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

const priced = quoteStream({
  UnderlyingSymbol: "BTC",
  DeskPricing: {
    VolatilityShift: 0,
    PricedWith: [],
    DeskDollarDeltaIfClientBuys: "-1500000",
    DeskVegaIfClientBuys: "-300",
  },
});

const before = { WorstLoss: 1_000_000, ResultOfAMoveOnceHedged: -5_000 };

const risk: TradeRiskMessage = {
  IfClientBuys: {
    Before: before,
    After: { WorstLoss: 6_000_000, ResultOfAMoveOnceHedged: -9_000 },
    IsEstimated: false,
    Refusal: "NetDeltaTooLarge",
  },
  IfClientSells: {
    Before: before,
    After: { WorstLoss: 500_000, ResultOfAMoveOnceHedged: -1_000 },
    IsEstimated: false,
    Refusal: null,
  },
};

function show(
  stream = priced,
  shownDesk: DeskQuotingMessage | null = desk,
  describeTradeRisk: (requestId: string) => Promise<TradeRiskMessage | null> = async () => risk,
) {
  const read = vi.fn(describeTradeRisk);
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={{ describeTradeRisk: read } as unknown as QuoteRequestClient}>
        <RequestExposure stream={stream} desk={shownDesk} />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return read;
}

const figuresOf = (name: string) =>
  within(screen.getByRole("row", { name: new RegExp(name) }))
    .getAllByRole("cell")
    .map((cell) => cell.textContent?.replace(/\s/g, " "));

describe("RequestExposure", () => {
  it("shows the book now and after each side of the client, with the share of a limit that comes close", async () => {
    const read = show();

    expect(await screen.findByText("augmente")).toBeInTheDocument();
    expect(read).toHaveBeenCalledWith(priced.RequestId);
    expect(figuresOf("Delta ")).toEqual(["-4 M80 % de la limite", "-5,5 M110 % de la limite", "-2,5 M"]);
    expect(figuresOf("Vega")).toEqual(["-1 k", "-1,3 k", "-700"]);
    expect(figuresOf("Gamma")).toEqual(["-5 k", "-9 k", "-1 k"]);
    expect(figuresOf("Pire perte")).toEqual(["1 M", "6 M120 % de la limite", "500 k"]);
    expect(figuresOf("Mon risque")).toEqual(["augmente", "réduit"]);
  });

  it("warns that the desk would refuse the trade, on the side it would refuse only", async () => {
    show();

    expect(await screen.findByText(/S'il achète, le trade sera refusé/)).toHaveTextContent(
      i18next.t("quotes.rejection.NetDeltaTooLarge"),
    );
    expect(screen.queryByText(/S'il vend, le trade sera refusé/)).toBeNull();
    expect(screen.queryByText(i18next.t("riskStrip.estimatedRisk"))).toBeNull();
  });

  it("says when the loss is an estimate", async () => {
    show(priced, desk, async () => ({ ...risk, IfClientSells: { ...risk.IfClientSells, IsEstimated: true } }));

    expect(await screen.findByText(i18next.t("riskStrip.estimatedRisk"))).toBeInTheDocument();
  });

  it("keeps the greeks when the risk of the trade cannot be read", async () => {
    const read = show(priced, desk, async () => {
      throw new Error("no answer");
    });

    await vi.waitFor(() => expect(read).toHaveBeenCalled());
    expect(figuresOf("Vega")).toEqual(["-1 k", "-1,3 k", "-700"]);
    expect(figuresOf("Pire perte")).toEqual(["—", "—", "—"]);
    expect(figuresOf("Mon risque")).toEqual(["—", "—"]);
  });

  it("shows and reads nothing without the desk status, before the request is valued or once it is settled", () => {
    show(priced, null);
    const reads = [show(quoteStream({ DeskPricing: null })), show({ ...priced, Status: "Cancelled" })];

    expect(screen.queryByRole("region")).toBeNull();
    for (const read of reads) {
      expect(read).not.toHaveBeenCalled();
    }
  });
});
