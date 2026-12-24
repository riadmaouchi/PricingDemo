import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { ChainWorkspace } from "./ChainWorkspace";
import { SidePanelPicker } from "./SidePanelPicker";

describe("side panel", () => {
  it("offers no panel or one of the trader views, and tells which one is chosen", () => {
    const onSidePanel = vi.fn();
    render(<SidePanelPicker sidePanel="none" offersAssistant={false} onSidePanel={onSidePanel} />);

    const picker = screen.getByRole("combobox", { name: i18next.t("panels.sidePanel") });
    expect(picker).toHaveValue("none");
    expect(
      within(picker)
        .getAllByRole("option")
        .map((option) => option.textContent),
    ).toEqual([
      i18next.t("panels.none"),
      i18next.t("topBar.sheetsView"),
      i18next.t("topBar.quoteRequestsView"),
      i18next.t("topBar.positionsView"),
    ]);
    fireEvent.change(picker, { target: { value: "sheets" } });

    expect(onSidePanel).toHaveBeenCalledWith("sheets");
  });

  it("offers the assistant only while it is on", () => {
    const onSidePanel = vi.fn();
    render(<SidePanelPicker sidePanel="none" offersAssistant={true} onSidePanel={onSidePanel} />);

    expect(screen.getByRole("option", { name: i18next.t("panels.assistant") })).toBeInTheDocument();
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "assistant" } });

    expect(onSidePanel).toHaveBeenCalledWith("assistant");
  });

  it("ignores a value that names no panel", () => {
    const onSidePanel = vi.fn();
    render(<SidePanelPicker sidePanel="positions" offersAssistant={false} onSidePanel={onSidePanel} />);

    fireEvent.change(screen.getByRole("combobox", { name: i18next.t("panels.sidePanel") }), {
      target: { value: "nowhere" },
    });

    expect(onSidePanel).not.toHaveBeenCalled();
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
