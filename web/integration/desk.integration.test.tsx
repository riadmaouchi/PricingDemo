// @vitest-environment jsdom

import { type TraderBoardMessage, TraderBoardMessageKind } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { deskThemeStorageKey } from "@pricing/desk-kit/shell/deskTheme";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import axe from "axe-core";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { Router } from "wouter";
import { memoryLocation } from "wouter/memory-location";
import { ClientApp } from "../apps/client/src/client/ClientApp";
import { App } from "../apps/cockpit/src/App";
import { deskViewStorageKey } from "../apps/cockpit/src/shell/DeskShell";

const lazyPanelTimeoutInMilliseconds = 5_000;

type StreamObserver = {
  next: (message: TraderBoardMessage) => void;
  error: (error: unknown) => void;
  complete: () => void;
};
type OpenedStream = {
  method: string;
  underlyingSymbol: string;
  expiryDate: string;
  observer: StreamObserver | null;
  disposed: boolean;
};

const pricingEngine = vi.hoisted(() => ({ streams: [] as OpenedStream[], connectionsTo: [] as string[] }));

vi.mock("@microsoft/signalr", () => {
  class FakeHubConnection {
    state = "Connected";
    constructor(url: string) {
      pricingEngine.connectionsTo.push(url);
    }
    start = () => Promise.resolve();
    stop = () => Promise.resolve();
    onreconnecting = () => {};
    onreconnected = () => {};
    onclose = () => {};
    stream(method: string, underlyingSymbol: string, expiryDate: string) {
      const opened: OpenedStream = { method, underlyingSymbol, expiryDate, observer: null, disposed: false };
      pricingEngine.streams.push(opened);
      return {
        subscribe(observer: StreamObserver) {
          opened.observer = observer;
          return {
            dispose() {
              opened.disposed = true;
            },
          };
        },
      };
    }
  }
  class HubConnectionBuilder {
    url = "";
    withUrl(url: string) {
      this.url = url;
      return this;
    }
    withHubProtocol() {
      return this;
    }
    withAutomaticReconnect() {
      return this;
    }
    configureLogging() {
      return this;
    }
    build() {
      return new FakeHubConnection(this.url);
    }
  }
  return {
    HubConnectionBuilder,
    HubConnectionState: { Disconnected: "Disconnected" },
    HttpTransportType: { WebSockets: 1 },
    LogLevel: { Warning: 3 },
  };
});

vi.mock("@microsoft/signalr-protocol-msgpack", () => ({ MessagePackHubProtocol: class {} }));

const signedInRoles = { current: ["client", "trader"] };

const listedExpiries: Record<string, string[]> = {
  BTC: ["2026-12-04", "2026-12-25"],
  ETH: ["2026-12-11"],
};

const ownRequests = { current: [] as unknown[] };

function gatewayResponse(path: string): Response {
  if (path === "/bff/user") {
    return new Response(
      JSON.stringify({ subject: "trader-1", displayName: "Ada Trader", deskRoles: signedInRoles.current }),
      {
        status: 200,
      },
    );
  }
  if (path.startsWith("/api/positions/")) {
    return new Response("[]", { status: 200 });
  }
  if (path === "/api/request-history/mine") {
    return new Response(JSON.stringify(ownRequests.current), { status: 200 });
  }
  const expiries = /^\/api\/instruments\/underlyings\/([A-Z]+)\/expiries$/.exec(path);
  if (expiries?.[1]) {
    return new Response(JSON.stringify(listedExpiries[expiries[1]] ?? []), { status: 200 });
  }
  if (path.startsWith("/api/instruments/underlyings?")) {
    const prefix = new URL(path, "https://desk.test").searchParams.get("startingWith") ?? "";
    return new Response(JSON.stringify(Object.keys(listedExpiries).filter((symbol) => symbol.startsWith(prefix))), {
      status: 200,
    });
  }
  return new Response(null, { status: 404 });
}

