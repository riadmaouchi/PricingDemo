import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import i18next from "i18next";
import type { ReactNode } from "react";
import { App } from "./App";
import type { StationMarket } from "./shell/DeskShell";
import {
  loadTheLazyViewsOfTheShell,
  longestFirstLoadInMilliseconds,
  screenSettled,
} from "./shell/lazyShellViews.testkit";

vi.mock("@pricing/desk-kit/chains/useOptionChainStream", () => ({
  useOptionChainStream: () => ({ board: null, status: "connecting" }),
}));
vi.mock("./chains/OptionChainBoard", () => ({
  OptionChainBoard: ({
    pricingParametersOf,
    focus,
    canRequestPrices,
  }: {
    pricingParametersOf: (symbol: string, expiry: string) => ReactNode;
    focus: object | null;
    canRequestPrices: boolean;
  }) => (
    <>
      {pricingParametersOf("BTC", "2027-03-26")}
      <p>{`chain in the station: ${focus !== null}, prices requested from it: ${canRequestPrices}`}</p>
    </>
  ),
}));
vi.mock("./chains/PricingParametersPanel", () => ({
  PricingParametersPanel: ({ underlyingSymbol, expiryDate }: Record<string, string>) => (
    <p>{`parameters of ${underlyingSymbol} ${expiryDate}`}</p>
  ),
}));
vi.mock("./positions/DeskPositions", () => ({ DeskPositions: () => <p>positions</p> }));
vi.mock("./instruments/InstrumentsBrowser", () => ({ InstrumentsBrowser: () => <p>instruments</p> }));
vi.mock("./parameters/ParametersAndMarksView", () => ({ ParametersAndMarksView: () => <p>parameters</p> }));
vi.mock("./sheets/PricingSheetView", () => ({ PricingSheetView: () => <p>sheets</p> }));
vi.mock("./news/MarketNewsView", () => ({
  MarketNewsView: ({ underlyingSymbol }: Record<string, string>) => <p>{`news of ${underlyingSymbol}`}</p>,
}));
vi.mock("./tokens/TokenLedgerView", () => ({ TokenLedgerView: () => <p>tokens</p> }));
vi.mock("./markets/SourcedMarketsView", () => ({ SourcedMarketsView: () => <p>markets</p> }));
vi.mock("./quotes/DeskParentOrders", () => ({ DeskParentOrders: () => <p>parent orders</p> }));
vi.mock("./quotes/QuoteBlotter", () => ({ QuoteBlotter: () => <p>blotter</p> }));
vi.mock("./analysis/RequestAnalysis", () => ({ RequestAnalysis: () => <p>analysis</p> }));
vi.mock("./quotes/RiskStrip", () => ({
  RiskStrip: ({ leavesHedgesToTheStation }: { leavesHedgesToTheStation: boolean }) => (
    <p>{leavesHedgesToTheStation ? "risk strip without hedges" : "risk strip"}</p>
  ),
}));
vi.mock("./station/TradingStation", () => ({
  TradingStation: ({ chainOf, underlyingSymbol }: StationMarket) => (
    <section aria-label={`station of ${underlyingSymbol}`}>
      {chainOf({ options: [], onChooseOption: () => {} })}
    </section>
  ),
}));
vi.mock("./news/NextEventBanner", () => ({ NextEventBanner: () => <p>next event</p> }));
vi.mock("./shell/PanelWindowCompanion", () => ({
  PanelWindowCompanion: ({ reportsPresence }: { reportsPresence: boolean }) => (
    <p>{reportsPresence ? "presence reported" : "presence not reported"}</p>
  ),
}));

async function cockpit(path: string, deskRoles: string[]) {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (address: string) =>
      Response.json(address === "/bff/user" ? { subject: "ada", displayName: "Ada", deskRoles } : []),
    ),
  );
  window.localStorage.clear();
  window.history.replaceState(null, "", path);
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <App />
    </QueryClientProvider>,
  );
  await screenSettled();
}

const navigation = () => screen.queryByRole("navigation", { name: i18next.t("topBar.navigation") });

