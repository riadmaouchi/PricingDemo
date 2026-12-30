import { type UserWorkspaces, userWorkspacesOf } from "@pricing/desk-kit/workspaces/workspaces";
import { describe, expect, it } from "vitest";
import { canBeLinked, chainOfGroup, groupOf, linkWidget, showInGroup } from "./linkedWidgets";

const bitcoin = { underlyingSymbol: "BTC", expiryDate: "2027-01-29" };
const ether = { underlyingSymbol: "ETH", expiryDate: "2027-02-26" };

const place = { x: 0, y: 0, width: 6, height: 5 };
const desk: UserWorkspaces = {
  activeWorkspaceId: "desk",
  workspaces: [
    {
      id: "desk",
      name: "Desk",
      widgets: [
        { id: "chain", kind: "chain", ...place },
        { id: "smile", kind: "smile", ...place },
      ],
    },
    { id: "other", name: "Other", widgets: [{ id: "chain", kind: "chain", ...place }] },
  ],
};

const active = (all: UserWorkspaces) => all.workspaces[0] as UserWorkspaces["workspaces"][number];

describe("widgets linked by colour", () => {
  it("starts a colour on the chain of the screen, and leaves the other workspaces alone", () => {
    const linked = linkWidget(desk, "chain", "blue", bitcoin);

    expect(active(linked).widgets.map(groupOf)).toEqual(["blue", null]);
    expect(chainOfGroup(active(linked), "blue")).toMatchObject(bitcoin);
    expect(chainOfGroup(active(linked), "orange")).toBeNull();
    expect(linked.workspaces[1]).toBe(desk.workspaces[1]);
  });

  it("gives a widget joining a colour the chain the colour already shows", () => {
    const linked = showInGroup(linkWidget(desk, "chain", "blue", bitcoin), "desk", "blue", ether);
    const joined = linkWidget(linked, "smile", "blue", bitcoin);

    expect(active(joined).widgets.map(groupOf)).toEqual(["blue", "blue"]);
    expect(chainOfGroup(active(joined), "blue")).toMatchObject(ether);
    expect(active(joined).chains).toHaveLength(1);
  });

  it("changes the chain of one colour only, and nothing when it is the same", () => {
    const blue = linkWidget(desk, "chain", "blue", bitcoin);
    const both = linkWidget(blue, "smile", "violet", bitcoin);
    const moved = showInGroup(both, "desk", "violet", ether);

    expect(chainOfGroup(active(moved), "blue")).toMatchObject(bitcoin);
    expect(chainOfGroup(active(moved), "violet")).toMatchObject(ether);
    expect(showInGroup(moved, "desk", "violet", { ...ether })).toBe(moved);
    expect(showInGroup(moved, "desk", "violet", { ...ether, expiryDate: "" })).not.toBe(moved);
  });

  it("changes the chain of a colour in the workspace named, whichever is on screen", () => {
    const elsewhere = showInGroup(desk, "other", "blue", ether);

    expect(chainOfGroup(elsewhere.workspaces[1] as (typeof elsewhere.workspaces)[number], "blue")).toMatchObject(ether);
    expect(elsewhere.workspaces[0]).toBe(desk.workspaces[0]);
  });

  it("puts a widget back on the chain of the screen", () => {
    const released = linkWidget(linkWidget(desk, "chain", "blue", bitcoin), "chain", null, bitcoin);

    expect(active(released).widgets[0]).toEqual({ id: "chain", kind: "chain", ...place });
  });

  it("links only what follows one chain, on a colour it knows", () => {
    expect((["chain", "smile", "underlyingPositions", "greeks", "result", "hedges"] as const).every(canBeLinked)).toBe(
      true,
    );
    expect(canBeLinked("ticket")).toBe(false);
    expect(groupOf({ id: "w", kind: "ticket", ...place, group: "blue" })).toBeNull();
    expect(groupOf({ id: "w", kind: "chain", ...place, group: "green" })).toBeNull();
  });

  it("reads back the colours it saved and ignores a chain it cannot read", () => {
    const linked = linkWidget(desk, "chain", "blue", bitcoin);
    expect(userWorkspacesOf(JSON.parse(JSON.stringify(linked)))).toEqual(linked);

    const [first] = desk.workspaces;
    const damaged = userWorkspacesOf({
      activeWorkspaceId: "desk",
      workspaces: [
        {
          ...first,
          chains: [
            null,
            { group: "green", ...bitcoin },
            { group: "blue", underlyingSymbol: "", expiryDate: "" },
            { group: "blue", underlyingSymbol: 3, expiryDate: "" },
            { group: "blue", underlyingSymbol: "BTC" },
          ],
        },
      ],
    });
    expect(chainOfGroup(active(damaged as UserWorkspaces), "blue")).toBeNull();
    expect(userWorkspacesOf({ ...desk, workspaces: [{ ...first, chains: "none" }] })?.workspaces[0]).toEqual(first);
  });
});
