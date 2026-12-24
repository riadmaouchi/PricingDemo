// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderHook, waitFor } from "@testing-library/react";
import type { ReactNode } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  canMakePrices,
  canRequestPrices,
  mayAskTheAssistant,
  signInLocation,
  useSignedInTrader,
} from "./useSignedInTrader";

function withQueries(children: ReactNode) {
  return (
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      {children}
    </QueryClientProvider>
  );
}

describe("the signed-in trader", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("requests prices with the client role and makes prices with the trader role", () => {
    const both = { subject: "s", displayName: "Alice", deskRoles: ["client", "trader"] };

    expect([canRequestPrices(both), canMakePrices(both)]).toEqual([true, true]);
    expect([
      canRequestPrices({ ...both, deskRoles: ["trader"] }),
      canMakePrices({ ...both, deskRoles: ["client"] }),
    ]).toEqual([false, false]);
    expect([
      canRequestPrices({ subject: "s", displayName: "Old session" }),
      canMakePrices(null),
      canRequestPrices(undefined),
    ]).toEqual([false, false, false]);
  });

  it("asks the assistant only as a trader the gateway offers it to", () => {
    const trader = { subject: "s", displayName: "Alice", deskRoles: ["trader"], offersAssistant: true };

    expect(
      [
        trader,
        { ...trader, offersAssistant: false },
        { subject: "s", displayName: "Alice", deskRoles: ["trader"] },
        { ...trader, deskRoles: ["client"] },
        null,
      ].map(mayAskTheAssistant),
    ).toEqual([true, false, false, false, false]);
  });

  it("signs in through the gateway and comes back where it was", () => {
    expect(signInLocation("/chains?underlying=BTC&expiry=2026-12-25")).toBe(
      "/bff/login?returnUrl=%2Fchains%3Funderlying%3DBTC%26expiry%3D2026-12-25",
    );
  });

  it("is read from the gateway session, and is nobody when the gateway has no session", async () => {
    const fetch = vi.fn(
      async () =>
        new Response(JSON.stringify({ subject: "s", displayName: "Alice", deskRoles: ["trader"] }), { status: 200 }),
    );
    vi.stubGlobal("fetch", fetch);

    const signedIn = renderHook(() => useSignedInTrader(), { wrapper: ({ children }) => withQueries(children) });

    await waitFor(() =>
      expect(signedIn.result.current.data).toEqual({ subject: "s", displayName: "Alice", deskRoles: ["trader"] }),
    );
    expect(fetch).toHaveBeenCalledWith("/bff/user", { credentials: "same-origin" });
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 204 })),
    );
    const nobody = renderHook(() => useSignedInTrader(), { wrapper: ({ children }) => withQueries(children) });
    await waitFor(() => expect(nobody.result.current.data).toBeNull());
  });
});
