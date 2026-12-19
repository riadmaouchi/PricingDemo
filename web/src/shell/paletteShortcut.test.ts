import { isPaletteShortcut } from "./paletteShortcut";

const key = (pressed: string, modifiers: Partial<{ metaKey: boolean; ctrlKey: boolean; altKey: boolean }> = {}) => ({
  key: pressed,
  metaKey: false,
  ctrlKey: false,
  altKey: false,
  ...modifiers,
});

describe("palette shortcut", () => {
  it("opens with Cmd+K on a Mac and Ctrl+K elsewhere", () => {
    expect(isPaletteShortcut(key("k", { metaKey: true }))).toBe(true);
    expect(isPaletteShortcut(key("K", { ctrlKey: true }))).toBe(true);
  });

  it("ignores K alone, another key and Alt combinations", () => {
    expect(isPaletteShortcut(key("k"))).toBe(false);
    expect(isPaletteShortcut(key("j", { metaKey: true }))).toBe(false);
    expect(isPaletteShortcut(key("k", { ctrlKey: true, altKey: true }))).toBe(false);
  });
});
