import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { CommandPalette } from "./CommandPalette";

describe("command palette", () => {
  it("lists only the views the trader may open, goes to the chosen one and closes", () => {
    const onViewChange = vi.fn();
    const onOpenChange = vi.fn();
    const { rerender } = render(
      <CommandPalette
        isOpen
        onOpenChange={onOpenChange}
        availableViews={["chain", "markets"]}
        onViewChange={onViewChange}
      />,
    );
    const palette = screen.getByRole("dialog", { name: i18next.t("palette.title") });
    expect(
      within(palette)
        .getAllByRole("option")
        .map((option) => option.textContent),
    ).toEqual([i18next.t("topBar.chainView"), i18next.t("topBar.marketsView")]);

    fireEvent.click(within(palette).getByRole("option", { name: i18next.t("topBar.marketsView") }));
    expect(onViewChange).toHaveBeenCalledWith("markets");
    expect(onOpenChange).toHaveBeenCalledWith(false);

    rerender(
      <CommandPalette
        isOpen
        onOpenChange={onOpenChange}
        availableViews={["chain", "positions"]}
        onViewChange={onViewChange}
      />,
    );
    expect(screen.getByRole("option", { name: i18next.t("topBar.positionsView") })).toBeInTheDocument();
  });

  it("follows the language of the desk and shows nothing once closed", async () => {
    const props = { onOpenChange: vi.fn(), availableViews: ["chain"] as const, onViewChange: vi.fn() };
    const { rerender } = render(<CommandPalette isOpen {...props} />);
    const language = i18next.language;

    await i18next.changeLanguage(language === "en" ? "fr" : "en");
    rerender(<CommandPalette isOpen {...props} />);
    expect(screen.getByRole("dialog", { name: i18next.t("palette.title") })).toBeInTheDocument();
    await i18next.changeLanguage(language);

    rerender(<CommandPalette isOpen={false} {...props} />);
    expect(screen.queryByRole("dialog")).toBeNull();
  });
});
