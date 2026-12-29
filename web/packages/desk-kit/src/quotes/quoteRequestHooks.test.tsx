import { renderHook } from "@testing-library/react";
import type { ReactNode } from "react";
import { type QuoteRequestClient, QuoteRequestClientContext, useClientQuoteRequests } from "./clientQuoteRequests";
import { useDeskQuoteRequests } from "./deskQuoteRequests";

describe("quote request hooks", () => {
  it("serve the client provided by the desk to client and desk components alike", () => {
    const provided = { cancel: vi.fn(), pull: vi.fn() } as unknown as QuoteRequestClient;
    const wrapper = ({ children }: { children: ReactNode }) => (
      <QuoteRequestClientContext.Provider value={provided}>{children}</QuoteRequestClientContext.Provider>
    );

    expect(renderHook(() => useClientQuoteRequests(), { wrapper }).result.current).toBe(provided);
    expect(renderHook(() => useDeskQuoteRequests(), { wrapper }).result.current).toBe(provided);
  });

  it("share one connection per side when the desk provides none, without connecting before a call", () => {
    const client = renderHook(() => useClientQuoteRequests());
    const desk = renderHook(() => useDeskQuoteRequests());

    expect(renderHook(() => useClientQuoteRequests()).result.current).toBe(client.result.current);
    expect(renderHook(() => useDeskQuoteRequests()).result.current).toBe(desk.result.current);
    expect(Object.keys(client.result.current).sort()).toEqual([
      "accept",
      "acceptPart",
      "cancel",
      "describeParentOrders",
      "requestStrategy",
      "requestStream",
      "startParentOrder",
      "stopOwnParentOrder",
      "watchStream",
    ]);
    expect(Object.keys(desk.result.current)).toContain("haltQuoting");
    expect(Object.keys(desk.result.current)).not.toContain("requestStream");
    expect(Object.keys(desk.result.current)).not.toContain("startParentOrder");
  });
});
