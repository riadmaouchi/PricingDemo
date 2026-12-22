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

  it("keeps what it showed when rendered again with the same props, and follows each prop on its own", () => {
    const onSelect = vi.fn();
    const props = {
      expired: ["2026-11-27", "2026-11-28"],
      expiryDate: "2026-12-25",
      isShowingAnExpiredChain: false,
      onSelect,
    };
    const { rerender } = render(<ExpiredExpiries {...props} />);
    const trigger = () => screen.getByRole("button");

    rerender(<ExpiredExpiries {...props} />);
    expect(trigger()).toHaveTextContent("2 échéances");
    rerender(<ExpiredExpiries {...props} expired={["2026-11-27"]} />);
    expect(trigger()).toHaveTextContent("1 échéance");
    rerender(<ExpiredExpiries {...props} expired={["2026-11-27"]} expiryDate="2026-11-27" />);
    rerender(<ExpiredExpiries {...props} expired={["2026-11-27"]} expiryDate="2026-11-27" isShowingAnExpiredChain />);
    expect(trigger()).toHaveClass("expiry-tab--active");
    rerender(
      <ExpiredExpiries
        {...props}
        expired={["2026-11-27"]}
        expiryDate="2026-11-27"
        isShowingAnExpiredChain
        onSelect={vi.fn()}
      />,
    );
    expect(trigger()).toHaveTextContent("27 nov. 26");

    const triggerProps = { label: "Échues", isActive: false, count: 2 };
    const { rerender: rerenderTrigger } = render(<ExpiredExpiriesTrigger {...triggerProps} />);
    rerenderTrigger(<ExpiredExpiriesTrigger {...triggerProps} />);
    rerenderTrigger(<ExpiredExpiriesTrigger {...triggerProps} count={3} />);
    rerenderTrigger(<ExpiredExpiriesTrigger {...triggerProps} count={3} isActive />);
    rerenderTrigger(<ExpiredExpiriesTrigger {...triggerProps} count={3} isActive label="Expired" />);
    rerenderTrigger(<ExpiredExpiriesTrigger {...triggerProps} count={3} isActive label="Expired" disabled />);
    rerenderTrigger(<ExpiredExpiriesTrigger {...triggerProps} count={3} isActive label="Expired" onClick={vi.fn()} />);
    expect(screen.getByRole("button", { name: /Expired/ })).toHaveClass("expiry-tab--active");
  });
});
