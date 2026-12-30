import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { ShortcutSheet } from "./ShortcutSheet";

describe("sheet of the keyboard shortcuts", () => {
  it("lists the keys of a request when requests are answered from the station only", () => {
    render(<ShortcutSheet isOpen onOpenChange={vi.fn()} availableViews={["station"]} />);

    expect(screen.getByText(i18next.t("palette.shortcuts.hedge"))).toBeInTheDocument();
  });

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
      [i18next.t("deskViews.chain"), "G C"],
      [i18next.t("deskViews.positions"), "G P"],
    ]);
    expect(within(sheet).getByText(i18next.t("palette.shortcuts.hint"))).toBeInTheDocument();
  });

  it("shows nothing once closed", () => {
    render(<ShortcutSheet isOpen={false} onOpenChange={vi.fn()} availableViews={["chain"]} />);

    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("lists the keys of the request inbox to a trader who has it", () => {
    render(<ShortcutSheet isOpen onOpenChange={vi.fn()} availableViews={["chain", "quoteRequests"]} />);

    const keys = Array.from(document.querySelectorAll(".shortcut-sheet-line"), (line) => [
      line.querySelector("dt")?.textContent,
      line.querySelector("kbd")?.textContent,
    ]);
    expect(keys.slice(-9)).toEqual([
      [i18next.t("palette.shortcuts.nextRequest"), "J ↓"],
      [i18next.t("palette.shortcuts.previousRequest"), "K ↑"],
      [i18next.t("palette.shortcuts.pullOrResume"), "X"],
      [i18next.t("palette.shortcuts.price"), "P"],
      [i18next.t("palette.shortcuts.reject"), "R"],
      [i18next.t("palette.shortcuts.skew"), "← →"],
      [i18next.t("palette.shortcuts.volatility"), "− +"],
      [i18next.t("palette.shortcuts.applyVolatility"), "⏎"],
      [i18next.t("palette.shortcuts.hedge"), "H"],
    ]);
  });
});
