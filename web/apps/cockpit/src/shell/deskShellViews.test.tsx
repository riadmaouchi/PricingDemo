import type { DesktopAgent } from "@finos/fdc3-standard";
import type { SignedInTrader } from "@pricing/desk-kit/session/useSignedInTrader";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import type { ReactNode } from "react";
import { Router } from "wouter";
import { memoryLocation } from "wouter/memory-location";
import { DeskShell, deskViewStorageKey } from "./DeskShell";
import { loadTheLazyViewsOfTheShell, longestFirstLoadInMilliseconds, screenSettled } from "./lazyShellViews.testkit";
import { allDeskViews, type DeskView } from "./TopBar";

const doubles = vi.hoisted(() => ({
  assistant: null as object | null,
  signOut: vi.fn(async () => {}),
  streamed: vi.fn(),
}));

vi.mock("@pricing/desk-kit/session/signOut", () => ({ signOut: doubles.signOut }));
vi.mock("../assistant/useAssistantStatus", () => ({
  useAssistantStatus: (isWanted: boolean) => (isWanted ? doubles.assistant : null),
}));
vi.mock("../news/MarketNewsView", () => ({
  MarketNewsView: ({ underlyingSymbol }: { underlyingSymbol: string }) => <p>{`news of ${underlyingSymbol}`}</p>,
}));
vi.mock("../assistant/DeskAssistant", () => ({ DeskAssistant: () => <p>assistant</p> }));
vi.mock("@pricing/desk-kit/chains/useOptionChainStream", () => ({
  useOptionChainStream: (selection: object | null) => {
    doubles.streamed(selection);
    return { board: { UnderlyingSymbol: "BTC" }, status: "live" };
  },
}));
vi.mock("@pricing/desk-kit/chains/ExpiryStrip", () => ({
  ExpiryStrip: ({
    onSelect,
    onNearestExpiry,
  }: {
    onSelect: (expiry: string) => void;
    onNearestExpiry: (expiry: string) => void;
  }) => (
    <>
      <button type="button" onClick={() => onSelect("2027-06-25")}>
        choose an expiry
      </button>
      <button type="button" onClick={() => onNearestExpiry("2027-01-01")}>
        nearest expiry
      </button>
    </>
  ),
}));
vi.mock("../chains/OptionChainBoard", () => ({
  OptionChainBoard: ({
    besideTheChain,
    onToggleFavourite,
    isFavourite,
    pricingParametersOf,
    canRequestPrices,
  }: Record<string, never>) => (
    <section aria-label="chain board">
      {canRequestPrices && <p>asks for prices</p>}
      {besideTheChain as ReactNode}
      <button type="button" aria-pressed={isFavourite} onClick={onToggleFavourite}>
        favourite
      </button>
      {(pricingParametersOf as undefined | ((underlying: string, expiry: string) => ReactNode))?.("BTC", "2027-03-26")}
    </section>
  ),
}));
vi.mock("./StatusBar", () => ({
  StatusBar: ({
    status,
    board,
    onOpenMarkets,
  }: {
    status: string;
    board: object | null;
    onOpenMarkets: () => void;
  }) => (
    <button type="button" onClick={onOpenMarkets}>{`status ${status} ${board ? "with" : "without"} a chain`}</button>
  ),
}));
vi.mock("./ChainWorkspace", () => ({
  ChainWorkspace: ({
    board,
    side,
    sidePanelPercent,
    onSidePanelPercent,
  }: {
    board: ReactNode;
    side: ReactNode;
    sidePanelPercent: number;
    onSidePanelPercent: (percent: number) => void;
  }) => (
    <>
      {board}
      <aside>{side}</aside>
      <button type="button" onClick={() => onSidePanelPercent(55)}>{`side panel at ${sidePanelPercent} %`}</button>
    </>
  ),
}));
vi.mock("./CommandPalette", () => ({
  CommandPalette: ({
    availableViews,
    onShowShortcuts,
    onSignOut,
  }: {
    availableViews: readonly DeskView[];
    onShowShortcuts: () => void;
    onSignOut: () => void;
  }) => (
    <div role="dialog" aria-label={`palette of ${availableViews.join(" ")}`}>
      <button type="button" onClick={onShowShortcuts}>
        shortcuts
      </button>
      <button type="button" onClick={onSignOut}>
        leave
      </button>
    </div>
  ),
}));

