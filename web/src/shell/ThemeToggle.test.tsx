import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { deskThemePreferences } from "./deskTheme";
import { ThemeToggle } from "./ThemeToggle";

describe("theme toggle", () => {
  it("offers every theme by its name and tells which one is chosen", () => {
    const onChange = vi.fn();
    render(<ThemeToggle preference="day" onChange={onChange} />);

    const toggle = screen.getByRole("radiogroup", { name: i18next.t("topBar.theme") });
    expect(
      within(toggle)
        .getAllByRole("radio")
        .map((option) => option.textContent),
    ).toEqual(deskThemePreferences.map((option) => i18next.t(`themes.${option}`)));
    expect(within(toggle).getByRole("radio", { name: i18next.t("themes.day") })).toHaveAttribute(
      "aria-checked",
      "true",
    );

    fireEvent.click(within(toggle).getByRole("radio", { name: i18next.t("themes.night") }));
    expect(onChange).toHaveBeenCalledWith("night");
  });
});
