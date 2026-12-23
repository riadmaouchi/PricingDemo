import { describe, expect, it } from "vitest";
import {
  chordWindowInMilliseconds,
  noShortcutPending,
  readShortcut,
  type ShortcutEvent,
  viewShortcutKeys,
  viewShortcutOf,
} from "./deskShortcuts";
import { allDeskViews } from "./TopBar";

const key = (pressed: string, modifiers: Partial<ShortcutEvent> = {}): ShortcutEvent => ({
  key: pressed,
  metaKey: false,
  ctrlKey: false,
  altKey: false,
  target: null,
  ...modifiers,
});

describe("shortcuts of the desk", () => {
  it("gives each view its own letter after G", () => {
    expect(new Set(Object.values(viewShortcutKeys)).size).toBe(allDeskViews.length + 1);
    expect(viewShortcutOf("positions")).toBe("G P");
  });

  it("opens a view with G then its letter within a second, only among the views of the trader", () => {
    const pressed = readShortcut(noShortcutPending, key("g"), 1_000, allDeskViews);
    expect(pressed.command).toBeNull();

    expect(readShortcut(pressed.state, key("P"), 1_000 + chordWindowInMilliseconds, allDeskViews).command).toEqual({
      kind: "view",
      view: "positions",
    });
    expect(readShortcut(pressed.state, key("p"), 1_001 + chordWindowInMilliseconds, allDeskViews).command).toBeNull();
    expect(readShortcut(pressed.state, key("p"), 1_100, ["chain", "markets"]).command).toBeNull();
    expect(readShortcut(pressed.state, key("x"), 1_100, allDeskViews)).toEqual({
      state: noShortcutPending,
      command: null,
    });
  });

  it("opens the palette with Cmd or Ctrl K and the shortcuts with ?", () => {
    expect(readShortcut(noShortcutPending, key("k", { metaKey: true }), 0, allDeskViews).command).toEqual({
      kind: "palette",
    });
    expect(readShortcut(noShortcutPending, key("K", { ctrlKey: true }), 0, allDeskViews).command).toEqual({
      kind: "palette",
    });
    expect(
      readShortcut(noShortcutPending, key("k", { ctrlKey: true, altKey: true }), 0, allDeskViews).command,
    ).toBeNull();
    expect(readShortcut(noShortcutPending, key("?"), 0, allDeskViews).command).toEqual({ kind: "shortcuts" });
  });

  it("leaves the keys alone while the trader types or holds a modifier", () => {
    const input = document.createElement("input");
    const pending = { leaderPressedAt: 0 };

    expect(readShortcut(pending, key("p", { target: input }), 10, allDeskViews)).toEqual({
      state: noShortcutPending,
      command: null,
    });
    expect(readShortcut(noShortcutPending, key("?", { target: input }), 10, allDeskViews).command).toBeNull();
    expect(readShortcut(pending, key("p", { altKey: true }), 10, allDeskViews).command).toBeNull();
    const combobox = document.createElement("div");
    combobox.setAttribute("role", "combobox");
    expect(readShortcut(noShortcutPending, key("?", { target: combobox }), 10, allDeskViews).command).toBeNull();
    const editable = document.createElement("div");
    editable.setAttribute("contenteditable", "true");
    expect(readShortcut(noShortcutPending, key("g", { target: editable }), 10, allDeskViews).state).toEqual(
      noShortcutPending,
    );
  });
});
