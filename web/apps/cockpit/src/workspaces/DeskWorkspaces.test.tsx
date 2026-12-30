import type { ChainFocus } from "@pricing/desk-kit/chains/chainFocus";
import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage, QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import type { WidgetKind } from "@pricing/desk-kit/workspaces/widgetKinds";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import type { PricingSheetView } from "../sheets/PricingSheetView";
import type { SheetRow } from "../sheets/pricingSheet";
import { DeskWorkspaces } from "./DeskWorkspaces";
import type { WidgetInAWindow } from "./widgetWindow";

const sheet = vi.hoisted(() => ({ current: null as null | Parameters<typeof PricingSheetView>[0] }));
vi.mock("../sheets/PricingSheetView", () => ({
  PricingSheetView: (props: Parameters<typeof PricingSheetView>[0]) => {
    sheet.current = props;
    return <p>the sheet</p>;
  },
}));
vi.mock("./SmileWidget", () => ({
  SmileWidget: ({ theme, board }: { theme: string; board: TraderBoard | null }) => (
    <p>{`smile in ${theme} of ${board?.UnderlyingSymbol} ${board?.ExpiryDate}`}</p>
  ),
}));
vi.mock("@pricing/desk-kit/chains/useOptionChainStream", () => ({
  useOptionChainStream: (selection: { underlyingSymbol: string; expiryDate: string } | null) => ({
    board: selection && {
      ...boardOf(),
      UnderlyingSymbol: selection.underlyingSymbol,
      ExpiryDate: selection.expiryDate,
    },
    status: "streaming",
  }),
}));
vi.mock("../analysis/RequestAnalysis", () => ({ RequestAnalysis: () => null }));
vi.mock("../quotes/DeskParentOrders", () => ({ DeskParentOrders: () => null }));

const boardOf = (): TraderBoard => {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      UnderlyingSymbol: "BTC",
      ExpiryDate: "2026-12-25",
      Composition: { OptionIds: ["call-60000", "put-60000"], IsCall: [true, false], Strikes: [60_000, 60_000] },
      values: { TheoreticalValue: [3_000, 2_900], TickSize: [5, 5], Delta: [0.5, -0.5], Vega: [5_000, 5_000] },
    }),
  );
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
};

const deskMessage = {
  IsHalted: false,
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "4000000", VegaPerVolatilityPoint: "1000" }],
  NetVegaPerVolatilityPoint: "1000",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "150000",
  WorstStressLoss: "0",
  MaximumStressLoss: "1000000",
  LargestExpiryVega: null,
  MaximumNetVegaPerExpiry: "150000",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100000",
  Hedges: null,
  AwaitedHedges: null,
  PresentTraders: null,
  SignsAs: null,
} as unknown as DeskQuotingMessage;

const etherRequest = quoteStream({
  RequestId: "ether",
  UnderlyingSymbol: "ETH",
  ExpiryDate: "2026-12-25",
  Status: "Streaming",
});

const listedExpiries = ["2026-12-25", "2027-01-29"];

async function workspaceOf(
  kinds: readonly WidgetKind[] | null,
  streams: QuoteStreamMessage[] = [etherRequest],
  alone: WidgetInAWindow | null = null,
) {
  vi.stubGlobal("fetch", async (address: string) =>
    Response.json(
      address.endsWith("/expiries")
        ? listedExpiries
        : address === "/bff/workspaces"
          ? kinds && {
              activeWorkspaceId: "desk",
              workspaces: [
                {
                  id: "desk",
                  name: "Desk",
                  widgets: kinds.map((kind, row) => ({ id: kind, kind, x: 0, y: row * 5, width: 12, height: 5 })),
                },
              ],
            }
          : [],
    ),
  );
  const client = {
    watchBlotter: (onViews: (views: QuoteStreamMessage[]) => void) => {
      onViews(streams);
      return () => {};
    },
    describeDesk: async () => deskMessage,
    describeAutoPricingRules: async () => ({ Rules: [], ClientTiers: [] }),
    describeHedgeOrders: async () => [],
  };
  const followChain = vi.fn();
  const onHedgesShown = vi.fn();
  const focus: { current: ChainFocus | null } = { current: null };
  const { unmount } = render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client as unknown as QuoteRequestClient}>
        <DeskWorkspaces
          chainOf={(shownFocus, shown) => {
            focus.current = shownFocus;
            return (
              <p>
                {shown
                  ? `the chain of ${shown.selection?.underlyingSymbol} ${shown.selection?.expiryDate}`
                  : "the chain"}
              </p>
            );
          }}
          board={boardOf()}
          underlyingSymbol="BTC"
          followChain={followChain}
          theme="night"
          widget={alone}
          onHedgesShown={onHedgesShown}
          isBelowTheRiskStrip
          otherWidgetOf={(kind) => <p>{`view ${kind}`}</p>}
        />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  await (alone === null ? screen.findByRole("tab") : screen.findByRole("region"));
  await act(async () => {});
  return { followChain, onHedgesShown, focus, unmount };
}

