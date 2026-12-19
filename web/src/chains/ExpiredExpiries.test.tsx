import { act, fireEvent, render, screen } from "@testing-library/react";
import i18next from "i18next";
import { ExpiredExpiries } from "./ExpiredExpiries";
import { ExpiredExpiriesTrigger } from "./ExpiredExpiriesTrigger";

describe("expired expiries menu", () => {
  it("lists the expired chains, marks the one shown and follows new props and language", async () => {
    const onSelect = vi.fn();
    const { rerender } = render(
      <ExpiredExpiries
        expired={["2026-11-27", "2026-11-28"]}
        expiryDate="2026-12-25"
        isShowingAnExpiredChain={false}
        onSelect={onSelect}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: /2 échéances/ }));
    const list = await screen.findByRole("list", { name: i18next.t("expiries.expiredTitle") });
    expect(list.querySelectorAll("li")).toHaveLength(2);
    fireEvent.click(screen.getByRole("button", { name: /28 nov\./ }));
    expect(onSelect).toHaveBeenCalledWith("2026-11-28");

    rerender(
      <ExpiredExpiries expired={["2026-11-27"]} expiryDate="2026-11-27" isShowingAnExpiredChain onSelect={onSelect} />,
    );
    expect(screen.getByRole("button", { name: /27 nov\. 26 1 échéance/ })).toHaveClass("expiry-tab--active");

    await act(async () => {
      await i18next.changeLanguage("en");
    });
    expect(screen.getByRole("button", { name: /1 expiry|1 expir/i })).toBeInTheDocument();
    await act(async () => {
      await i18next.changeLanguage("fr");
    });
  });

  it("shows a placeholder trigger, active or not, that forwards its button attributes", () => {
    const { rerender } = render(<ExpiredExpiriesTrigger label="Échues" isActive={false} count={3} disabled />);
    const trigger = screen.getByRole("button", { name: /Échues/ });
    expect(trigger).toBeDisabled();
    expect(trigger).not.toHaveClass("expiry-tab--active");

    rerender(<ExpiredExpiriesTrigger label="27 nov. 26" isActive count={1} />);
    expect(screen.getByRole("button", { name: /27 nov\. 26/ })).toHaveClass("expiry-tab--active");
    expect(screen.getByRole("button", { name: /27 nov\. 26/ })).toBeEnabled();
  });
});
