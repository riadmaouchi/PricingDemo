import { act, renderHook, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { twoTabs } from "../realtime/preferenceChannel.testkit";
import { useWorkspaces, type WorkspaceStore } from "./useWorkspaces";
import { renameWorkspace, type UserWorkspaces } from "./workspaces";

const saved: UserWorkspaces = { activeWorkspaceId: "a", workspaces: [{ id: "a", name: "A", widgets: [] }] };

function storeHolding(workspaces: UserWorkspaces | null | Error): WorkspaceStore & { save: ReturnType<typeof vi.fn> } {
  return {
    read: vi.fn(async () => {
      if (workspaces instanceof Error) {
        throw workspaces;
      }
      return workspaces;
    }),
    save: vi.fn(async () => {}),
  };
}

function sequentialIds() {
  let next = 0;
  return () => `id-${++next}`;
}

describe("useWorkspaces", () => {
  it("reads the workspaces the gateway kept and saves every change, never an unchanged one", async () => {
    const store = storeHolding(saved);
    const { result } = renderHook(() => useWorkspaces("Mine", null, store, sequentialIds()));
    await waitFor(() => expect(result.current.workspaces).toEqual(saved));

    act(() => result.current.change((current) => renameWorkspace(current, "a", "Renamed")));
    act(() => result.current.change((current) => current));

    expect(result.current.workspaces?.workspaces[0]?.name).toBe("Renamed");
    expect(store.save).toHaveBeenCalledTimes(1);
  });

  it("starts a first workspace from the view kept beside the chain when the gateway has none or cannot answer", async () => {
    const empty = storeHolding(null);
    const first = renderHook(() => useWorkspaces("Mine", "positions", empty, sequentialIds()));
    await waitFor(() => expect(first.result.current.workspaces?.workspaces[0]?.name).toBe("Mine"));
    expect(first.result.current.workspaces?.workspaces[0]?.widgets.map((widget) => widget.kind)).toEqual([
      "chain",
      "positions",
    ]);
    expect(empty.save).toHaveBeenCalledTimes(1);

    const failing = storeHolding(new Error("gateway down"));
    const second = renderHook(() => useWorkspaces("Mine", null, failing, sequentialIds()));
    await waitFor(() => expect(second.result.current.workspaces?.workspaces[0]?.widgets).toHaveLength(1));
  });

  it("changes nothing before the workspaces are read", () => {
    const store = { read: () => new Promise<UserWorkspaces | null>(() => {}), save: vi.fn(async () => {}) };
    const { result } = renderHook(() => useWorkspaces("Mine", null, store, sequentialIds()));

    act(() => result.current.change((current) => renameWorkspace(current, "a", "Renamed")));

    expect(result.current.workspaces).toBeNull();
    expect(store.save).not.toHaveBeenCalled();
  });

  it("follows the workspaces changed in another tab and ignores what is not one", async () => {
    const [first, second] = twoTabs();
    const one = renderHook(() => useWorkspaces("Mine", null, storeHolding(saved), sequentialIds(), first));
    const other = renderHook(() => useWorkspaces("Mine", null, storeHolding(saved), sequentialIds(), second));
    await waitFor(() => expect(one.result.current.workspaces).toEqual(saved));
    await waitFor(() => expect(other.result.current.workspaces).toEqual(saved));

    act(() => one.result.current.change((current) => renameWorkspace(current, "a", "Renamed")));
    expect(other.result.current.workspaces?.workspaces[0]?.name).toBe("Renamed");

    act(() => first.announce("workspaces", { workspaces: [] }));
    expect(other.result.current.workspaces?.workspaces[0]?.name).toBe("Renamed");
  });
});
