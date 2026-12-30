import type { HubConnection } from "@microsoft/signalr";
import { act, renderHook, waitFor } from "@testing-library/react";
import { StrictMode } from "react";
import { describe, expect, it, vi } from "vitest";
import type { SharedHubConnection } from "./sharedHubConnection";
import type { TraderBoardMessage } from "./traderBoard";
import { traderBoardMessage } from "./traderBoardMessages.testkit";
import { type ChainSelection, useOptionChainStream } from "./useOptionChainStream";

const christmas: ChainSelection = { underlyingSymbol: "BTC", expiryDate: "2026-12-25" };
const january: ChainSelection = { underlyingSymbol: "BTC", expiryDate: "2027-01-29" };

function hubAnsweringLater() {
  const attempts: PromiseWithResolvers<HubConnection>[] = [];
  const stopped = vi.fn();
  const hub = {
    connected: () => {
      const attempt = Promise.withResolvers<HubConnection>();
      attempts.push(attempt);
      return attempt.promise;
    },
    onReconnecting: () => stopped,
    onReconnected: () => stopped,
    onClosed: () => stopped,
  } as unknown as SharedHubConnection;
  return { hub, attempts, stopped };
}

function connectionStreaming() {
  const disposed = vi.fn();
  const observers: { complete: () => void; next: (message: TraderBoardMessage) => void }[] = [];
  const stream = vi.fn(() => ({
    subscribe: (observer: (typeof observers)[number]) => {
      observers.push(observer);
      return { dispose: disposed };
    },
  }));
  return { connection: { stream } as unknown as HubConnection, stream, observers, disposed };
}

const settled = () => act(async () => undefined);

describe("useOptionChainStream", () => {
  it("shows the board of a component that React mounts twice, as it does during development", async () => {
    const { hub, attempts } = hubAnsweringLater();
    const { connection, observers } = connectionStreaming();
    const { result } = renderHook(() => useOptionChainStream(christmas, hub), { wrapper: StrictMode });

    for (const attempt of attempts) {
      attempt.resolve(connection);
    }
    await settled();
    act(() => observers.at(-1)?.next(traderBoardMessage({})));

    await waitFor(() => expect(result.current.board?.UnderlyingSymbol).toBe("BTC"));
  });

  it("says the chain on screen is disconnected when its hub cannot be reached", async () => {
    const { hub, attempts } = hubAnsweringLater();
    const { result } = renderHook(() => useOptionChainStream(christmas, hub));
    expect(result.current.status).toBe("connecting");

    attempts[0]?.reject(new Error("the hub is unreachable"));

    await waitFor(() => expect(result.current.status).toBe("disconnected"));
  });

  it("keeps the state of the new chain when the connection of the chain left behind fails late", async () => {
    const { hub, attempts } = hubAnsweringLater();
    const { result, rerender } = renderHook(({ selection }) => useOptionChainStream(selection, hub), {
      initialProps: { selection: christmas },
    });

    rerender({ selection: january });
    attempts[0]?.reject(new Error("the hub is unreachable"));
    await settled();

    expect(result.current.status).toBe("connecting");
  });

  it("opens no stream for a chain left before the hub answered", async () => {
    const { hub, attempts, stopped } = hubAnsweringLater();
    const { connection, stream } = connectionStreaming();
    const { unmount } = renderHook(() => useOptionChainStream(christmas, hub));

    unmount();
    attempts[0]?.resolve(connection);
    await settled();

    expect(stream).not.toHaveBeenCalled();
    expect(stopped).toHaveBeenCalledTimes(3);
  });

  it("streams the selected chain and stops when it is left", async () => {
    const { hub, attempts } = hubAnsweringLater();
    const { connection, stream, observers, disposed } = connectionStreaming();
    const { result, unmount } = renderHook(() => useOptionChainStream(christmas, hub));

    attempts[0]?.resolve(connection);
    await waitFor(() => expect(stream).toHaveBeenCalledWith("StreamTheoreticalValues", "BTC", "2026-12-25"));
    act(() => observers[0]?.complete());
    expect(result.current.status).toBe("disconnected");
    unmount();

    expect(disposed).toHaveBeenCalledOnce();
  });
});
