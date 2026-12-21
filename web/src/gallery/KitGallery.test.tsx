import { fireEvent, render, screen, within } from "@testing-library/react";
import axe from "axe-core";
import { badgeVariants, buttonSizes, buttonVariants, KitGallery } from "./KitGallery";

const themeNames = ["Terminal", "Nuit", "Jour"];

describe("gallery of the kit", () => {
  it("shows every button variant and size, every badge, the segmented control, inputs and the states of a view", () => {
    render(<KitGallery />);

    const buttons = within(screen.getByRole("region", { name: "Buttons" }));
    expect(buttonVariants.every((variant) => buttons.getByRole("button", { name: variant }))).toBe(true);
    expect(buttons.getByRole("button", { name: "disabled" })).toBeDisabled();
    const sizes = within(screen.getByRole("region", { name: "Button sizes" }));
    expect(buttonSizes.map((size) => sizes.getByRole("button", { name: size }).dataset.size)).toEqual([...buttonSizes]);
    const badges = within(screen.getByRole("region", { name: "Badges" }));
    expect(badgeVariants.every((variant) => badges.getByText(variant))).toBe(true);
    expect(screen.getByRole("textbox", { name: "Invalid quantity" })).toHaveAttribute("aria-invalid", "true");
    const states = within(screen.getByRole("region", { name: "States" }));
    expect(states.getByRole("alert")).toHaveTextContent("Unavailable");
    expect(states.getByRole("status", { name: "Loading" })).toBeInTheDocument();
  });

  it("switches the theme the whole gallery is drawn in", () => {
    render(<KitGallery />);

    fireEvent.click(screen.getByRole("radio", { name: "Jour" }));

    expect(document.documentElement.dataset.theme).toBe("day");
  });

  it("leaves no accessibility violation axe can find without a layout, in each theme", async () => {
    render(<KitGallery />);
    const violationsByTheme: Record<string, string[]> = {};

    for (const theme of themeNames) {
      fireEvent.click(screen.getByRole("radio", { name: theme }));
      const outcome = await axe.run(document.body, { rules: { "color-contrast": { enabled: false } } });
      violationsByTheme[theme] = outcome.violations.map(
        (violation) => `${violation.id}: ${violation.nodes.map((node) => node.target.join(" ")).join(" | ")}`,
      );
    }

    expect(violationsByTheme).toEqual(Object.fromEntries(themeNames.map((theme) => [theme, []])));
  });
});
