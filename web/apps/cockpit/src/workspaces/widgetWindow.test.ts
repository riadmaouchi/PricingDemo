import { describe, expect, it } from "vitest";
import { deskLocationOf } from "../shell/deskPaths";
import { opensInAWindow, widgetAt, widgetPathOf } from "./widgetWindow";

const ether = { underlyingSymbol: "ETH", expiryDate: "2027-02-26" };

describe("address of a widget in its own window", () => {
  it("names the chain of the screen it was opened from, and reads it back", () => {
    const widget = { workspaceId: "w-1a2b", kind: "smile", group: null } as const;

    expect(widgetPathOf(widget, ether)).toBe("/widget/w-1a2b/smile/screen/ETH/2027-02-26");
    expect(widgetAt(widgetPathOf(widget, ether))).toEqual({ widget, chain: ether });
    expect(widgetAt(widgetPathOf(widget, { ...ether, expiryDate: "" }))).toEqual({
      widget,
      chain: { ...ether, expiryDate: "" },
    });
    expect(widgetAt("/widget/w-1a2b/smile/screen")).toEqual({ widget, chain: null });
  });

  it("names a colour alone, since the chain of a colour is kept with the workspace", () => {
    const widget = { workspaceId: "desk", kind: "chain", group: "orange" } as const;

    expect(widgetPathOf(widget, ether)).toBe("/widget/desk/chain/orange");
    expect(widgetAt("/widget/desk/chain/orange")).toEqual({ widget, chain: null });
  });

  it("opens the workspaces of the cockpit", () => {
    expect(deskLocationOf("/widget/desk/chain/screen/ETH/2027-02-26")).toEqual({
      view: "workspaces",
      selection: ether,
      widget: { workspaceId: "desk", kind: "chain", group: null },
    });
  });

  it("leaves in the workspace what is read beside another widget", () => {
    expect(opensInAWindow("ticket")).toBe(false);
    expect(opensInAWindow("openRequests")).toBe(false);
    expect(opensInAWindow("risk")).toBe(true);
  });

  it.each([
    "/workspaces",
    "/widget/desk",
    "/widget/desk/chain",
    "/widget/desk/unknown/blue",
    "/widget/desk/ticket/screen",
    "/widget/desk/chain/green",
  ])("knows nothing of %s", (pathname) => expect(widgetAt(pathname)).toBeNull());
});