const widget = async (kind: WidgetKind) => {
  const [frame] = await screen.findAllByRole("region", { name: i18next.t(`workspaces.widgets.${kind}`) });
  return frame as HTMLElement;
};
const addToTheSheet = () => screen.queryByRole("button", { name: i18next.t("station.addToTheSheet") });

describe("workspaces of a trader", () => {
  beforeEach(() => {
    sheet.current = null;
    window.localStorage.clear();
  });

  it("offers every block of the station and the views of the desk", async () => {
    await workspaceOf([]);

    const offered = within(screen.getByRole("combobox", { name: i18next.t("workspaces.addWidget") })).getAllByRole(
      "option",
    );

    expect(offered.slice(1).map((option) => (option as HTMLOptionElement).value)).toEqual([
      "openRequests",
      "ticket",
      "chain",
      "smile",
      "sheets",
      "underlyingPositions",
      "greeks",
      "nearExpiries",
      "result",
      "hedges",
      "risk",
      "alerts",
      "quoteRequests",
      "positions",
      "markets",
    ]);
  });

  it("starts from the station, and adds a copy of it on demand", async () => {
    await workspaceOf(null);
    const names = () =>
      screen.getAllByRole("button", { name: /^Disposer / }).map((button) => button.getAttribute("aria-label"));
    const blocks = ["openRequests", "chain", "underlyingPositions", "hedges", "ticket"].map((kind) =>
      i18next.t("workspaces.arrange", { widget: i18next.t(`workspaces.widgets.${kind}`) }),
    );
    expect(names()).toEqual(blocks);

    startFrom(i18next.t("station.copyName"));

    expect(screen.getByRole("tab", { name: i18next.t("station.copyName") })).toHaveAttribute("aria-selected", "true");
    expect(names()).toEqual(blocks);
  });

  it("shows the request in the ticket and on the chain, as the station does", async () => {
    const { followChain, focus } = await workspaceOf(["openRequests", "ticket", "chain"]);

    expect(within(await widget("openRequests")).getByRole("button", { current: true })).toBeInTheDocument();
    expect((await widget("ticket")).querySelector(".request-detail")).not.toBeNull();
    expect(followChain).toHaveBeenCalledWith({ underlyingSymbol: "ETH", expiryDate: "2026-12-25" });
    expect(focus.current?.options[0]?.underlyingSymbol).toBe("ETH");
  });

  it("prices the option chosen on the chain in the ticket, and adds it to the sheet beside it", async () => {
    const { focus } = await workspaceOf(["ticket", "chain", "sheets"], []);

    act(() =>
      focus.current?.onChooseOption({
        underlyingSymbol: "BTC",
        expiryDate: "2026-12-25",
        strike: 60_000,
        side: "put",
      }),
    );
    fireEvent.click(addToTheSheet() as HTMLElement);

    expect(sheet.current?.isUnderTheChain).toBe(true);
    expect(sheet.current?.rowsToAdd).toMatchObject([{ underlyingSymbol: "BTC", strike: "60000", right: "Put" }]);

    act(() => sheet.current?.onAdded?.());
    expect(sheet.current?.rowsToAdd).toEqual([]);

    act(() => sheet.current?.onCalculate(sheetRows));
    expect(focus.current?.options).toHaveLength(2);
  });

  it("does not offer the sheet from a ticket without one", async () => {
    await workspaceOf(["ticket"], []);

    await waitFor(() => expect(screen.getByText(i18next.t("station.nothingIsSent"))).toBeInTheDocument());
    expect(addToTheSheet()).toBeNull();
  });

  it("leaves the chain where the trader put it when no block follows the requests", async () => {
    const { followChain, focus, onHedgesShown } = await workspaceOf([
      "chain",
      "sheets",
      "smile",
      "positions",
      "markets",
    ]);

    expect(followChain).not.toHaveBeenCalled();
    expect(focus.current).toBeNull();
    expect(onHedgesShown).toHaveBeenLastCalledWith(false);
    expect(sheet.current?.isUnderTheChain).toBeUndefined();
    for (const shown of [/^smile in night of BTC/, "view positions", "view markets"]) {
      expect(screen.getByText(shown)).toBeInTheDocument();
    }
    expect(fireEvent.keyDown(document, { key: "h" })).toBe(true);
  });

  it("keeps the table of requests with its detail, unless a ticket already shows the request", async () => {
    const { followChain, unmount } = await workspaceOf(["quoteRequests"]);
    expect((await widget("quoteRequests")).querySelector(".request-detail")).not.toBeNull();
    expect(followChain).not.toHaveBeenCalled();
    expect(fireEvent.keyDown(document, { key: "h" })).toBe(false);
    unmount();

    await workspaceOf(["quoteRequests", "ticket"]);
    expect((await widget("quoteRequests")).querySelector(".request-detail")).toBeNull();
    expect((await widget("ticket")).querySelector(".request-detail")).not.toBeNull();
  });

  it("shows the positions, the hedges, the risk and the alerts, and says the hedges are in the view", async () => {
    const { onHedgesShown, unmount } = await workspaceOf(["underlyingPositions", "greeks", "hedges", "risk", "alerts"]);

    expect(
      await within(await widget("underlyingPositions")).findByText(
        i18next.t("station.noPosition", { underlying: "BTC" }),
      ),
    ).toBeInTheDocument();
    expect(
      await within(await widget("greeks")).findByText(i18next.t("station.noPosition", { underlying: "BTC" })),
    ).toBeInTheDocument();
    expect((await widget("hedges")).querySelector(".underlying-hedges")).not.toBeNull();
    expect(within(await widget("risk")).getAllByRole("meter").length).toBeGreaterThan(0);
    expect(within(await widget("risk")).getByRole("region", { name: i18next.t("blotter.exposure") })).toHaveTextContent(
      "BTC",
    );
    expect(within(await widget("alerts")).getByText(i18next.t("personalAlerts.none"))).toBeInTheDocument();
    expect(onHedgesShown).toHaveBeenLastCalledWith(true);
    expect(fireEvent.keyDown(document, { key: "h" })).toBe(false);

    unmount();
    expect(onHedgesShown).toHaveBeenLastCalledWith(false);
  });

  const startFrom = (model: string) =>
    fireEvent.change(screen.getByRole("combobox", { name: i18next.t("workspaces.startFrom") }), {
      target: { value: model },
    });

  it("starts a workspace from a ready-made one and keeps those already saved", async () => {
    await workspaceOf(["risk"]);

    startFrom(i18next.t("workspaceModels.volatility"));

    expect(screen.getAllByRole("tab").map((tab) => tab.textContent)).toEqual(["Desk", "Volatilité"]);
    expect(await screen.findAllByText(/^smile in night of BTC 2026-12-25/)).toHaveLength(2);
    expect(screen.getByText("the chain of BTC 2026-12-25")).toBeInTheDocument();
  });

  const followedBy = async (kind: WidgetKind) =>
    within(await widget(kind)).getByRole("combobox", {
      name: i18next.t("workspaceGroups.label", { widget: i18next.t(`workspaces.widgets.${kind}`) }),
    });
  const link = async (kind: WidgetKind, group: string) =>
    fireEvent.change(await followedBy(kind), { target: { value: group } });
  const chooseExpiry = async (kind: WidgetKind, day: RegExp) =>
    fireEvent.click(await within(await widget(kind)).findByRole("radio", { name: day }));

  it("shows the same chain in the widgets of one colour and leaves the others on the screen", async () => {
    const { followChain } = await workspaceOf(["chain", "smile", "greeks"]);
    await link("chain", "blue");
    await link("smile", "blue");

    await chooseExpiry("chain", /29/);

    expect(within(await widget("chain")).getByText("the chain of BTC 2027-01-29")).toBeInTheDocument();
    expect(within(await widget("smile")).getByText(/of BTC 2027-01-29/)).toBeInTheDocument();
    expect(within(await widget("greeks")).queryByRole("radio")).toBeNull();
    expect(await followedBy("smile")).toHaveValue("blue");
    expect(await followedBy("greeks")).toHaveValue("");
    expect(followChain).not.toHaveBeenCalled();

    await link("chain", "");
    expect(within(await widget("chain")).getByText("the chain")).toBeInTheDocument();
  });

  it("prices the option clicked on a linked chain in the ticket, which then follows that chain", async () => {
    const { followChain, focus } = await workspaceOf(["chain", "ticket"], []);
    await link("chain", "violet");
    await chooseExpiry("chain", /29/);
    followChain.mockClear();

    act(() =>
      focus.current?.onChooseOption({
        underlyingSymbol: "BTC",
        expiryDate: "2027-01-29",
        strike: 60_000,
        side: "put",
      }),
    );

    expect(followChain).toHaveBeenCalledWith({ underlyingSymbol: "BTC", expiryDate: "2027-01-29" });
  });

  const openInAWindow = (kind: WidgetKind) =>
    screen.queryByRole("button", {
      name: i18next.t("panelWindow.open", { view: i18next.t(`workspaces.widgets.${kind}`) }),
    });

  it("opens a widget in its own window on the chain it follows, except what is read beside another", async () => {
    const opened = vi.spyOn(window, "open").mockReturnValue({ focus: () => {} } as Window);
    await workspaceOf(["chain", "smile", "risk", "ticket", "openRequests"], []);
    await link("smile", "blue");

    for (const kind of ["chain", "smile"] as const) {
      fireEvent.click(openInAWindow(kind) as HTMLElement);
    }

    expect(opened.mock.calls.map(([path]) => path)).toEqual([
      "/panel/widget/desk/chain/screen/BTC/2026-12-25",
      "/panel/widget/desk/smile/blue",
    ]);
    expect(openInAWindow("risk")).toBeInTheDocument();
    expect(openInAWindow("ticket")).toBeNull();
    expect(openInAWindow("openRequests")).toBeNull();
    opened.mockRestore();
  });

  it("shows one widget alone in its window, and its colour still moves with its workspace", async () => {
    await workspaceOf(["chain"], [], { workspaceId: "desk", kind: "smile", group: "blue" });

    expect(screen.queryByRole("tab")).toBeNull();
    expect(screen.queryByText("the chain")).toBeNull();
    await chooseExpiry("smile", /29/);

    expect(within(await widget("smile")).getByText(/of BTC 2027-01-29/)).toBeInTheDocument();
  });

  it("shows a widget alone on the chain of its window when it has no colour", async () => {
    await workspaceOf(["chain"], [], { workspaceId: "desk", kind: "chain", group: null });

    expect(within(await widget("chain")).getByText("the chain")).toBeInTheDocument();
  });

  it("says that the workspace of a colour is gone", async () => {
    await workspaceOf(["chain"], [], { workspaceId: "gone", kind: "smile", group: "blue" });

    expect(await screen.findByText(i18next.t("workspaceGroups.deleted"))).toBeInTheDocument();
  });

  it("offers no colour on a widget that follows no single chain", async () => {
    await workspaceOf(["risk", "alerts"]);

    for (const kind of ["risk", "alerts"] as const) {
      const label = i18next.t("workspaceGroups.label", { widget: i18next.t(`workspaces.widgets.${kind}`) });
      expect(within(await widget(kind)).queryByRole("combobox", { name: label })).toBeNull();
    }
  });
});

const sheetRows: SheetRow[] = [
  {
    id: "one",
    underlyingSymbol: "BTC",
    expiryDate: "2026-12-25",
    strike: "60000",
    right: "Call",
    quantity: "1",
    volatility: "",
  },
  {
    id: "two",
    underlyingSymbol: "BTC",
    expiryDate: "2026-12-25",
    strike: "60000",
    right: "Put",
    quantity: "-1",
    volatility: "",
  },
] as SheetRow[];
