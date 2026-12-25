import { clearMocks, mockIPC } from "@tauri-apps/api/mocks";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { cockpitViewMessages } from "../i18n/cockpitViewMessages";
import { PanelWindowOpener } from "./PanelWindowOpener";
import { panelTitleOf } from "./panelTitle";
import { panelWindowBaseOf } from "./panelWindowAddress";
import { openPanelWindow, panelWindowOf } from "./panelWindows";
import { toastOnDemand } from "./toastOnDemand";

const bitcoin = { underlyingSymbol: "BTC", expiryDate: "2027-03-26" };
const positions = { path: "/panel/positions", name: "desk-panel-positions", title: "Positions" };

describe("panel windows", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    clearMocks();
  });

  it("knows a panel window by its address and nothing that only looks like one", () => {
    expect(panelWindowBaseOf("/panel")).toBe("/panel");
    expect(panelWindowBaseOf("/panel/positions")).toBe("/panel");
    expect(panelWindowBaseOf("/panels/positions")).toBe("");
    expect(panelWindowBaseOf("/positions")).toBe("");
  });

  it("gives each view and each chain a window of its own, so opening one again finds it", () => {
    expect(panelWindowOf("positions", bitcoin, "Positions")).toEqual(positions);
    expect(panelWindowOf("chain", bitcoin, "BTC")).toEqual({
      path: "/panel/chain/BTC/2027-03-26",
      name: "desk-panel-chain-BTC-2027-03-26",
      title: "BTC",
    });
  });

  it("opens a window of the browser and brings it to the front", async () => {
    const focus = vi.fn();
    const open = vi.fn(() => ({ focus }));
    vi.stubGlobal("open", open);

    await openPanelWindow(positions, false);

    expect(open).toHaveBeenCalledExactlyOnceWith(positions.path, positions.name, "popup,width=1440,height=900");
    expect(focus).toHaveBeenCalledOnce();
  });

  it("says so when the browser refuses the window", async () => {
    vi.stubGlobal("open", () => null);

    await expect(openPanelWindow(positions, false)).rejects.toThrow("refused");
  });

  it("asks the desktop cockpit for the window with its address and its title", async () => {
    const open = vi.fn();
    const asked = vi.fn();
    vi.stubGlobal("open", open);
    mockIPC((command, parameters) => asked(command, parameters));

    await openPanelWindow(positions, true);

    expect(asked).toHaveBeenCalledExactlyOnceWith("open_panel_window", {
      path: positions.path,
      title: positions.title,
    });
    expect(open).not.toHaveBeenCalled();
  });

  it("offers the view on screen by its name and opens it with the title its window will carry", async () => {
    const open = vi.fn(async () => {});
    render(<PanelWindowOpener view="chain" selection={bitcoin} open={open} />);

    const chain = i18next.t("deskViews.chain");
    fireEvent.click(screen.getByRole("button", { name: i18next.t("panelWindow.open", { view: chain }) }));

    await waitFor(() =>
      expect(open).toHaveBeenCalledExactlyOnceWith({
        path: "/panel/chain/BTC/2027-03-26",
        name: "desk-panel-chain-BTC-2027-03-26",
        title: `BTC · 2027-03-26 · ${chain} · ${i18next.t("brand")}`,
      }),
    );
  });

  it("names a window without what the view or the chain does not say", () => {
    const brand = i18next.t("brand");

    expect(panelTitleOf(i18next.t, "positions", bitcoin)).toBe(`${i18next.t("deskViews.positions")} · ${brand}`);
    expect(panelTitleOf(i18next.t, "chain", { underlyingSymbol: "BTC", expiryDate: "" })).toBe(
      `BTC · ${i18next.t("deskViews.chain")} · ${brand}`,
    );
    expect(panelTitleOf(i18next.t, "chain", null)).toBe(`${i18next.t("deskViews.chain")} · ${brand}`);
  });

  it("tells the trader when the window could not be opened", async () => {
    const error = vi.spyOn(toastOnDemand, "error").mockImplementation(() => {});
    render(<PanelWindowOpener view="news" selection={bitcoin} open={() => Promise.reject(new Error("refused"))} />);

    fireEvent.click(screen.getByRole("button"));

    await waitFor(() => expect(error).toHaveBeenCalledExactlyOnceWith(cockpitViewMessages.fr.panelWindow.refused));
  });
});