describe("cockpit", () => {
  beforeAll(async () => {
    await Promise.all([
      loadTheLazyViewsOfTheShell(),
      import("./markets/SourcedMarketsView"),
      import("./analysis/RequestAnalysis"),
      import("./chains/PricingParametersPanel"),
      import("./instruments/InstrumentsBrowser"),
      import("./news/MarketNewsView"),
      import("./news/NextEventBanner"),
      import("./operations/OperationsView"),
      import("./parameters/ParametersAndMarksView"),
      import("./positions/DeskPositions"),
      import("./quotes/DeskParentOrders"),
      import("./quotes/QuoteBlotter"),
      import("./quotes/RiskStrip"),
      import("./sheets/PricingSheetView"),
      import("./shell/PanelWindowCompanion"),
      import("./station/TradingStation"),
      import("./tokens/TokenLedgerView"),
    ]);
  }, longestFirstLoadInMilliseconds);
  afterEach(() => {
    vi.unstubAllGlobals();
    window.history.replaceState(null, "", "/");
  });

  it.each([
    ["/positions", "positions"],
    ["/sheets", "sheets"],
    ["/parameters", "parameters"],
    ["/tokens", "tokens"],
    ["/news", "news of BTC"],
    ["/markets", "markets"],
    ["/referential", "instruments"],
    ["/chain/BTC/2027-03-26", "parameters of BTC 2027-03-26"],
  ])("shows at %s its own view, under the risk of the desk", async (path, shown) => {
    await cockpit(path, ["trader"]);

    expect(await screen.findByText(shown)).toBeInTheDocument();
    expect(await screen.findByText("risk strip")).toBeInTheDocument();
    expect(screen.getByText("next event")).toBeInTheDocument();
    expect(navigation()).toBeInTheDocument();
  });

  it("opens the operations on the past changes of the settings", async () => {
    await cockpit("/operations", ["trader"]);

    expect(await screen.findByRole("radio", { name: i18next.t("operations.history.title") })).toBeChecked();
    expect(await screen.findByText("risk strip")).toBeInTheDocument();
  });

  it("gives the station its chain, with the hedges left to its book and no request to oneself", async () => {
    await cockpit("/station", ["trader", "client"]);

    const station = await screen.findByRole("region", { name: "station of BTC" });
    expect(station).toHaveTextContent("chain in the station: true, prices requested from it: false");
    expect(await screen.findByText("risk strip without hedges")).toBeInTheDocument();
    expect(screen.queryByText("risk strip")).toBeNull();
  });

  it("lets a trader who is a client too request a price from the chain of its own view", async () => {
    await cockpit("/chain/BTC/2027-03-26", ["trader", "client"]);

    expect(await screen.findByText("chain in the station: false, prices requested from it: true")).toBeInTheDocument();
  });

  it("opens on the requests of the clients for a trader", async () => {
    await cockpit("/", ["trader"]);

    expect(await screen.findByText("blotter")).toBeInTheDocument();
    expect(screen.getByText("parent orders")).toBeInTheDocument();
    expect(await screen.findByText("analysis")).toBeInTheDocument();
    expect(window.location.pathname).toBe("/requests");
  });

  it("opens on the chain for a reader who makes no price, without the risk nor the views of the traders", async () => {
    await cockpit("/", ["client"]);

    expect(await screen.findByText("parameters of BTC 2027-03-26")).toBeInTheDocument();
    expect(window.location.pathname).toMatch(/^\/chain/);
    expect(screen.queryByText("risk strip")).toBeNull();
    expect(screen.queryByRole("radio", { name: i18next.t("deskViews.positions") })).toBeNull();
    expect(screen.getByRole("radio", { name: i18next.t("deskViews.markets") })).toBeInTheDocument();
  });

  it("shows at a panel address the view alone and reports its trader, not the risk strip", async () => {
    await cockpit("/panel/positions", ["trader"]);

    expect(await screen.findByText("positions")).toBeInTheDocument();
    expect(await screen.findByText("presence reported")).toBeInTheDocument();
    expect(screen.queryByText("risk strip")).toBeNull();
    expect(navigation()).toBeNull();
    expect(window.location.pathname).toBe("/panel/positions");
  });

  it("reports no trader from the panel of a reader who makes no price", async () => {
    await cockpit("/panel/markets", ["client"]);

    expect(await screen.findByText("markets")).toBeInTheDocument();
    expect(await screen.findByText("presence not reported")).toBeInTheDocument();
  });
});
