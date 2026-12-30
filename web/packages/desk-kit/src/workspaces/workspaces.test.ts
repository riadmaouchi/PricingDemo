import { describe, expect, it } from "vitest";
import type { WidgetKind } from "./widgetKinds";
import {
  activateWorkspace,
  activeWorkspaceOf,
  addWidget,
  clientFirstWorkspaces,
  createWorkspace,
  deleteWorkspace,
  firstWorkspaces,
  mostWidgetsPerWorkspace,
  mostWorkspaces,
  nudgeWidget,
  placeWidgets,
  removeWidget,
  renameWorkspace,
  resetWorkspace,
  type UserWorkspaces,
  userWorkspacesOf,
  type WorkspaceWidget,
  widgetsInReadingOrder,
} from "./workspaces";

function sequentialIds() {
  let next = 0;
  return () => `id-${++next}`;
}

const morning: UserWorkspaces = {
  activeWorkspaceId: "morning",
  workspaces: [
    {
      id: "morning",
      name: "Morning",
      widgets: [
        { id: "chain", kind: "chain", x: 0, y: 0, width: 8, height: 16 },
        { id: "positions", kind: "positions", x: 8, y: 0, width: 4, height: 16 },
      ],
    },
    { id: "expiry", name: "Expiry", widgets: [] },
  ],
};

