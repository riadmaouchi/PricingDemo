import { fireEvent, render, screen, within } from "@testing-library/react";
import { badgeVariants, buttonSizes, buttonVariants, KitGallery } from "./KitGallery";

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
});
