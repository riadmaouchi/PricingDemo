import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import type {
  HedgeCostMessage,
  HedgeOrderMessage,
  VenueHealthMessage,
} from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen } from "@testing-library/react";
import { HedgeOfTheTrade } from "./HedgeOfTheTrade";
import { hedgeOrderOf } from "./hedgeOrderMessages.testkit";

const tradeWithDelta = (deskDollarDeltaIfClientBuys: string) =>
  quoteStream({
    UnderlyingSymbol: "BTC",
    Status: "Accepted",
    TradeSide: "Buy",
    TradePrice: "1200",
    DeskPricing: {
      VolatilityShift: 0,
      PricedWith: [],
      DeskDollarDeltaIfClientBuys: deskDollarDeltaIfClientBuys,
      DeskVegaIfClientBuys: "-300",
    },
  });

const sold = tradeWithDelta("-100000");

const holding = (dollarDelta: string) =>
  ({
    Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: dollarDelta, VegaPerVolatilityPoint: "0" }],
  }) as DeskQuotingMessage;

const bitcoinAt = (price: number) => [
  { Venue: "deribit", SpotPrice: price, IsSpotFresh: true } as unknown as VenueHealthMessage,
];

type Shown = {
  stream?: typeof sold;
  desk?: DeskQuotingMessage | null;
  spots?: VenueHealthMessage[];
  orders?: HedgeOrderMessage[];
  estimate?: () => Promise<HedgeCostMessage>;
};

function show({
  stream = sold,
  desk = holding("-500000"),
  spots = bitcoinAt(50_000),
  orders = [],
  estimate = async () => ({ AtOnce: 120.4, OverTime: 35.2 }),
}: Shown = {}) {
  const client = {
    describeHedgeOrders: vi.fn(async () => orders),
    estimateHedgeCost: vi.fn(estimate),
    hedge: vi.fn(async (underlyingSymbol: string, side: string, units: string) => ({
      IsExecuted: true,
      Refusal: null,
      Hedge: {
        UnderlyingSymbol: underlyingSymbol,
        Side: side,
        Units: units,
        Price: "50000",
        Venue: "kraken",
        Shares: [],
      },
    })),
  };
  const onHedged = vi.fn();
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client as unknown as QuoteRequestClient}>
        <HedgeOfTheTrade stream={stream} desk={desk} onHedged={onHedged} readVenueHealth={async () => spots} />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return { client, onHedged };
}

describe("HedgeOfTheTrade", () => {
  it("proposes the hedge of the delta the trade brought, with its cost at once and over time", async () => {
    const { client } = show();

    expect(await screen.findByText("coûte environ 120 $")).toBeInTheDocument();
    expect(screen.getByText("environ 35 $ sur 30 min")).toBeInTheDocument();
    expect(screen.getByText(/^Acheter 2(,0+)? BTC/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Couvrir dans le temps" })).toBeEnabled();
    expect(client.estimateHedgeCost).toHaveBeenCalledWith("BTC", "Buy", "2", 30);
  });

  it("hedges in one click, then tells the trade is hedged instead of proposing it again", async () => {
    const { client, onHedged } = show();

    fireEvent.click(await screen.findByRole("button", { name: "Couvrir" }));

    expect(await screen.findByText(/est couvert/)).toBeInTheDocument();
    expect(client.hedge).toHaveBeenCalledExactlyOnceWith("BTC", "Buy", "2");
    expect(onHedged).toHaveBeenCalledOnce();
    expect(screen.queryByRole("button", { name: "Couvrir" })).toBeNull();
  });

  it("tells the trade is hedged when a hedge order already works on that delta", async () => {
    show({
      desk: holding("-100000"),
      orders: [hedgeOrderOf({ UnderlyingSymbol: "BTC", Side: "Buy", Units: "2", Filled: "0", State: "Working" })],
    });

    expect(await screen.findByText(/est couvert/)).toBeInTheDocument();
  });

  it("says when the cost is not known, whether the books fall short or the engine does not answer", async () => {
    show({ estimate: async () => ({ AtOnce: null, OverTime: 40 }) });
    expect(await screen.findByText("coût inconnu, carnets insuffisants")).toBeInTheDocument();
    expect(screen.getByText("environ 40 $ sur 30 min")).toBeInTheDocument();
  });

  it("still lets the trader hedge when no cost could be read", async () => {
    show({ estimate: async () => Promise.reject(new Error("no answer")) });

    expect(await screen.findAllByText("coût inconnu, carnets insuffisants")).toHaveLength(2);
    expect(screen.getByRole("button", { name: "Couvrir" })).toBeEnabled();
  });

  it("waits for the price of the underlying", async () => {
    show({ spots: [] });

    expect(await screen.findByText("En attente du prix du sous-jacent")).toBeInTheDocument();
    expect(screen.queryByRole("button")).toBeNull();
  });

  it.each([
    ["an open request", { stream: { ...sold, Status: "Streaming", TradeSide: null } }],
    ["a desk that has not answered", { desk: null }],
    ["a trade without a delta", { stream: tradeWithDelta("-99") }],
  ] as [string, Shown][])("shows nothing for %s", (_, shown) => {
    const { client } = show(shown);

    expect(screen.queryByRole("region")).toBeNull();
    expect(client.describeHedgeOrders).not.toHaveBeenCalled();
  });
});