describe("workspaces of a user", () => {
  it("start on the designed cockpit: the inbox with its workbench beside the market, the chain above its smile", () => {
    expect(firstWorkspaces("Desk", sequentialIds())).toEqual({
      activeWorkspaceId: "id-1",
      workspaces: [
        {
          id: "id-1",
          name: "Desk",
          widgets: [
            { id: "id-2", kind: "quoteRequests", x: 0, y: 0, width: 5, height: 16 },
            { id: "id-3", kind: "chain", x: 5, y: 0, width: 7, height: 11 },
            { id: "id-4", kind: "smile", x: 5, y: 11, width: 7, height: 5 },
          ],
        },
      ],
    });
  });

  it("read back what the gateway kept, inside the grid, and nothing that is not a workspace", () => {
    expect(userWorkspacesOf(morning)).toEqual(morning);
    expect(
      userWorkspacesOf({
        activeWorkspaceId: "gone",
        workspaces: [
          {
            id: "a",
            name: "  A  ",
            widgets: [
              { id: "w", kind: "chain", x: 11, y: -3, width: 20, height: 99 },
              { id: "w", kind: "smile", x: 0, y: 0, width: 1, height: 1 },
              { id: "x", kind: "unknown", x: 0, y: 0, width: 1, height: 1 },
              { id: "y", kind: "smile", x: "0", y: 0, width: 1, height: 1 },
              null,
            ],
          },
          { id: "a", name: "Twice", widgets: [] },
          { id: "bad id", name: "B", widgets: [] },
          { id: "c", name: "   ", widgets: [] },
          { id: "d", name: "D", widgets: "none" },
        ],
      }),
    ).toEqual({
      activeWorkspaceId: "a",
      workspaces: [{ id: "a", name: "A", widgets: [{ id: "w", kind: "chain", x: 0, y: 0, width: 12, height: 40 }] }],
    });
    expect(userWorkspacesOf({ activeWorkspaceId: "a", workspaces: [] })).toBeNull();
    expect(userWorkspacesOf(null)).toBeNull();
    expect(userWorkspacesOf({ workspaces: "all" })).toBeNull();
  });

  it("are created active, renamed, switched and deleted, never down to none and never beyond ten", () => {
    const created = createWorkspace(morning, "  Late  ", "late");
    expect(created.activeWorkspaceId).toBe("late");
    expect(activeWorkspaceOf(created)).toEqual({ id: "late", name: "Late", widgets: [] });
    expect(createWorkspace(morning, "   ", "blank")).toBe(morning);

    const full = Array.from({ length: mostWorkspaces }, (_, index) => `w${index}`).reduce(
      (all, id) => createWorkspace(all, id, id),
      firstWorkspaces("First", sequentialIds()),
    );
    expect(full.workspaces).toHaveLength(mostWorkspaces);

    expect(renameWorkspace(morning, "expiry", " Christmas ").workspaces[1]?.name).toBe("Christmas");
    expect(renameWorkspace(morning, "expiry", "  ")).toBe(morning);
    expect(activateWorkspace(morning, "expiry").activeWorkspaceId).toBe("expiry");
    expect(activateWorkspace(morning, "nowhere")).toBe(morning);

    const deleted = deleteWorkspace(morning, "morning");
    expect(deleted.activeWorkspaceId).toBe("expiry");
    expect(deleteWorkspace(morning, "expiry").activeWorkspaceId).toBe("morning");
    expect(deleteWorkspace(deleted, "expiry")).toBe(deleted);
    expect(activeWorkspaceOf({ activeWorkspaceId: "gone", workspaces: morning.workspaces })?.id).toBe("morning");
  });

  it("gain widgets below the others, up to twelve, and lose the one removed", () => {
    const added = addWidget(morning, "markets", "markets");
    expect(activeWorkspaceOf(added).widgets.at(-1)).toEqual({
      id: "markets",
      kind: "markets",
      x: 0,
      y: 16,
      width: 6,
      height: 10,
    });
    expect(addWidget(activateWorkspace(morning, "expiry"), "smile", "s").workspaces[1]?.widgets).toEqual([
      { id: "s", kind: "smile", x: 0, y: 0, width: 6, height: 10 },
    ]);

    const full = Array.from({ length: mostWidgetsPerWorkspace }, (_, index) => `w${index}`).reduce(
      (all, id) => addWidget(all, "chain", id),
      activateWorkspace(morning, "expiry"),
    );
    expect(addWidget(full, "smile", "extra").workspaces[1]?.widgets).toHaveLength(mostWidgetsPerWorkspace);

    expect(activeWorkspaceOf(removeWidget(morning, "positions")).widgets.map((widget) => widget.id)).toEqual(["chain"]);
  });

  it("follow the grid when widgets are dragged or resized, and the keyboard one step at a time inside the grid", () => {
    const placed = placeWidgets(morning, [
      { i: "positions", x: 0, y: 16, w: 12, h: 8 },
      { i: "elsewhere", x: 1, y: 1, w: 1, h: 1 },
    ]);
    expect(activeWorkspaceOf(placed).widgets[1]).toEqual({
      id: "positions",
      kind: "positions",
      x: 0,
      y: 16,
      width: 12,
      height: 8,
    });
    expect(activeWorkspaceOf(placed).widgets[0]).toEqual(morning.workspaces[0]?.widgets[0]);

    const nudged = nudgeWidget(morning, "positions", { x: 1 });
    expect(activeWorkspaceOf(nudged).widgets[1]).toMatchObject({ x: 8, width: 4 });
    expect(
      activeWorkspaceOf(nudgeWidget(morning, "positions", { x: -1, y: 1, width: 1, height: -1 })).widgets[1],
    ).toEqual({
      id: "positions",
      kind: "positions",
      x: 7,
      y: 1,
      width: 5,
      height: 15,
    });
    expect(activeWorkspaceOf(nudgeWidget(morning, "chain", { width: -20, height: -20 })).widgets[0]).toMatchObject({
      width: 1,
      height: 1,
    });
    expect(activeWorkspaceOf(nudgeWidget(morning, "chain", {})).widgets[0]).toEqual(morning.workspaces[0]?.widgets[0]);
  });
});

describe("the portfolio of a client as a widget", () => {
  it("keeps a saved portfolio widget where the client placed it", () => {
    const saved = {
      activeWorkspaceId: "portfolio",
      workspaces: [
        {
          id: "portfolio",
          name: "Portfolio",
          widgets: [{ id: "cards", kind: "portfolio", x: 4, y: 2, width: 8, height: 20 }],
        },
      ],
    };

    expect(userWorkspacesOf(saved)?.workspaces[0]?.widgets).toEqual([
      { id: "cards", kind: "portfolio", x: 4, y: 2, width: 8, height: 20 },
    ]);
  });
});

