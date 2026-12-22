import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { DeskRail } from "./DeskRail";
import { allDeskViews, type DeskView, traderOnlyViews } from "./TopBar";

const viewTabs = () => within(screen.getByRole("radiogroup", { name: i18next.t("topBar.views") }));

describe("rail of the desk views", () => {
  it("offers every view by default, in the desk's order, each with its icon, and switches to the one picked", () => {
    const onViewChange = vi.fn();
    render(<DeskRail view="chain" onViewChange={onViewChange} />);

    expect(screen.getByRole("navigation", { name: i18next.t("topBar.navigation") })).toBeInTheDocument();
    expect(
      viewTabs()
        .getAllByRole("radio")
        .map((tab) => tab.textContent),
    ).toEqual(
      [
        "chainView",
        "workspacesView",
        "quoteRequestsView",
        "positionsView",
        "sheetsView",
        "parametersView",
        "marketsView",
        "referentialView",
      ].map((label) => i18next.t(`topBar.${label}`)),
    );
    expect(
      viewTabs()
        .getAllByRole("radio")
        .every((tab) => tab.querySelector("svg[aria-hidden='true']")),
    ).toBe(true);
    expect(viewTabs().getByRole("radio", { name: i18next.t("topBar.chainView") })).toHaveAttribute(
      "aria-checked",
      "true",
    );

    fireEvent.click(viewTabs().getByRole("radio", { name: i18next.t("topBar.marketsView") }));
    expect(onViewChange).toHaveBeenCalledWith("markets");
    fireEvent.click(viewTabs().getByRole("radio", { name: i18next.t("topBar.chainView") }));
    expect(onViewChange).toHaveBeenCalledTimes(1);
  });

  it("offers only the views of the trader's roles", () => {
    const clientViews: DeskView[] = allDeskViews.filter((view) => !traderOnlyViews.includes(view));
    render(<DeskRail view="chain" availableViews={clientViews} onViewChange={vi.fn()} />);

    expect(
      viewTabs()
        .getAllByRole("radio")
        .map((tab) => tab.textContent),
    ).toEqual(["chainView", "marketsView", "referentialView"].map((label) => i18next.t(`topBar.${label}`)));
    expect(traderOnlyViews).toEqual(["workspaces", "quoteRequests", "positions", "sheets", "parameters"]);
  });
});
