import { fireEvent, render, screen } from "@testing-library/react";
import i18next from "i18next";
import { ChainWorkspace } from "./ChainWorkspace";
import { SidePanelPicker } from "./SidePanelPicker";

describe("side panel", () => {
  it("offers no panel or one of the trader views, and tells which one is chosen", () => {
    const onSidePanel = vi.fn();
    render(<SidePanelPicker sidePanel="none" onSidePanel={onSidePanel} />);

    const picker = screen.getByRole("radiogroup", { name: i18next.t("panels.sidePanel") });
    expect(picker).toHaveTextContent(i18next.t("panels.none"));
    fireEvent.click(
      screen.getByRole("radio", { name: i18next.t("panels.beside", { view: i18next.t("topBar.sheetsView") }) }),
    );

    expect(onSidePanel).toHaveBeenCalledWith("sheets");
  });

  it("shows the board and the side panel with a separator to resize them", () => {
    render(
      <ChainWorkspace board={<p>board</p>} side={<p>side</p>} sidePanelPercent={35} onSidePanelPercent={() => {}} />,
    );

    expect(screen.getByText("board")).toBeInTheDocument();
    expect(screen.getByText("side")).toBeInTheDocument();
    expect(screen.getByRole("separator", { name: i18next.t("panels.resize") })).toBeInTheDocument();
  });
});
