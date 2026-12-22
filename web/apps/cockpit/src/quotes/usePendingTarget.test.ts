import { act, renderHook } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { usePendingTarget } from "./usePendingTarget";

describe("a target the trader asked for and the server has not confirmed yet", () => {
  it("shows the target at once and keeps it until the server confirms it", async () => {
    const { result, rerender } = renderHook(({ confirmed }) => usePendingTarget(confirmed), {
      initialProps: { confirmed: 1 },
    });

    await act(async () => {
      await result.current.aimAt(3, Promise.resolve());
    });
    expect(result.current).toMatchObject({ shown: 3, isPending: true });

    rerender({ confirmed: 2 });
    expect(result.current.shown).toBe(3);

    rerender({ confirmed: 3 });
    expect(result.current).toMatchObject({ shown: 3, isPending: false });
  });

  it("goes back to what the server holds when the change is refused, and tells the caller", async () => {
    const { result } = renderHook(() => usePendingTarget(1));
    let refusal: unknown = null;

    await act(async () => {
      await result.current.aimAt(3, Promise.reject(new Error("refused"))).catch((error: unknown) => {
        refusal = error;
      });
    });

    expect(result.current).toMatchObject({ shown: 1, isPending: false });
    expect(refusal).toEqual(new Error("refused"));
  });

  it("keeps a newer target when an older change is refused after it", async () => {
    const { result } = renderHook(() => usePendingTarget(1));
    let refuseFirst: (reason: Error) => void = () => {};
    const first = new Promise((_, reject) => {
      refuseFirst = reject;
    });

    await act(async () => {
      void result.current.aimAt(2, first).catch(() => undefined);
      void result.current.aimAt(3, new Promise(() => {}));
    });
    await act(async () => {
      refuseFirst(new Error("refused"));
      await Promise.resolve();
    });

    expect(result.current.shown).toBe(3);
  });

  it("compares targets with the rule it is given", () => {
    const sameSpread = (left: { half: number }, right: { half: number }) => left.half === right.half;
    const { result, rerender } = renderHook(({ confirmed }) => usePendingTarget(confirmed, sameSpread), {
      initialProps: { confirmed: { half: 1 } },
    });

    act(() => {
      void result.current.aimAt({ half: 2 }, new Promise(() => {}));
    });
    rerender({ confirmed: { half: 2 } });

    expect(result.current.isPending).toBe(false);
  });
});