function snapshot(
  underlyingSymbol: string,
  expiryDate: string,
  sequence: number,
  spotPrice: number,
  callValue: number,
): TraderBoardMessage {
  return traderBoardMessage({
    Sequence: sequence,
    UnderlyingSymbol: underlyingSymbol,
    ExpiryDate: expiryDate,
    ValuedAtUnixMilliseconds: Date.now(),
    SpotPrice: spotPrice,
    SpotQuotedAtUnixMilliseconds: Date.now(),
    PricingParametersVersion: 4,
    values: {
      TheoreticalValue: [callValue, 2_100],
      Delta: [0.52, -0.48],
      BidPrice: [callValue - 40, 2_060],
      AskPrice: [callValue + 40, 2_140],
      MidImpliedVolatility: [0.552, 0.549],
    },
  });
}

function delta(baseSequence: number, sequence: number, spotPrice: number, callValue: number): TraderBoardMessage {
  return traderBoardMessage({
    Kind: TraderBoardMessageKind.Delta,
    Sequence: sequence,
    BaseSequence: baseSequence,
    UnderlyingSymbol: "BTC",
    ExpiryDate: "2026-12-04",
    ValuedAtUnixMilliseconds: Date.now(),
    SpotPrice: spotPrice,
    SpotQuotedAtUnixMilliseconds: Date.now(),
    PricingParametersVersion: 4,
    Composition: null,
    MeasureNames: null,
    ChangedOptionIndices: [0],
    values: {
      TheoreticalValue: [callValue],
      Delta: [0.55],
      BidPrice: [callValue - 40],
      AskPrice: [callValue + 40],
      MidImpliedVolatility: [0.56],
    },
  });
}

function streamOf(underlyingSymbol: string, expiryDate: string): OpenedStream[] {
  return pricingEngine.streams.filter(
    (stream) => stream.underlyingSymbol === underlyingSymbol && stream.expiryDate === expiryDate && !stream.disposed,
  );
}

async function pushTo(stream: OpenedStream, message: TraderBoardMessage) {
  await act(async () => {
    stream.observer?.next(message);
    await new Promise((resolve) => requestAnimationFrame(() => resolve(null)));
  });
}

function latestStream(): OpenedStream {
  const stream = pricingEngine.streams.at(-1);
  if (!stream?.observer) {
    throw new Error("the desk did not subscribe to any option chain");
  }
  return stream;
}

async function push(message: TraderBoardMessage) {
  await act(async () => {
    latestStream().observer?.next(message);
    await new Promise((resolve) => requestAnimationFrame(() => resolve(null)));
  });
}

function renderDesk() {
  window.localStorage.setItem(deskViewStorageKey, "chain");
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <Router hook={memoryLocation({ path: "/" }).hook}>
        <App />
      </Router>
    </QueryClientProvider>,
  );
}

beforeAll(async () => {
  await Promise.all([
    import("@pricing/desk-kit/realtime/hubBuilders"),
    import("../apps/cockpit/src/shell/ChainWorkspace"),
    import("../apps/cockpit/src/chains/OptionInspector"),
    import("@pricing/desk-kit/quotes/QuoteTicket"),
    import("../apps/cockpit/src/chains/ChainOpportunities"),
    import("../apps/cockpit/src/positions/DeskPositions"),
    import("../apps/cockpit/src/quotes/QuoteBlotter"),
    import("../apps/cockpit/src/sheets/PricingSheetView"),
    import("../apps/cockpit/src/parameters/ParametersAndMarksView"),
    import("../apps/client/src/client/OwnTrades"),
    import("../apps/cockpit/src/instruments/InstrumentsGrid"),
    import("../apps/cockpit/src/shell/CommandPalette"),
    import("@pricing/desk-kit/chains/UnderlyingPicker"),
  ]);
});

