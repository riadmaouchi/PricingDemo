import type { Context, ContextHandler, DesktopAgent, IntentHandler } from "@finos/fdc3-standard";
import { act, render, renderHook, waitFor } from "@testing-library/react";
import { DeskInterop } from "./DeskInterop";
import { instrumentOf, listedUnderlyingOf, tickerOf } from "./sharedInstrument";
import { useDesktopAgent } from "./useDesktopAgent";

const listed = ["BTC", "ETH", "SOL"];

function desktop() {
  const heard = { context: null as ContextHandler | null, intent: null as IntentHandler | null };
  const unsubscribe = vi.fn(async () => {});
  const agent = {
    broadcast: vi.fn(async (_context: Context) => {}),
    addContextListener: vi.fn(async (_type: string, handler: ContextHandler) => {
      heard.context = handler;
      return { unsubscribe };
    }),
    addIntentListener: vi.fn(async (_intent: string, handler: IntentHandler) => {
      heard.intent = handler;
      return { unsubscribe };
    }),
  };
  const metadata = {} as Parameters<ContextHandler>[1];
  return {
    agent: agent as unknown as DesktopAgent,
    calls: agent,
    unsubscribe,
    shares: (context: Context) => act(async () => heard.context?.(context, metadata)),
    raises: (context: Context) => act(async () => void (await heard.intent?.(context, metadata))),
  };
}

function interop(agent: DesktopAgent, underlyingSymbol = "BTC") {
  const onInstrument = vi.fn();
  const onOpenChain = vi.fn();
  const of = (symbol: string) => (
    <DeskInterop agent={agent} underlyingSymbol={symbol} onInstrument={onInstrument} onOpenChain={onOpenChain} />
  );
  const { rerender, unmount } = render(of(underlyingSymbol));
  return { onInstrument, onOpenChain, shows: (symbol: string) => rerender(of(symbol)), unmount };
}

