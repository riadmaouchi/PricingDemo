import { act, renderHook, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { DeskLayout, DeskLayoutStore } from "./deskLayout";
import { useDeskLayout } from "./useDeskLayout";

function storeOf(saved: DeskLayout | Error): DeskLayoutStore & { save: ReturnType<typeof vi.fn> } {
  return {
    read: vi.fn(async () => {
      if (saved instanceof Error) {
        throw saved;
      }
      return saved;
    }),
    save: vi.fn(async () => {}),
  };
}

describe("useDeskLayout", () => {
  it("reads the trader's layout and saves every change", async () => {
    const store = storeOf({ sidePanel: "sheets", sidePanelPercent: 40 });
    const { result } = renderHook(() => useDeskLayout(true, store));

    await waitFor(() => expect(result.current.layout.sidePanel).toBe("sheets"));
    act(() => result.current.change({ sidePanel: "positions", sidePanelPercent: 30 }));

    expect(result.current.layout).toEqual({ sidePanel: "positions", sidePanelPercent: 30 });
    expect(store.save).toHaveBeenCalledWith({ sidePanel: "positions", sidePanelPercent: 30 });
  });

  it("reads nothing for a client and keeps the default when the gateway cannot answer", async () => {
    const disabled = storeOf({ sidePanel: "sheets", sidePanelPercent: 40 });
    renderHook(() => useDeskLayout(false, disabled));
    expect(disabled.read).not.toHaveBeenCalled();

    const failing = storeOf(new Error("gateway down"));
    const { result } = renderHook(() => useDeskLayout(true, failing));
    await waitFor(() => expect(failing.read).toHaveBeenCalled());
    expect(result.current.layout.sidePanel).toBe("none");
  });
});
