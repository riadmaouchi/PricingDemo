import type { WorkspaceStore } from "@pricing/desk-kit/workspaces/useWorkspaces";
import { mostWorkspaces, type UserWorkspaces, userWorkspacesOf } from "@pricing/desk-kit/workspaces/workspaces";
import { copyTheStation, readyMadeWorkspaces, stationWidgetsOf, workspacesFromTheStation } from "./stationWorkspace";

function sequentialIds() {
  let next = 0;
  return () => `id-${++next}`;
}

const saved = (count: number): UserWorkspaces => ({
  activeWorkspaceId: "w0",
  workspaces: Array.from({ length: count }, (_, index) => ({ id: `w${index}`, name: `W${index}`, widgets: [] })),
});

function storeOf(read: () => Promise<UserWorkspaces | null>) {
  const store = { read, save: vi.fn<WorkspaceStore["save"]>(async () => {}) };
  const channel = { announce: vi.fn(), listen: () => () => {} };
  return { store, channel, copy: () => copyTheStation("Copy", store, channel, sequentialIds()) };
}

describe("a workspace made from the station", () => {
  it.each([
    ["station", stationWidgetsOf] as const,
    ...readyMadeWorkspaces.map(({ model, widgetsOf }) => [model, widgetsOf] as const),
  ])(
    "fills the twelve columns of the %s with blocks that do not overlap, and is read back as it is",
    (_, widgetsOf) => {
      const widgets = widgetsOf(sequentialIds());
      const cells = widgets.flatMap(({ x, y, width, height }) =>
        Array.from({ length: width * height }, (_, cell) => `${x + (cell % width)}:${y + Math.floor(cell / width)}`),
      );

      expect(new Set(cells).size).toBe(cells.length);
      expect(cells).toHaveLength(12 * Math.max(...widgets.map(({ y, height }) => y + height)));
      const saved = { activeWorkspaceId: "w", workspaces: [{ id: "w", name: "Mine", widgets }] };
      expect(userWorkspacesOf(saved)).toEqual(saved);
    },
  );

  it("is the first one of a trader, under the name given", () => {
    const first = workspacesFromTheStation("Mine", sequentialIds());

    expect(first.workspaces).toEqual([{ id: "id-1", name: "Mine", widgets: expect.any(Array) }]);
    expect(first.activeWorkspaceId).toBe("id-1");
  });

  it("is added after those the trader keeps, becomes the active one and is told to the other tabs", async () => {
    const { store, channel, copy } = storeOf(async () => saved(2));

    expect(await copy()).toBe("copied");

    const kept = store.save.mock.calls[0]?.[0];
    expect(kept?.workspaces.map((workspace) => workspace.name)).toEqual(["W0", "W1", "Copy"]);
    expect(kept?.activeWorkspaceId).toBe(kept?.workspaces[2]?.id);
    expect(kept?.workspaces[2]?.widgets).toHaveLength(5);
    expect(channel.announce).toHaveBeenCalledWith("workspaces", kept);
  });

  it("is the only one of a trader who kept none", async () => {
    const { store, copy } = storeOf(async () => null);

    expect(await copy()).toBe("copied");
    expect(store.save.mock.calls[0]?.[0].workspaces.map((workspace) => workspace.name)).toEqual(["Copy"]);
  });

  it("changes nothing beyond the most a trader may keep, nor when what is kept cannot be read", async () => {
    const full = storeOf(async () => saved(mostWorkspaces));
    expect(await full.copy()).toBe("tooMany");
    expect(full.store.save).not.toHaveBeenCalled();
    expect(full.channel.announce).not.toHaveBeenCalled();

    const silent = storeOf(async () => Promise.reject(new Error("gateway away")));
    await expect(silent.copy()).rejects.toThrow("gateway away");
    expect(silent.store.save).not.toHaveBeenCalled();
  });
});