describe("instrument shared with the other applications of the desk", () => {
  beforeEach(() => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async (address: string) => {
        const prefix = new URL(address, "https://desk.test").searchParams.get("startingWith") ?? "";
        return Response.json(listed.filter((symbol) => symbol.startsWith(prefix)));
      }),
    );
  });
  afterEach(() => vi.unstubAllGlobals());

  it("reads the ticker of an instrument and nothing else", () => {
    expect(tickerOf(instrumentOf("ETH"))).toBe("ETH");
    expect(tickerOf({ type: "fdc3.instrument", id: { ticker: " eth " } })).toBe("ETH");
    expect(tickerOf({ type: "fdc3.contact", id: { ticker: "ETH" } })).toBeNull();
    expect(tickerOf({ type: "fdc3.instrument" })).toBeNull();
    expect(tickerOf({ type: "fdc3.instrument", id: { ticker: 12 as unknown as string } })).toBeNull();
    expect(tickerOf({ type: "fdc3.instrument", id: { ticker: "../ETH" } })).toBeNull();
    expect(tickerOf({ type: "fdc3.instrument", id: { ticker: "ETH/USD" } })).toBeNull();
    expect(tickerOf({ type: "fdc3.instrument", id: { ticker: "E".repeat(21) } })).toBeNull();
  });

  it("knows only the underlyings the desk lists, and asks nothing for the others", async () => {
    expect(await listedUnderlyingOf(instrumentOf("ETH"))).toBe("ETH");
    expect(await listedUnderlyingOf(instrumentOf("ET"))).toBeNull();
    vi.mocked(fetch).mockClear();
    expect(await listedUnderlyingOf({ type: "fdc3.contact" })).toBeNull();
    expect(fetch).not.toHaveBeenCalled();
  });

  it("tells the desktop the instrument its trader chooses, not the one the desk opened on", () => {
    const { agent, calls } = desktop();
    const { shows } = interop(agent);
    expect(calls.broadcast).not.toHaveBeenCalled();

    shows("ETH");
    shows("ETH");

    expect(calls.broadcast).toHaveBeenCalledExactlyOnceWith({
      type: "fdc3.instrument",
      name: "ETH",
      id: { ticker: "ETH" },
    });
  });

  it("follows the instrument another application shares, without sending it back", async () => {
    const { agent, calls, shares } = desktop();
    const { onInstrument, onOpenChain, shows } = interop(agent);
    expect(calls.addContextListener).toHaveBeenCalledExactlyOnceWith("fdc3.instrument", expect.any(Function));

    await shares(instrumentOf("ETH"));

    await waitFor(() =>
      expect(onInstrument).toHaveBeenCalledExactlyOnceWith({ underlyingSymbol: "ETH", expiryDate: "" }),
    );
    shows("ETH");
    expect(calls.broadcast).not.toHaveBeenCalled();
    expect(onOpenChain).not.toHaveBeenCalled();

    shows("SOL");
    expect(calls.broadcast).toHaveBeenCalledOnce();
  });

  it("keeps its chain when the instrument is already shown or not listed", async () => {
    const { agent, shares } = desktop();
    const { onInstrument } = interop(agent);

    await shares(instrumentOf("BTC"));
    await shares(instrumentOf("AAPL"));

    expect(fetch).toHaveBeenCalledTimes(2);
    expect(onInstrument).not.toHaveBeenCalled();
  });

  it("opens the chain another application asks to view, even the one already chosen", async () => {
    const { agent, calls, raises } = desktop();
    const { onInstrument, onOpenChain } = interop(agent);
    expect(calls.addIntentListener).toHaveBeenCalledExactlyOnceWith("ViewInstrument", expect.any(Function));

    await raises(instrumentOf("BTC"));
    await raises(instrumentOf("AAPL"));

    expect(onOpenChain).toHaveBeenCalledExactlyOnceWith({ underlyingSymbol: "BTC", expiryDate: "" });
    expect(onInstrument).not.toHaveBeenCalled();
  });

  it("keeps the latest instrument when an earlier one is checked later", async () => {
    const answers = new Map<string, (response: Response) => void>();
    vi.mocked(fetch).mockImplementation(
      (address) =>
        new Promise((resolve) => {
          answers.set(new URL(String(address), "https://desk.test").searchParams.get("startingWith") ?? "", resolve);
        }),
    );
    const { agent, shares } = desktop();
    const { onInstrument } = interop(agent);
    await shares(instrumentOf("ETH"));
    await shares(instrumentOf("SOL"));

    await act(async () => answers.get("SOL")?.(Response.json(["SOL"])));
    await act(async () => answers.get("ETH")?.(Response.json(["ETH"])));

    expect(onInstrument).toHaveBeenCalledExactlyOnceWith({ underlyingSymbol: "SOL", expiryDate: "" });
  });

  it("stops listening when the desk closes, a check in progress included", async () => {
    const { agent, shares, unsubscribe } = desktop();
    const { onInstrument, unmount } = interop(agent);

    const checked = shares(instrumentOf("ETH"));
    unmount();
    await checked;

    await waitFor(() => expect(unsubscribe).toHaveBeenCalledTimes(2));
    expect(onInstrument).not.toHaveBeenCalled();
  });

  it("goes on without the desktop agent when it fails", async () => {
    const report = vi.fn();
    vi.stubGlobal("reportError", report);
    const { agent, calls } = desktop();
    calls.broadcast.mockRejectedValue(new Error("closed"));
    calls.addContextListener.mockRejectedValue(new Error("refused"));
    const { shows, unmount } = interop(agent);

    shows("ETH");
    await waitFor(() => expect(report).toHaveBeenCalledTimes(2));
    unmount();
    await act(async () => {});

    expect(report.mock.calls.map(([failure]) => failure.message).sort()).toEqual(["closed", "refused"]);
  });

  it("finds the desktop agent at start or once it is ready", () => {
    const { agent } = desktop();
    const { result, unmount } = renderHook(() => useDesktopAgent());
    expect(result.current).toBeNull();

    window.fdc3 = agent;
    act(() => void window.dispatchEvent(new Event("fdc3Ready")));
    expect(result.current).toBe(agent);
    unmount();

    expect(renderHook(() => useDesktopAgent()).result.current).toBe(agent);
    delete window.fdc3;
  });
});
