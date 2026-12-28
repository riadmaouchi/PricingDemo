import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { act, renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { deskTestInstant } from "../../../../testSetup";
import { useScreenDelays } from "./useScreenDelays";

const gatewayLead = 5_000;

function boardValued(millisecondsAfterTheStart: number): TraderBoard {
  const valuedAt = deskTestInstant + gatewayLead + millisecondsAfterTheStart;
  return {
    Sequence: 1,
    UnderlyingSymbol: "BTC",
    ExpiryDate: "2026-12-25",
    ValuedAtUnixMilliseconds: valuedAt,
    SpotPrice: 60_000,
    SpotQuotedAtUnixMilliseconds: valuedAt - 100,
    PricingParametersVersion: 1,
    ModelVolatility: 0.5,
    Forward: 60_100,
    IsSpotStale: false,
    IsExpired: false,
    Composition: { Strikes: [], IsCall: [], OptionIds: [] } as unknown as TraderBoard["Composition"],
    MeasureNames: [],
    Measures: [],
    VenueNames: [],
  };
}

function showVisibility(state: DocumentVisibilityState) {
  Object.defineProperty(document, "visibilityState", { value: state, configurable: true });
}

describe("useScreenDelays", () => {
  const gateway = vi.fn(async (path: string, _request?: RequestInit) =>
    path === "/bff/clock"
      ? Response.json({ unixMilliseconds: Date.now() + gatewayLead })
      : new Response(null, { status: 204 }),
  );
  const reports = () =>
    gateway.mock.calls
      .filter(([path]) => path === "/bff/screen-delays")
      .map(([, request]) => JSON.parse(String(request?.body)));
  const pass = (milliseconds: number) => act(() => vi.advanceTimersByTimeAsync(milliseconds));

  beforeEach(() => {
    gateway.mockClear();
    vi.stubGlobal("fetch", gateway);
    vi.useFakeTimers({
      toFake: ["Date", "setInterval", "clearInterval", "requestAnimationFrame", "cancelAnimationFrame"],
      now: deskTestInstant,
    });
  });

  afterEach(() => {
    showVisibility("visible");
    vi.unstubAllGlobals();
    vi.useFakeTimers({ toFake: ["Date"], now: deskTestInstant });
  });

  function followingABoard() {
    return renderHook(({ board }: { board: TraderBoard | null }) => useScreenDelays(board), {
      initialProps: { board: boardValued(0) as TraderBoard | null },
    });
  }

  it("times a new price up to the frame that shows it, on the clock of the gateway, and reports it", async () => {
    const { rerender } = followingABoard();
    await pass(200);

    rerender({ board: boardValued(150) });
    await pass(16);
    expect(reports()).toEqual([]);
    await pass(30_000);

    expect(reports()).toHaveLength(1);
    const [spot, valuation] = reports()[0];
    expect(spot.since).toBe("spot");
    expect(valuation.since).toBe("valuation");
    expect(valuation.seconds).toBeGreaterThanOrEqual(0.05);
    expect(valuation.seconds).toBeLessThanOrEqual(0.066);
    expect(spot.seconds - valuation.seconds).toBeCloseTo(0.1);
    expect(gateway.mock.calls[0]?.[1]).toMatchObject({ headers: { "X-CSRF": "1" } });
  });

  it("times one price every five seconds, and reports nothing when nothing was timed", async () => {
    const { rerender } = followingABoard();
    await pass(200);
    for (const instant of [150, 1_000, 4_000, 5_500]) {
      rerender({ board: boardValued(instant) });
      await pass(instant === 4_000 ? 5_000 : 16);
    }
    await pass(60_000);

    expect(reports()).toHaveLength(1);
    expect(reports()[0]).toHaveLength(4);
  });

  it("times nothing in a hidden tab, nor the first price once it is back", async () => {
    const { rerender } = followingABoard();
    await pass(200);

    showVisibility("hidden");
    rerender({ board: boardValued(150) });
    await pass(16);
    showVisibility("visible");
    rerender({ board: boardValued(210) });
    await pass(16);
    await pass(30_000);

    expect(reports()).toEqual([]);
  });

  it("times nothing without the clock of the gateway, and asks for it again", async () => {
    gateway.mockRejectedValueOnce(new Error("offline"));
    const { rerender } = followingABoard();
    await pass(200);
    rerender({ board: boardValued(150) });
    await pass(30_000);
    expect(reports()).toEqual([]);

    rerender({ board: boardValued(30_150) });
    await pass(30_000);
    expect(reports()).toHaveLength(1);
  });

  it("asks nothing of the gateway without a chain, and stops when it closes", async () => {
    const { rerender, unmount } = followingABoard();
    await pass(200);
    rerender({ board: null });
    gateway.mockClear();
    await pass(60_000);
    unmount();

    expect(gateway).not.toHaveBeenCalled();
  });
});
