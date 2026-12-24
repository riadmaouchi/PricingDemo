import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderHook, waitFor } from "@testing-library/react";
import { createElement, type ReactNode } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { useAssistantStatus } from "./useAssistantStatus";

function statusRead(isTrader: boolean, answer: () => Response) {
  const gateway = vi.fn(async (_path: string) => answer());
  vi.stubGlobal("fetch", gateway);
  const client = new QueryClient();
  const { result } = renderHook(() => useAssistantStatus(isTrader), {
    wrapper: ({ children }: { children: ReactNode }) => createElement(QueryClientProvider, { client }, children),
  });
  return { gateway, result, settled: () => waitFor(() => expect(client.isFetching()).toBe(0)) };
}

const status = { isOn: true, tokensSpentToday: 12, dailyTokens: 500_000 };

describe("assistant status", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("is told to a trader while the assistant is on", async () => {
    const { gateway, result } = statusRead(true, () => Response.json(status));

    await waitFor(() => expect(result.current).toEqual(status));
    expect(gateway.mock.calls.map(([path]) => path)).toEqual(["/api/trader-agent/assistant"]);
  });

  it.each([
    ["off", () => Response.json({ ...status, isOn: false })],
    ["not deployed", () => new Response(null, { status: 404 })],
  ])("offers nothing when the assistant is %s, and asks once", async (_, answer) => {
    const { gateway, result, settled } = statusRead(true, answer);

    await waitFor(() => expect(gateway).toHaveBeenCalled());
    await settled();
    expect(result.current).toBeNull();
    expect(gateway).toHaveBeenCalledTimes(1);
  });

  it("is never asked for somebody who makes no price", () => {
    const { gateway, result } = statusRead(false, () => Response.json(status));

    expect(result.current).toBeNull();
    expect(gateway).not.toHaveBeenCalled();
  });
});