const trader: SignedInTrader = { subject: "ada", displayName: "Ada", deskRoles: ["trader"], offersAssistant: true };
const client: SignedInTrader = { subject: "bob", displayName: "Bob", deskRoles: ["client"] };
const traderAskingForPrices: SignedInTrader = { ...trader, deskRoles: ["trader", "client"] };
const etherChain = { underlyingSymbol: "ETH", expiryDate: "2027-03-26" };

type Shown = {
  user?: SignedInTrader | null;
  layout?: object;
  isPanelWindow?: boolean;
  views?: readonly DeskView[];
  firstViewOf?: () => DeskView;
};

async function desk(
  path: string,
  { user = trader, layout = {}, isPanelWindow, views = allDeskViews, firstViewOf }: Shown = {},
) {
  const saved: object[] = [];
  vi.stubGlobal(
    "fetch",
    vi.fn(async (address: string, init?: RequestInit) => {
      if (address === "/bff/user") {
        return user === null ? new Response(null, { status: 401 }) : Response.json(user);
      }
      if (address === "/bff/desk-layout") {
        if (init?.method === "PUT") {
          saved.push(JSON.parse(String(init.body)));
          return new Response(null, { status: 204 });
        }
        return Response.json(layout);
      }
      return Response.json([]);
    }),
  );
  const location = memoryLocation({ path, record: true });
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <Router hook={location.hook}>
        <DeskShell
          availableViewsOf={() => views}
          fullWidthViewOf={(view, _board, underlyingSymbol, openChain) => (
            <button type="button" onClick={() => openChain(etherChain)}>{`view ${view} on ${underlyingSymbol}`}</button>
          )}
          pricingParametersOf={(underlyingSymbol, expiryDate) => (
            <p>{`parameters ${underlyingSymbol} ${expiryDate}`}</p>
          )}
          stationOf={({ chainOf, underlyingSymbol }) => (
            <>
              <p>{`station on ${underlyingSymbol}`}</p>
              {chainOf({ options: [], onChooseOption: () => {} })}
            </>
          )}
          workspacesOf={({ chainOf, underlyingSymbol, theme, widget, onHedgesShown }) => (
            <section aria-label={`workspaces on ${underlyingSymbol} in ${theme}`}>
              <p>{widget ? `only ${widget.kind} in ${widget.group ?? "no colour"}` : "every widget"}</p>
              {chainOf(null)}
              <button type="button" onClick={() => onHedgesShown(true)}>
                show the hedges
              </button>
            </section>
          )}
          riskStripOf={(_user, hedgesAreInTheView) => (
            <p>{`strip ${hedgesAreInTheView ? "without" : "with"} hedges`}</p>
          )}
          {...(isPanelWindow === undefined ? {} : { isPanelWindow })}
          {...(firstViewOf ? { firstViewOf } : {})}
        />
      </Router>
    </QueryClientProvider>,
  );
  await screenSettled();
  return { saved, shownAt: () => location.history?.at(-1) };
}

const chainBoard = () => screen.findByRole("region", { name: "chain board" });
const sidePanelPicker = () => screen.queryByRole("combobox", { name: i18next.t("panels.sidePanel") });
const navigation = () => screen.queryByRole("navigation", { name: i18next.t("topBar.navigation") });