describe("first workspaces of a client", () => {
  it("open on the designed trade page, then the designed portfolio page, each a whole workspace", () => {
    let next = 0;
    const all = clientFirstWorkspaces({ trade: "Trade", portfolio: "Portfolio" }, () => `id-${++next}`);

    expect(
      all.workspaces.map((workspace) => [
        workspace.name,
        workspace.widgets.map((widget) => [widget.kind, widget.x, widget.width]),
      ]),
    ).toEqual([
      ["Trade", [["chain", 0, 12]]],
      ["Portfolio", [["portfolio", 0, 12]]],
    ]);
    expect(all.activeWorkspaceId).toBe(all.workspaces[0]?.id);
    expect(
      new Set(all.workspaces.flatMap((workspace) => [workspace.id, ...workspace.widgets.map((widget) => widget.id)]))
        .size,
    ).toBe(4);
    expect(userWorkspacesOf(JSON.parse(JSON.stringify(all)))).toEqual(all);
  });

  it("reads widgets row by row, left to right within a row, without changing the layout", () => {
    const layout = [
      { id: "c", x: 4, y: 8 },
      { id: "b", x: 6, y: 0 },
      { id: "a", x: 0, y: 0 },
      { id: "d", x: 0, y: 8 },
    ];

    expect(widgetsInReadingOrder(layout).map((widget) => widget.id)).toEqual(["a", "b", "d", "c"]);
    expect(layout.map((widget) => widget.id)).toEqual(["c", "b", "a", "d"]);
  });
});

describe("reset of a workspace", () => {
  const widget = (id: string, kind: "chain" | "smile" | "positions") => ({ id, kind, x: 0, y: 0, width: 4, height: 4 });
  const mine = {
    activeWorkspaceId: "a",
    workspaces: [
      { id: "a", name: "Trade", widgets: [widget("x", "smile")] },
      { id: "b", name: "Mine", widgets: [widget("y", "positions")] },
      { id: "c", name: "Third", widgets: [] },
    ],
  };
  const defaults = {
    activeWorkspaceId: "d1",
    workspaces: [
      { id: "d1", name: "Portfolio", widgets: [widget("p", "positions")] },
      { id: "d2", name: "Trade", widgets: [widget("t", "chain")] },
    ],
  };

  it("takes the starting widgets of the workspace of the same name, else of the same place, else of the first", () => {
    expect(resetWorkspace(mine, "a", defaults).workspaces[0]?.widgets).toEqual([widget("t", "chain")]);
    expect(resetWorkspace(mine, "b", defaults).workspaces[1]?.widgets).toEqual([widget("t", "chain")]);
    expect(resetWorkspace(mine, "c", defaults).workspaces[2]?.widgets).toEqual([widget("p", "positions")]);
  });

  it("keeps the name, the id and the other workspaces, and changes nothing for an unknown workspace or no defaults", () => {
    const reset = resetWorkspace(mine, "a", defaults);
    expect([reset.workspaces[0]?.id, reset.workspaces[0]?.name]).toEqual(["a", "Trade"]);
    expect(reset.workspaces.slice(1)).toEqual(mine.workspaces.slice(1));
    expect(resetWorkspace(mine, "unknown", defaults)).toBe(mine);
    expect(resetWorkspace(mine, "a", { activeWorkspaceId: "", workspaces: [] })).toBe(mine);
  });

  it("shows a block that answers requests once per workspace, a chain as often as asked", () => {
    const empty: UserWorkspaces = { activeWorkspaceId: "w", workspaces: [{ id: "w", name: "W", widgets: [] }] };
    const twice = (kind: WidgetKind) => addWidget(addWidget(empty, kind, "first"), kind, "second").workspaces[0];

    for (const kind of ["sheets", "quoteRequests", "openRequests", "ticket", "hedges", "risk", "alerts"] as const) {
      expect(twice(kind)?.widgets).toHaveLength(1);
    }
    for (const kind of ["chain", "smile", "positions", "underlyingPositions", "greeks", "result", "markets"] as const) {
      expect(twice(kind)?.widgets).toHaveLength(2);
    }
  });

  it("creates a workspace with the blocks of a model, or empty", () => {
    const widgets: WorkspaceWidget[] = [{ id: "t", kind: "ticket", x: 9, y: 0, width: 3, height: 20 }];
    expect(createWorkspace(morning, "Copy", "copy", widgets)).toMatchObject({
      activeWorkspaceId: "copy",
      workspaces: [...morning.workspaces, { id: "copy", name: "Copy", widgets }],
    });
    expect(createWorkspace(morning, "Empty", "empty").workspaces.at(-1)?.widgets).toEqual([]);
  });
});
