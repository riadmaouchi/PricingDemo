// @vitest-environment jsdom
import { act, renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { reasonOf, useTicker } from "./useTicker";

describe("the ticker", () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(Date.UTC(2026, 10, 28, 9, 0, 0));
  });
  afterEach(() => vi.useRealTimers());

  it("advances at its interval while it ticks and stops when it no longer does", () => {
    const ticker = renderHook(({ isTicking }) => useTicker(isTicking, 100), { initialProps: { isTicking: true } });
    const start = ticker.result.current;

    act(() => vi.advanceTimersByTime(250));
    expect(ticker.result.current - start).toBe(200);

    ticker.rerender({ isTicking: false });
    const stopped = ticker.result.current;
    act(() => vi.advanceTimersByTime(500));
    expect(ticker.result.current).toBe(stopped);
  });

  it("starts from the current time when it starts ticking again", () => {
    const ticker = renderHook(({ isTicking }) => useTicker(isTicking, 100), { initialProps: { isTicking: false } });
    act(() => vi.advanceTimersByTime(1_000));

    ticker.rerender({ isTicking: true });

    expect(ticker.result.current).toBe(Date.UTC(2026, 10, 28, 9, 0, 1));
  });

  it("stops its timer when it goes away", () => {
    const ticker = renderHook(() => useTicker(true, 100));

    ticker.unmount();

    expect(vi.getTimerCount()).toBe(0);
  });
});

describe("a failure reason", () => {
  it("keeps the message of the hub without the exception type", () => {
    expect(
      reasonOf(
        new Error(
          "An unexpected error occurred invoking 'Accept' on the server. HubException: Side Hold is neither Buy nor Sell.",
        ),
      ),
    ).toBe("Side Hold is neither Buy nor Sell.");
    expect(reasonOf(new Error("Network down"))).toBe("Network down");
    expect(reasonOf("plain text")).toBe("plain text");
  });
});