describe("pricing desk", () => {
  beforeEach(() => {
    pricingEngine.streams.length = 0;
    ownRequests.current = [];
    signedInRoles.current = ["client", "trader"];
    window.localStorage.clear();
    vi.stubGlobal(
      "fetch",
      vi.fn(async (path: string) => gatewayResponse(path)),
    );
  });

  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
  });

  it("asks an anonymous visitor to sign in", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 204 })),
    );

    renderDesk();

    expect(await screen.findByRole("link", { name: "Se connecter" })).toHaveAttribute(
      "href",
      "/bff/login?returnUrl=%2F",
    );
  });

  it("streams the nearest expiry of the default underlying as soon as the trader is signed in", async () => {
    renderDesk();

    await waitFor(() =>
      expect(latestStream()).toMatchObject({
        method: "StreamTheoreticalValues",
        underlyingSymbol: "BTC",
        expiryDate: "2026-12-04",
      }),
    );
    expect(screen.getByText("Ada Trader")).toBeInTheDocument();
  });

  it("shows the snapshot then applies the deltas sent by the pricing engine", async () => {
    renderDesk();
    await waitFor(() => latestStream());

    await push(snapshot("BTC", "2026-12-04", 1, 60_120.5, 2_450));
    expect(screen.getByTestId("spot-price")).toHaveTextContent(/60\s120,50/);
    expect(screen.getByTestId("spot-price").closest(".top-bar")).not.toBeNull();
    expect(document.querySelector(".board > .ticker")).toBeNull();
    const inspector = await screen.findByRole(
      "region",
      { name: "Détail de l'option" },
      { timeout: lazyPanelTimeoutInMilliseconds },
    );
    expect(within(inspector).getByRole("row", { name: /^Théorique\s+\d/ })).toHaveTextContent(/2\s450,00/);
    expect(await screen.findByText("Temps réel", { selector: ".status-bar-item--streaming" })).toBeInTheDocument();

    await push(delta(1, 2, 60_250, 2_530));

    expect(screen.getByTestId("spot-price")).toHaveTextContent(/▲ 60\s250,00/);
    expect(within(inspector).getByRole("row", { name: /^Théorique\s+\d/ })).toHaveTextContent(/2\s530,00/);
    expect(screen.getByText("Séquence 2")).toBeInTheDocument();
    expect(within(inspector).getByRole("row", { name: /IV mid/ })).toHaveTextContent(/56,0\s%/);
    expect(screen.getByTestId("model-volatility")).toHaveTextContent(/55,0\s%/);
  });

  it("resubscribes when a delta does not follow the board it has", async () => {
    renderDesk();
    await waitFor(() => latestStream());
    await push(snapshot("BTC", "2026-12-04", 1, 60_000, 2_450));
    const firstStream = latestStream();

    await push(delta(7, 8, 60_100, 2_500));

    await waitFor(() => expect(pricingEngine.streams).toHaveLength(2));
    expect(firstStream.disposed).toBe(true);
  });

  it("switches to another underlying chosen with the autocomplete and opens its nearest expiry", async () => {
    renderDesk();
    await waitFor(() => latestStream());

    fireEvent.click(await screen.findByRole("combobox", { name: "Changer de sous-jacent" }));
    fireEvent.change(await screen.findByRole("combobox", { name: "Sous-jacent" }), { target: { value: "et" } });
    fireEvent.click(await screen.findByRole("option", { name: "ETH" }));

    await waitFor(() => expect(latestStream()).toMatchObject({ underlyingSymbol: "ETH", expiryDate: "2026-12-11" }));
    expect(screen.getByRole("combobox", { name: "Changer de sous-jacent" })).toHaveTextContent("ETH");
  });

  it("streams every chain, favourite spot and venue health over one connection to the option chain hub", async () => {
    renderDesk();
    await waitFor(() => latestStream());
    fireEvent.click(await screen.findByRole("radio", { name: /25 déc\./ }));
    await waitFor(() => expect(latestStream()).toMatchObject({ expiryDate: "2026-12-25" }));

    expect(
      pricingEngine.connectionsTo.filter((url) => new URL(url, location.href).pathname === "/hubs/option-chains"),
    ).toHaveLength(1);
  });

  it("streams the expiry the trader clicks in the strip", async () => {
    renderDesk();
    await waitFor(() => latestStream());

    fireEvent.click(await screen.findByRole("radio", { name: /25 déc\./ }));

    await waitFor(() => expect(latestStream()).toMatchObject({ underlyingSymbol: "BTC", expiryDate: "2026-12-25" }));
  });

  it("hides the expiry strip in the referential view", async () => {
    renderDesk();
    await waitFor(() => latestStream());

    fireEvent.click(screen.getByRole("radio", { name: "Référentiel" }));

    expect(screen.queryByRole("navigation", { name: "Échéances" })).toBeNull();
    expect(screen.getByRole("radio", { name: "Référentiel" })).toHaveAttribute("aria-checked", "true");
  });

  it("opens the trader blotter of requests for stream", async () => {
    renderDesk();
    await waitFor(() => latestStream());

    fireEvent.click(screen.getByRole("radio", { name: "Demandes de prix" }));

    expect(await screen.findByRole("region", { name: "Demandes de prix" })).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Positions du desk" })).toBeNull();
    await waitFor(() => expect(pricingEngine.streams.some((stream) => stream.method === "WatchBlotter")).toBe(true));
    expect(screen.queryByRole("navigation", { name: "Échéances" })).toBeNull();

    fireEvent.click(screen.getByRole("radio", { name: "Positions" }));
    const positions = await screen.findByRole("region", { name: "Positions du desk" });
    await waitFor(() => expect(positions).toHaveTextContent(/Aucune position/));
  });

  it("leaves no accessibility violation axe can find without a layout, in every view", async () => {
    renderDesk();
    await waitFor(() => latestStream());
    const violationsByView: Record<string, string[]> = {};
    for (const view of ["Chaîne d'options", "Demandes de prix", "Positions", "Marchés", "Référentiel"]) {
      fireEvent.click(screen.getByRole("radio", { name: view }));
      await act(async () => {
        await new Promise((resolve) => setTimeout(resolve, 50));
      });
      const outcome = await axe.run(document.body, { rules: { "color-contrast": { enabled: false } } });
      violationsByView[view] = outcome.violations.map(
        (violation) => `${violation.id}: ${violation.nodes.map((node) => node.target.join(" ")).join(" | ")}`,
      );
    }

    expect(violationsByView).toEqual({
      "Chaîne d'options": [],
      "Demandes de prix": [],
      Positions: [],
      Marchés: [],
      Référentiel: [],
    });
  });

  it("gathers the venues behind the composite spot in the markets view", async () => {
    renderDesk();
    await waitFor(() => latestStream());

    fireEvent.click(screen.getByRole("radio", { name: "Marchés" }));

    expect(await screen.findByRole("table", { name: "Indice spot composite" })).toBeInTheDocument();
    expect(screen.getByRole("table", { name: "Cotations d'options" })).toBeInTheDocument();
    expect(screen.getByRole("region", { name: "Fournisseurs de données" })).not.toHaveTextContent(
      "Indice spot composite",
    );
  });

  it("shows a client neither the trader blotter nor anything to price, and a trader without the client role no price request", async () => {
    signedInRoles.current = ["client"];
    const { unmount } = renderDesk();
    await waitFor(() => latestStream());
    await push(snapshot("BTC", "2026-12-04", 1, 60_000, 2_450));

    expect(screen.queryByRole("radio", { name: "Demandes de prix" })).toBeNull();
    expect(
      await screen.findByRole(
        "button",
        { name: /Demander un prix sur le Put/ },
        { timeout: lazyPanelTimeoutInMilliseconds },
      ),
    ).toBeInTheDocument();
    unmount();

    signedInRoles.current = ["trader"];
    renderDesk();
    await waitFor(() => expect(screen.getByRole("radio", { name: "Demandes de prix" })).toBeInTheDocument());
    await push(snapshot("BTC", "2026-12-04", 1, 60_000, 2_450));

    expect(screen.queryByRole("button", { name: /Demander un prix sur le/ })).toBeNull();
    expect(screen.queryByRole("region", { name: /Demande de prix/ })).toBeNull();
  });

  it("serves clients their own app: markets, trade and activity, light unless they chose a theme, without the desk tools", async () => {
    signedInRoles.current = ["client", "trader"];
    window.localStorage.removeItem(deskThemeStorageKey);
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <Router hook={memoryLocation({ path: "/" }).hook}>
          <ClientApp />
        </Router>
      </QueryClientProvider>,
    );
    await waitFor(() => latestStream());
    await push(snapshot("BTC", "2026-12-04", 1, 60_000, 2_450));

    const navigation = screen.getByRole("navigation", { name: "Navigation" });
    expect(
      within(navigation)
        .getAllByRole("button")
        .map((section) => section.textContent),
    ).toEqual(["Marchés", "Trader", "Portefeuille", "Espaces", "Activité"]);
    expect(within(navigation).getByRole("button", { name: "Trader" })).toHaveAttribute("aria-current", "page");
    expect(document.documentElement.dataset.theme).toBe("day");
    fireEvent.click(screen.getByRole("button", { name: /^Compte de / }));
    expect(await screen.findByRole("radio", { name: "Jour" })).toHaveAttribute("aria-checked", "true");
    expect(screen.getByRole("radio", { name: "EN" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Déconnexion" })).toBeInTheDocument();
    fireEvent.keyDown(document.activeElement ?? document.body, { key: "Escape" });
    expect(screen.queryByRole("radiogroup", { name: "Vue" })).toBeNull();
    expect(screen.queryByTestId("pricing-parameters-trigger")).toBeNull();
    expect(await screen.findAllByRole("button", { name: /Demander un prix : Put/ })).toHaveLength(2);
    expect(screen.queryByTestId("chain-grid")).toBeNull();

    fireEvent.click(within(navigation).getByRole("button", { name: "Activité" }));
    expect(within(navigation).getByRole("button", { name: "Activité" })).toHaveAttribute("aria-current", "page");
    expect(await screen.findByRole("region", { name: "Mes trades" })).toBeInTheDocument();
    expect(screen.queryByRole("radiogroup", { name: "Échéance" })).toBeNull();

    fireEvent.click(within(navigation).getByRole("button", { name: "Marchés" }));
    expect(within(navigation).getByRole("button", { name: "Marchés" })).toHaveAttribute("aria-current", "page");
  });

  it("closes a position of a client from its portfolio on the chain of that position", async () => {
    signedInRoles.current = ["client"];
    ownRequests.current = [
      {
        requestId: "request-1",
        strategyName: "Call",
        underlyingSymbol: "BTC",
        legs: [
          {
            optionId: "call-60000",
            underlyingSymbol: "BTC",
            expiryDate: "2026-12-25",
            strike: 60_000,
            right: "Call",
            ratio: 1,
            direction: "Buy",
          },
        ],
        quantity: 2,
        requestedAt: "2026-12-03T09:00:00Z",
        settledAt: "2026-12-03T09:01:00Z",
        outcome: "Traded",
        tradeId: "trade-1",
        tradeSide: "Buy",
        tradePrice: 2_400,
        rejectionReason: null,
      },
    ];
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <Router hook={memoryLocation({ path: "/" }).hook}>
          <ClientApp />
        </Router>
      </QueryClientProvider>,
    );
    const navigation = await screen.findByRole("navigation", { name: "Navigation" });

    fireEvent.click(within(navigation).getByRole("button", { name: "Portefeuille" }));
    await waitFor(() => expect(streamOf("BTC", "2026-12-25").length).toBeGreaterThan(0));
    for (const stream of streamOf("BTC", "2026-12-25")) {
      await pushTo(stream, snapshot("BTC", "2026-12-25", 1, 60_000, 2_450));
    }
    fireEvent.click(await screen.findByRole("button", { name: "Clôturer" }));

    expect(within(navigation).getByRole("button", { name: "Trader" })).toHaveAttribute("aria-current", "page");
  });

  it("gives clients a trade workspace that is the designed trade page, and a portfolio workspace", async () => {
    signedInRoles.current = ["client"];
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <Router hook={memoryLocation({ path: "/" }).hook}>
          <ClientApp />
        </Router>
      </QueryClientProvider>,
    );
    const navigation = await screen.findByRole("navigation", { name: "Navigation" });
    const structureOf = (page: HTMLElement) =>
      [...page.querySelectorAll("[class]")]
        .filter((element) => element.closest(".first-visit") === null)
        .map((element) => element.getAttribute("class"));
    const designedPage = screen.getByRole("region", { name: "Trader" });
    await within(designedPage).findByRole("textbox", { name: /lettres/ }, { timeout: lazyPanelTimeoutInMilliseconds });
    const designedStructure = structureOf(designedPage);

    fireEvent.click(within(navigation).getByRole("button", { name: "Espaces" }));

    const workspace = await screen.findByRole(
      "region",
      { name: "Espaces de travail" },
      { timeout: lazyPanelTimeoutInMilliseconds },
    );
    expect(within(workspace).getByRole("tab", { name: "Trader" })).toHaveAttribute("aria-selected", "true");
    expect(within(workspace).getByRole("tab", { name: "Portefeuille" })).toHaveAttribute("aria-selected", "false");
    const tradeWidget = within(workspace).getByRole("region", { name: "Chaîne d'options" });
    const tradePage = within(tradeWidget).getByRole("region", { name: "Trader" });
    await within(tradePage).findByRole("textbox", { name: /lettres/ }, { timeout: lazyPanelTimeoutInMilliseconds });
    expect(structureOf(tradePage)).toEqual(designedStructure);
    expect(within(workspace).queryByRole("region", { name: "Mes trades" })).toBeNull();
    expect(
      within(workspace)
        .getAllByRole("option")
        .map((option) => option.textContent),
    ).toEqual(["un widget…", "Chaîne d'options", "Mes trades", "Portefeuille", "Marchés"]);
    expect(screen.getByRole("navigation", { name: "Échéances" })).toBeInTheDocument();
  });

  it("puts the designed portfolio page of a client in its portfolio workspace, alone", async () => {
    signedInRoles.current = ["client"];
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <Router hook={memoryLocation({ path: "/" }).hook}>
          <ClientApp />
        </Router>
      </QueryClientProvider>,
    );
    const navigation = await screen.findByRole("navigation", { name: "Navigation" });
    fireEvent.click(within(navigation).getByRole("button", { name: "Espaces" }));
    const workspace = await screen.findByRole(
      "region",
      { name: "Espaces de travail" },
      { timeout: lazyPanelTimeoutInMilliseconds },
    );

    fireEvent.click(within(workspace).getByRole("tab", { name: "Portefeuille" }));

    const portfolio = await within(workspace).findAllByRole(
      "region",
      { name: "Portefeuille" },
      { timeout: lazyPanelTimeoutInMilliseconds },
    );
    expect(portfolio.map((region) => region.className)).toEqual(["workspace-widget-frame", "own-trades"]);
    expect(within(workspace).queryByRole("region", { name: "Marchés" })).toBeNull();
  });

  it("leaves no accessibility violation axe can find without a layout in every section of the client site, the price ticket open", async () => {
    signedInRoles.current = ["client"];
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <Router hook={memoryLocation({ path: "/" }).hook}>
          <ClientApp />
        </Router>
      </QueryClientProvider>,
    );
    await waitFor(() => latestStream());
    await push(snapshot("BTC", "2026-12-04", 1, 60_000, 2_450));
    const navigation = screen.getByRole("navigation", { name: "Navigation" });
    const violationsOf = async () =>
      (await axe.run(document.body, { rules: { "color-contrast": { enabled: false } } })).violations.map(
        (violation) => `${violation.id}: ${violation.nodes.map((node) => node.target.join(" ")).join(" | ")}`,
      );
    const violationsBySection: Record<string, string[]> = {};

    fireEvent.click((await screen.findAllByRole("button", { name: /Demander un prix : Put/ }))[0] as HTMLElement);
    await screen.findByRole("region", { name: /^Ticket/ }, { timeout: lazyPanelTimeoutInMilliseconds });
    violationsBySection["Trader, ticket open"] = await violationsOf();
    for (const section of ["Activité", "Marchés"]) {
      fireEvent.click(within(navigation).getByRole("button", { name: section }));
      await act(async () => {
        await new Promise((resolve) => setTimeout(resolve, 50));
      });
      violationsBySection[section] = await violationsOf();
    }

    expect(violationsBySection).toEqual({ "Trader, ticket open": [], Activité: [], Marchés: [] });
  });

  it("opens the workspaces of a trader on the designed cockpit: the inbox with its workbench, the chain and its smile", async () => {
    renderDesk();
    fireEvent.click(await screen.findByRole("radio", { name: "Espaces" }));

    const workspace = await screen.findByRole(
      "region",
      { name: "Espaces de travail" },
      { timeout: lazyPanelTimeoutInMilliseconds },
    );
    expect(within(workspace).getByRole("tab", { name: "Mon espace" })).toHaveAttribute("aria-selected", "true");
    expect(
      [...workspace.querySelectorAll(".workspace-widget-frame")].map((frame) => frame.getAttribute("aria-label")),
    ).toEqual(["Demandes de prix", "Chaîne d'options", "Smile"]);
    expect(screen.getByRole("navigation", { name: "Échéances" })).toBeInTheDocument();

    fireEvent.change(within(workspace).getByRole("combobox", { name: /Ajouter/ }), { target: { value: "markets" } });
    expect(await within(workspace).findByRole("region", { name: "Marchés" })).toBeInTheDocument();
  });

  it("goes to a view from the command palette opened with Ctrl+K", async () => {
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <Router hook={memoryLocation({ path: "/" }).hook}>
          <App />
        </Router>
      </QueryClientProvider>,
    );
    await screen.findByRole("radiogroup", { name: "Vue" });

    fireEvent.keyDown(document, { key: "k", ctrlKey: true });
    const palette = await screen.findByRole("dialog", { name: "Palette de commandes" });
    fireEvent.click(within(palette).getByRole("option", { name: /^Positions/ }));

    expect(await screen.findByRole("radio", { name: "Positions", checked: true })).toBeInTheDocument();
    expect(screen.queryByRole("dialog", { name: "Palette de commandes" })).toBeNull();
  });

  it("goes to a view with G then its letter and lists the shortcuts with ?", async () => {
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <Router hook={memoryLocation({ path: "/" }).hook}>
          <App />
        </Router>
      </QueryClientProvider>,
    );
    await screen.findByRole("radiogroup", { name: "Vue" });

    fireEvent.keyDown(document, { key: "g" });
    fireEvent.keyDown(document, { key: "m" });
    expect(await screen.findByRole("radio", { name: "Marchés", checked: true })).toBeInTheDocument();

    fireEvent.keyDown(document, { key: "?" });
    const sheet = await screen.findByRole("dialog", { name: "Raccourcis clavier" });
    expect(within(sheet).getByText("G M")).toBeInTheDocument();
    expect(within(sheet).getByText("?")).toBeInTheDocument();
  });

  it("opens the chain an address names, its underlying and its expiry, as a link shared by another trader would", async () => {
    window.localStorage.removeItem(deskViewStorageKey);
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <Router hook={memoryLocation({ path: "/chain/ETH/2026-12-04" }).hook}>
          <App />
        </Router>
      </QueryClientProvider>,
    );

    expect(await screen.findByRole("radio", { name: "Chaîne d'options", checked: true })).toBeInTheDocument();
    await waitFor(() => expect(latestStream()).toMatchObject({ underlyingSymbol: "ETH", expiryDate: "2026-12-04" }));
  });

  it("opens the cockpit of a trader on the request inbox, then on the view the trader chose last", async () => {
    window.localStorage.removeItem(deskViewStorageKey);
    const first = render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <Router hook={memoryLocation({ path: "/" }).hook}>
          <App />
        </Router>
      </QueryClientProvider>,
    );

    expect(await screen.findByRole("radio", { name: "Demandes de prix", checked: true })).toBeInTheDocument();
    fireEvent.click(screen.getByRole("radio", { name: "Positions" }));
    first.unmount();
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <Router hook={memoryLocation({ path: "/" }).hook}>
          <App />
        </Router>
      </QueryClientProvider>,
    );

    expect(await screen.findByRole("radio", { name: "Positions", checked: true })).toBeInTheDocument();
  });

  it("offers no price request on an expired chain", async () => {
    renderDesk();
    await waitFor(() => latestStream());

    await push({ ...snapshot("BTC", "2026-12-04", 1, 60_000, 2_450), IsExpired: true });

    expect(screen.queryByRole("button", { name: /Demander un prix sur le/ })).toBeNull();
  });

  it("opens a price ticket on the put of the inspected strike from the inspector", async () => {
    renderDesk();
    await waitFor(() => latestStream());
    await push(snapshot("BTC", "2026-12-04", 1, 60_000, 2_450));

    const inspector = await screen.findByRole(
      "region",
      { name: "Détail de l'option" },
      { timeout: lazyPanelTimeoutInMilliseconds },
    );
    fireEvent.click(within(inspector).getByRole("button", { name: /Demander un prix sur le Put/ }));

    const ticket = await screen.findByRole("region", { name: /Ticket de prix BTC 04 déc\. 26 .* Put/ });
    expect(within(ticket).getByRole("button", { name: "Demander un prix" })).toBeEnabled();
  });

  it("pins the chain being priced as a favourite tab whose spot keeps moving, and keeps it for the next visit", async () => {
    const { unmount } = renderDesk();
    await waitFor(() => latestStream());
    await push(snapshot("BTC", "2026-12-04", 1, 60_000, 2_450));

    fireEvent.click(screen.getByRole("button", { name: "Ajouter la chaîne aux favoris" }));

    const tab = await screen.findByRole("button", { name: /^BTC 04 déc\./ });
    expect(tab).toHaveAttribute("aria-current", "true");
    expect(screen.getByRole("button", { name: "Retirer la chaîne des favoris" })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
    await waitFor(() => expect(streamOf("BTC", "2026-12-04")).toHaveLength(2));
    const favouriteStream = streamOf("BTC", "2026-12-04").at(-1) as OpenedStream;
    await pushTo(favouriteStream, snapshot("BTC", "2026-12-04", 5, 61_500, 2_600));
    expect(screen.getByTestId("favourite-spot-BTC|2026-12-04")).toHaveTextContent(/61\s500,00/);

    unmount();
    renderDesk();

    expect(await screen.findByRole("button", { name: /^BTC 04 déc\./ })).toBeInTheDocument();
  });

  it("switches chains from the favourite tabs", async () => {
    window.localStorage.setItem(
      "pricing-desk.favourite-chains",
      JSON.stringify([{ underlyingSymbol: "ETH", expiryDate: "2026-12-11" }]),
    );
    renderDesk();
    await waitFor(() => latestStream());

    fireEvent.click(await screen.findByRole("button", { name: /^ETH 11 déc\./ }));

    await waitFor(() => expect(streamOf("ETH", "2026-12-11")).toHaveLength(2));
    expect(screen.getByRole("combobox", { name: "Changer de sous-jacent" })).toHaveTextContent("ETH");
  });
});
