import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { ShortcutSheet } from "./ShortcutSheet";

describe("sheet of the keyboard shortcuts", () => {
  it("lists the palette, the sheet itself and the views of the trader with their keys", () => {
    render(<ShortcutSheet isOpen onOpenChange={vi.fn()} availableViews={["chain", "positions"]} />);

    const sheet = screen.getByRole("dialog", { name: i18next.t("palette.shortcuts.title") });
    const lines = Array.from(sheet.querySelectorAll(".shortcut-sheet-line"), (line) => [
      line.querySelector("dt")?.textContent,
      line.querySelector("kbd")?.textContent,
    ]);
    expect(lines).toEqual([
      [i18next.t("palette.shortcuts.palette"), i18next.t("palette.shortcuts.paletteKeys")],
      [i18next.t("palette.shortcuts.sheet"), "?"],
      [i18next.t("topBar.chainView"), "G C"],
      [i18next.t("topBar.positionsView"), "G P"],
    ]);
    expect(within(sheet).getByText(i18next.t("palette.shortcuts.hint"))).toBeInTheDocument();
  });

  it("shows nothing once closed", () => {
    render(<ShortcutSheet isOpen={false} onOpenChange={vi.fn()} availableViews={["chain"]} />);

    expect(screen.queryByRole("dialog")).toBeNull();
  });
});
