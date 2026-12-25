// @vitest-environment jsdom

import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { twoTabs } from "@pricing/desk-kit/realtime/preferenceChannel.testkit";
import { act, renderHook, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  type FavouriteChainStore,
  favouriteChainsPath,
  favouriteChainsStorageKey,
  gatewayFavouriteChainStore,
  useFavouriteChains,
} from "./favouriteChains";

const startOfTheHour = Date.UTC(2026, 10, 28, 7);
const christmas = { underlyingSymbol: "BTC", expiryDate: "2026-12-25" };
const january = { underlyingSymbol: "BTC", expiryDate: "2027-01-29" };
const march = { underlyingSymbol: "ETH", expiryDate: "2027-03-26" };

function storeHolding(saved: { underlyingSymbol: string; expiryDate: string }[]) {
  return {
    read: vi.fn(async () => saved),
    save: vi.fn(async () => {}),
  } satisfies FavouriteChainStore;
}

describe("favourite chains kept by the gateway", () => {
  beforeEach(() => window.localStorage.clear());
  afterEach(() => vi.unstubAllGlobals());

  it("follow the trader to another browser: the gateway copy replaces the local one", async () => {
    window.localStorage.setItem(favouriteChainsStorageKey, JSON.stringify([march]));
    const store = storeHolding([christmas, { underlyingSymbol: "BTC", expiryDate: "2026-11-20" }]);

    const { result } = renderHook(() => useFavouriteChains(startOfTheHour, store));

    await waitFor(() => expect(result.current.favourites).toEqual([christmas]));
    expect(store.save).not.toHaveBeenCalled();
    expect(JSON.parse(window.localStorage.getItem(favouriteChainsStorageKey) ?? "[]")).toEqual([christmas]);
  });

  it("are first filled with the favourites this browser kept before the gateway knew them", async () => {
    window.localStorage.setItem(favouriteChainsStorageKey, JSON.stringify([march]));
    const store = storeHolding([]);

    const { result } = renderHook(() => useFavouriteChains(startOfTheHour, store));

    await waitFor(() => expect(store.save).toHaveBeenCalledWith([march]));
    expect(result.current.favourites).toEqual([march]);
  });

  it("are saved on the gateway at every change", async () => {
    const store = storeHolding([]);
    const { result } = renderHook(() => useFavouriteChains(startOfTheHour, store));
    await waitFor(() => expect(store.read).toHaveBeenCalled());

    act(() => result.current.toggle(christmas));

    expect(result.current.favourites).toEqual([christmas]);
    expect(store.save).toHaveBeenLastCalledWith([christmas]);
  });

  it("stay usable from this browser when the gateway cannot be reached", async () => {
    window.localStorage.setItem(favouriteChainsStorageKey, JSON.stringify([march]));
    const store: FavouriteChainStore = {
      read: vi.fn(async () => Promise.reject(new Error("offline"))),
      save: vi.fn(async () => Promise.reject(new Error("offline"))),
    };

    const { result } = renderHook(() => useFavouriteChains(startOfTheHour, store));
    await waitFor(() => expect(store.read).toHaveBeenCalled());
    act(() => result.current.toggle(christmas));

    expect(result.current.favourites).toEqual([march, christmas]);
  });

  it("are read and replaced on the gateway with the anti-forgery header", async () => {
    const fetch = vi.fn(async (_path: string, init?: RequestInit) =>
      init?.method === "PUT"
        ? new Response(null, { status: 204 })
        : new Response(JSON.stringify([christmas, { underlyingSymbol: "BTC", expiryDate: "noël" }]), { status: 200 }),
    );
    vi.stubGlobal("fetch", fetch);

    expect(await gatewayFavouriteChainStore.read()).toEqual([christmas]);
    await gatewayFavouriteChainStore.save([march]);

    expect(fetch).toHaveBeenLastCalledWith(
      favouriteChainsPath,
      expect.objectContaining({
        method: "PUT",
        body: JSON.stringify([march]),
        headers: expect.objectContaining({ "X-CSRF": "1" }),
      }),
    );
  });

  it("report a refused save", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 400 })),
    );

    await expect(gatewayFavouriteChainStore.save([march])).rejects.toThrow(/status 400/);
  });

  it("ignore what this browser kept that is not a chain", async () => {
    window.localStorage.setItem(
      favouriteChainsStorageKey,
      JSON.stringify([
        null,
        3,
        { underlyingSymbol: 5, expiryDate: "2026-12-25" },
        { underlyingSymbol: "BTC" },
        { underlyingSymbol: "BTC", expiryDate: "25/12/2026" },
        { underlyingSymbol: "BTC", expiryDate: "x2026-12-25" },
        { underlyingSymbol: "BTC", expiryDate: "2026-12-25x" },
        christmas,
      ]),
    );

    const { result } = renderHook(() => useFavouriteChains(startOfTheHour, storeHolding([])));

    expect(result.current.favourites).toEqual([christmas]);
    window.localStorage.setItem(favouriteChainsStorageKey, JSON.stringify({ underlyingSymbol: "BTC" }));
    expect(renderHook(() => useFavouriteChains(startOfTheHour, storeHolding([]))).result.current.favourites).toEqual(
      [],
    );
    window.localStorage.setItem(favouriteChainsStorageKey, "not json");
    expect(renderHook(() => useFavouriteChains(startOfTheHour, storeHolding([]))).result.current.favourites).toEqual(
      [],
    );
  });

  it("keep the twelve most recent favourites, from this browser as from the gateway", async () => {
    const fourteen = Array.from({ length: 14 }, (_, index) => ({
      underlyingSymbol: `U${index}`,
      expiryDate: "2026-12-25",
    }));
    window.localStorage.setItem(favouriteChainsStorageKey, JSON.stringify(fourteen));

    const local = renderHook(() => useFavouriteChains(startOfTheHour, storeHolding([])));
    expect(local.result.current.favourites).toEqual(fourteen.slice(2));

    const fromGateway = renderHook(() => useFavouriteChains(startOfTheHour, storeHolding(fourteen)));
    await waitFor(() => expect(fromGateway.result.current.favourites[0]).toEqual(fourteen[2]));
    expect(fromGateway.result.current.favourites).toHaveLength(12);
  });

  it("save nothing when neither the gateway nor this browser has a favourite", async () => {
    const store = storeHolding([]);

    renderHook(() => useFavouriteChains(startOfTheHour, store));

    await waitFor(() => expect(store.read).toHaveBeenCalled());
    await Promise.resolve();
    expect(store.save).not.toHaveBeenCalled();
  });

  it("forget a gateway answer that arrives after the desk closed", async () => {
    window.localStorage.setItem(favouriteChainsStorageKey, JSON.stringify([march]));
    let answer: (saved: { underlyingSymbol: string; expiryDate: string }[]) => void = () => {};
    const store = {
      read: vi.fn(
        () => new Promise<{ underlyingSymbol: string; expiryDate: string }[]>((resolve) => (answer = resolve)),
      ),
      save: vi.fn(async () => {}),
    } satisfies FavouriteChainStore;

    const { unmount } = renderHook(() => useFavouriteChains(startOfTheHour, store));
    unmount();
    answer([]);
    await Promise.resolve();
    await Promise.resolve();

    expect(store.save).not.toHaveBeenCalled();
  });

  it.each([
    { change: "pinned", toggled: march, kept: [christmas, january, march] },
    { change: "unpinned", toggled: christmas, kept: [january] },
  ])("keep a chain $change while the saved ones were still being read, and lose none of them", async (example) => {
    window.localStorage.setItem(favouriteChainsStorageKey, JSON.stringify([christmas]));
    let answer: (saved: ChainSelection[]) => void = () => {};
    const store = {
      read: vi.fn(() => new Promise<ChainSelection[]>((resolve) => (answer = resolve))),
      save: vi.fn(async () => {}),
    } satisfies FavouriteChainStore;
    const { result } = renderHook(() => useFavouriteChains(startOfTheHour, store));

    act(() => result.current.toggle(example.toggled));
    await act(async () => answer([christmas, january]));

    expect(result.current.favourites).toEqual(example.kept);
    expect(store.save).toHaveBeenCalledExactlyOnceWith(example.kept);
  });

  it("are saved once the gateway failed to give them, when the trader changed them meanwhile", async () => {
    let refuse: (reason: Error) => void = () => {};
    const store = {
      read: vi.fn(() => new Promise<ChainSelection[]>((_resolve, reject) => (refuse = reject))),
      save: vi.fn(async () => {}),
    } satisfies FavouriteChainStore;
    const { result } = renderHook(() => useFavouriteChains(startOfTheHour, store));

    act(() => result.current.toggle(christmas));
    await act(async () => refuse(new Error("offline")));

    expect(result.current.favourites).toEqual([christmas]);
    expect(store.save).toHaveBeenCalledExactlyOnceWith([christmas]);
  });

  it("keep pinning when this browser refuses to store anything", async () => {
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("storage disabled");
    });
    const store = storeHolding([]);
    const { result } = renderHook(() => useFavouriteChains(startOfTheHour, store));

    act(() => result.current.toggle(christmas));

    expect(result.current.favourites).toEqual([christmas]);
    await waitFor(() => expect(store.save).toHaveBeenCalledWith([christmas]));
    vi.restoreAllMocks();
  });

  it("read only chains from the gateway, and nothing from an answer that is not a list", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(
        async () =>
          new Response(JSON.stringify([christmas, { underlyingSymbol: "BTC", expiryDate: "soon" }]), { status: 200 }),
      ),
    );
    expect(await gatewayFavouriteChainStore.read()).toEqual([christmas]);

    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify({ favourites: [christmas] }), { status: 200 })),
    );
    expect(await gatewayFavouriteChainStore.read()).toEqual([]);
  });

  it("follow a change made in another tab, keeping only valid chains", async () => {
    const [first, second] = twoTabs();
    const one = renderHook(() => useFavouriteChains(startOfTheHour, storeHolding([]), first));
    const other = renderHook(() => useFavouriteChains(startOfTheHour, storeHolding([]), second));
    await waitFor(() => expect(other.result.current.favourites).toEqual([]));

    act(() => one.result.current.toggle(christmas));
    expect(other.result.current.favourites).toEqual([christmas]);

    act(() => first.announce("favourite-chains", [march, { underlyingSymbol: "BTC" }]));
    expect(other.result.current.favourites).toEqual([march]);
    act(() => first.announce("favourite-chains", "everything"));
    expect(other.result.current.favourites).toEqual([march]);
  });
});