describe("views of the desk shell", () => {
  beforeAll(loadTheLazyViewsOfTheShell, longestFirstLoadInMilliseconds);
  beforeEach(() => {
    window.localStorage.clear();
    doubles.assistant = null;
    doubles.signOut.mockClear();
    doubles.streamed.mockClear();
  });
  afterEach(() => vi.unstubAllGlobals());

  it("waits for the session, then offers to sign in when there is none", async () => {
    const opened = desk("/positions", { user: null });

    expect(screen.getByText(i18next.t("signIn.loading"))).toBeInTheDocument();
    await opened;
    expect(await screen.findByRole("link", { name: i18next.t("signIn.action") })).toBeInTheDocument();
  });

  it("opens the chain first, or the view its trader left, or the first one of the role", async () => {
    const plain = await desk("/");
    expect(await chainBoard()).toBeInTheDocument();
    expect(navigation()).toBeInTheDocument();
    expect(plain.shownAt()).toBe("/chain/BTC");
  });

  it("opens the first view of the role when nothing was left open", async () => {
    const { shownAt } = await desk("/", { firstViewOf: () => "news" });

    expect(await screen.findByText("view news on BTC")).toBeInTheDocument();
    expect(shownAt()).toBe("/news");
  });

  it("opens the view its trader left before the first one of the role", async () => {
    window.localStorage.setItem(deskViewStorageKey, "sheets");
    const { shownAt } = await desk("/", { firstViewOf: () => "news" });

    expect(await screen.findByText("view sheets on BTC")).toBeInTheDocument();
    expect(shownAt()).toBe("/sheets");
  });

  it("goes back to the chain from the address of a view the reader may not open", async () => {
    const { shownAt } = await desk("/positions", { user: client, views: ["chain", "markets"] });

    expect(await chainBoard()).toBeInTheDocument();
    expect(shownAt()).toBe("/chain/BTC");
    expect(sidePanelPicker()).toBeNull();
    expect(vi.mocked(fetch)).not.toHaveBeenCalledWith("/bff/desk-layout", expect.anything());
  });

  it("opens a chain from another view and opens the desk on it next time", async () => {
    const { shownAt } = await desk("/positions");

    fireEvent.click(await screen.findByText("view positions on BTC"));

    expect(await chainBoard()).toBeInTheDocument();
    expect(shownAt()).toBe("/chain/ETH/2027-03-26");
    expect(window.localStorage.getItem(deskViewStorageKey)).toBe("chain");
    expect(doubles.streamed).toHaveBeenLastCalledWith(etherChain);
    expect(screen.getByText("status live with a chain")).toBeInTheDocument();
    expect(screen.getByText("parameters BTC 2027-03-26")).toBeInTheDocument();
  });

  it("opens a chain in a panel window without changing the view the desk opens on", async () => {
    window.localStorage.setItem(deskViewStorageKey, "sheets");
    const { shownAt } = await desk("/positions", { isPanelWindow: true });

    fireEvent.click(await screen.findByText("view positions on BTC"));

    expect(await chainBoard()).toBeInTheDocument();
    expect(shownAt()).toBe("/chain/ETH/2027-03-26");
    expect(window.localStorage.getItem(deskViewStorageKey)).toBe("sheets");
  });

  const expiries = () => screen.queryByRole("button", { name: "choose an expiry" });
  const underlyingPicker = () => screen.queryByRole("combobox", { name: i18next.t("picker.change") });

  it("shows one widget in its window, on the chain it was opened from", async () => {
    await desk("/widget/desk/smile/screen/ETH/2027-03-26", { isPanelWindow: true });

    expect(screen.getByText("only smile in no colour")).toBeInTheDocument();
    expect(doubles.streamed).toHaveBeenLastCalledWith(etherChain);
    expect(expiries()).toBeInTheDocument();
    expect(underlyingPicker()).toBeInTheDocument();
  });

  it("leaves the choice of the chain to the colour of a widget in its window", async () => {
    await desk("/widget/desk/smile/blue", { isPanelWindow: true });

    expect(screen.getByText("only smile in blue")).toBeInTheDocument();
    expect(expiries()).toBeNull();
    expect(underlyingPicker()).toBeNull();
  });

  it("shows the whole workspace when the address of a widget is opened in the main window", async () => {
    await desk("/widget/desk/smile/blue");

    expect(screen.getByText("every widget")).toBeInTheDocument();
    expect(expiries()).toBeInTheDocument();
  });

  it("follows no chain until an expiry is chosen, and never moves a chosen one to the nearest", async () => {
    const { shownAt } = await desk("/chain/BTC");
    await chainBoard();
    expect(screen.getByText("status noChain with a chain")).toBeInTheDocument();
    fireEvent.click(screen.getByText("favourite"));
    expect(screen.getByText("favourite")).toHaveAttribute("aria-pressed", "false");

    fireEvent.click(screen.getByText("nearest expiry"));
    await waitFor(() => expect(shownAt()).toBe("/chain/BTC/2027-01-01"));

    fireEvent.click(screen.getByText("choose an expiry"));
    await waitFor(() => expect(shownAt()).toBe("/chain/BTC/2027-06-25"));

    fireEvent.click(screen.getByText("nearest expiry"));
    expect(shownAt()).toBe("/chain/BTC/2027-06-25");

    fireEvent.click(screen.getByText("favourite"));
    expect(screen.getByText("favourite")).toHaveAttribute("aria-pressed", "true");
  });

  it("puts the chosen view beside the chain, keeps its width and takes it away", async () => {
    const { saved } = await desk("/chain/BTC/2027-03-26", { layout: { sidePanel: "positions", sidePanelPercent: 40 } });

    expect(await screen.findByText("view positions on BTC")).toBeInTheDocument();
    fireEvent.click(screen.getByText("side panel at 40 %"));
    expect(await screen.findByText("side panel at 55 %")).toBeInTheDocument();
    expect(saved).toEqual([{ sidePanel: "positions", sidePanelPercent: 55 }]);

    fireEvent.change(sidePanelPicker() as HTMLElement, { target: { value: "none" } });

    await waitFor(() => expect(screen.queryByText("view positions on BTC")).toBeNull());
    expect(saved.at(-1)).toEqual({ sidePanel: "none", sidePanelPercent: 55 });
    expect(await chainBoard()).toBeInTheDocument();
  });

  it("shows the assistant beside the chain only while the desk offers it", async () => {
    doubles.assistant = {};
    await desk("/chain/BTC/2027-03-26", { layout: { sidePanel: "assistant", sidePanelPercent: 40 } });

    expect(await screen.findByText("assistant")).toBeInTheDocument();
    expect(sidePanelPicker()).toHaveValue("assistant");
  });

  it("shows the chain alone when its trader had the assistant and the desk no longer offers it", async () => {
    await desk("/chain/BTC/2027-03-26", { layout: { sidePanel: "assistant", sidePanelPercent: 40 } });

    await waitFor(() => expect(vi.mocked(fetch)).toHaveBeenCalledWith("/bff/desk-layout", expect.anything()));
    await act(async () => {});
    expect(sidePanelPicker()).toHaveValue("none");
    expect(screen.queryByText(/side panel at/)).toBeNull();
  });

  const besideTheScreen = (panel: "deskViews.news" | "panels.assistant") =>
    screen.queryByRole("button", { name: i18next.t("companion.beside", { panel: i18next.t(panel) }) });

  it("keeps the news beside any view until they are closed", async () => {
    await desk("/positions");
    const news = besideTheScreen("deskViews.news") as HTMLElement;
    expect(news).toHaveAttribute("aria-expanded", "false");
    expect(besideTheScreen("panels.assistant")).toBeNull();

    fireEvent.click(news);
    await screenSettled();
    const panel = screen.getByRole("complementary", { name: i18next.t("deskViews.news") });
    expect(within(panel).getByText("news of BTC")).toBeInTheDocument();
    expect(news).toHaveAttribute("aria-controls", panel.id);

    fireEvent.click(screen.getByText("status noChain without a chain"));
    expect(screen.getByText("view markets on BTC")).toBeInTheDocument();
    expect(screen.getByText("news of BTC")).toBeInTheDocument();

    fireEvent.click(news);
    expect(screen.queryByText("news of BTC")).toBeNull();
    fireEvent.click(news);
    fireEvent.click(
      screen.getByRole("button", { name: i18next.t("companion.close", { panel: i18next.t("deskViews.news") }) }),
    );
    expect(screen.queryByText("news of BTC")).toBeNull();
  });

  it("shows the assistant once, beside the screen rather than beside the chain", async () => {
    doubles.assistant = {};
    await desk("/chain/BTC/2027-03-26", { layout: { sidePanel: "assistant", sidePanelPercent: 40 } });

    fireEvent.click(besideTheScreen("panels.assistant") as HTMLElement);
    await screenSettled();

    expect(screen.getAllByText("assistant")).toHaveLength(1);
    expect(screen.getByRole("complementary", { name: i18next.t("panels.assistant") })).toBeInTheDocument();
    expect(sidePanelPicker()).toHaveValue("none");
  });

  it.each([
    ["a reader who makes no price", { user: client, views: ["chain", "markets"] as DeskView[] }],
    ["a view in its own window", { isPanelWindow: true }],
  ])("puts nothing beside the screen of %s", async (_, options) => {
    await desk("/markets", options);

    expect(besideTheScreen("deskViews.news")).toBeNull();
  });

  it("gives the workspaces the chain of the address, and leaves the hedges to the one that shows them", async () => {
    await desk("/workspaces", { user: traderAskingForPrices });

    const workspaces = await screen.findByRole("region", { name: /^workspaces on BTC in / });
    expect(workspaces).toContainElement(await chainBoard());
    expect(within(await chainBoard()).getByText("asks for prices")).toBeInTheDocument();
    expect(sidePanelPicker()).toBeNull();
    expect(screen.getByText("strip with hedges")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "show the hedges" }));

    expect(screen.getByText("strip without hedges")).toBeInTheDocument();
  });

  it("leaves the hedges and the prices to the station", async () => {
    await desk("/station", { user: traderAskingForPrices });

    expect(await screen.findByText("station on BTC")).toBeInTheDocument();
    expect(within(await chainBoard()).queryByText("asks for prices")).toBeNull();
    expect(screen.getByText("strip without hedges")).toBeInTheDocument();
  });

  it("goes from the status bar to the markets", async () => {
    const { shownAt } = await desk("/positions");

    fireEvent.click(await screen.findByText("status noChain without a chain"));

    expect(await screen.findByText("view markets on BTC")).toBeInTheDocument();
    expect(shownAt()).toBe("/markets");
  });

  it("opens the palette and the shortcuts from the keyboard, instead of what the browser does with the keys", async () => {
    await desk("/positions", { isPanelWindow: true });
    await screen.findByText("view positions on BTC");

    expect(fireEvent.keyDown(document, { key: "x" })).toBe(true);
    expect(fireEvent.keyDown(document, { key: "k", ctrlKey: true })).toBe(false);
    await screenSettled();
    expect(await screen.findByRole("dialog", { name: "palette of positions" })).toBeInTheDocument();

    fireEvent.click(screen.getByText("leave"));
    expect(doubles.signOut).toHaveBeenCalledOnce();

    fireEvent.click(screen.getByText("shortcuts"));
    await screenSettled();
    expect(await screen.findByText(i18next.t("palette.shortcuts.sheet"))).toBeInTheDocument();
  });

  it.each([
    [false, 1],
    [true, 0],
  ])("joins the desktop agent from the desk window only (panel window: %s)", async (isPanelWindow, joined) => {
    const addContextListener = vi.fn(async () => ({ unsubscribe: async () => {} }));
    window.fdc3 = {
      addContextListener,
      addIntentListener: async () => ({ unsubscribe: async () => {} }),
    } as unknown as DesktopAgent;
    await desk("/positions", { isPanelWindow });

    await screen.findByText("view positions on BTC");
    await waitFor(() => expect(addContextListener).toHaveBeenCalledTimes(joined));
    delete window.fdc3;
  });
});
