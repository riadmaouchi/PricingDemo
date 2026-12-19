import { act, renderHook } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { deskPreferenceChannel, preferenceChannelOver, usePreferenceFromOtherTabs } from "./preferenceChannel";
import { twoTabs } from "./preferenceChannel.testkit";

const asNumber = (value: unknown) => (typeof value === "number" ? value : null);

describe("preferences shared by the tabs of a browser", () => {
  it("applies what another tab announced, of its own kind only and only once read as valid", () => {
    const [first, second] = twoTabs();
    const applied = vi.fn();
    const { unmount } = renderHook(() => usePreferenceFromOtherTabs("threshold", asNumber, applied, second));

    act(() => first.announce("threshold", 3));
    act(() => first.announce("threshold", "three"));
    act(() => first.announce("other", 4));
    act(() => second.announce("threshold", 5));
    unmount();
    act(() => first.announce("threshold", 6));

    expect(applied.mock.calls).toEqual([[3]]);
  });

  it("ignores messages that are not preferences and does nothing without a channel", () => {
    const listeners = new Set<(event: { data: unknown }) => void>();
    const channel = preferenceChannelOver({
      postMessage: () => {},
      addEventListener: (_type, listener) => listeners.add(listener),
      removeEventListener: (_type, listener) => listeners.delete(listener),
    });
    const applied = vi.fn();
    const stop = channel.listen("threshold", applied);
    for (const listener of listeners) {
      listener({ data: "threshold" });
      listener({ data: null });
      listener({ data: { kind: 3, value: 1 } });
    }
    stop();
    expect(listeners.size).toBe(0);

    const absent = preferenceChannelOver(null);
    absent.announce("threshold", 1);
    absent.listen("threshold", applied)();
    deskPreferenceChannel.announce("threshold", 1);
    expect(applied).not.toHaveBeenCalled();
  });
});
