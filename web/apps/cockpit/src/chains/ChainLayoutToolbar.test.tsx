import {
  type ChainLayout,
  clientColumnSets,
  defaultChainLayout,
  optionalColumnSets,
} from "@pricing/desk-kit/chains/chainLayout";
import { signalThresholdsInTicks } from "@pricing/desk-kit/chains/marketPosition";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { ChainLayoutToolbar } from "./ChainLayoutToolbar";

function toolbarFor(layout: ChainLayout, offeredColumnSets?: typeof clientColumnSets) {
  const handlers = {
    onToggleColumnSet: vi.fn(),
    onToggleSmile: vi.fn(),
    onToggleInspector: vi.fn(),
    onResetColumnWidths: vi.fn(),
    onChooseSignalThreshold: vi.fn(),
  };
  render(
    <ChainLayoutToolbar
      layout={layout}
      {...(offeredColumnSets === undefined ? {} : { offeredColumnSets })}
      {...handlers}
    />,
  );
  return handlers;
}

const openColumns = async () => {
  await waitFor(() => expect(screen.getByRole("button", { name: i18next.t("layout.columns") })).toBeEnabled());
  fireEvent.click(screen.getByRole("button", { name: i18next.t("layout.columns") }));
};

describe("chain layout toolbar", () => {
  it("is a toolbar named for the trader, with the signal disclaimer", () => {
    toolbarFor(defaultChainLayout);

    expect(screen.getByRole("toolbar", { name: i18next.t("layout.toolbar") })).toHaveClass("chain-toolbar");
    expect(screen.getByText(i18next.t("signal.disclaimer"))).toHaveClass("chain-toolbar-hint");
  });

  it("lists every optional column set, ticks the shown ones and toggles the one the trader clicks", async () => {
    const shown = optionalColumnSets[0];
    const handlers = toolbarFor({ ...defaultChainLayout, shownColumnSets: [shown] });
    await openColumns();

    const fieldset = screen.getByRole("group", { name: i18next.t("layout.columns") });
    const choices = within(fieldset).getAllByRole("checkbox");
    expect(choices).toHaveLength(optionalColumnSets.length);
    optionalColumnSets.forEach((set, index) => {
      expect(choices[index]).toHaveAccessibleName(i18next.t(`layout.sets.${set}`));
      expect(choices[index]).toHaveProperty("checked", set === shown);
    });

    fireEvent.click(choices[1] as HTMLElement);

    expect(handlers.onToggleColumnSet).toHaveBeenCalledWith(optionalColumnSets[1]);
  });

  it("offers only the column sets it is given", async () => {
    toolbarFor(defaultChainLayout, clientColumnSets);
    await openColumns();

    const choices = within(screen.getByRole("group", { name: i18next.t("layout.columns") })).getAllByRole("checkbox");
    expect(choices.map((choice) => choice.parentElement?.textContent)).toEqual(
      clientColumnSets.map((set) => i18next.t(`layout.sets.${set}`)),
    );
  });

  it("resets the column widths only when the trader resized some", async () => {
    const untouched = toolbarFor({ ...defaultChainLayout, columnWidths: {} });
    await openColumns();
    const reset = () => screen.getByRole("button", { name: i18next.t("layout.resetWidths") });

    expect(reset()).toBeDisabled();
    fireEvent.click(reset());
    expect(untouched.onResetColumnWidths).not.toHaveBeenCalled();
  });

  it("resets the widths the trader chose", async () => {
    const resized = toolbarFor({ ...defaultChainLayout, columnWidths: { Bid: 120 } });
    await openColumns();
    const reset = screen.getByRole("button", { name: i18next.t("layout.resetWidths") });

    expect(reset).toBeEnabled();
    fireEvent.click(reset);

    expect(resized.onResetColumnWidths).toHaveBeenCalledTimes(1);
  });

  it("shows whether the smile and the inspector are on, and toggles each one", () => {
    const handlers = toolbarFor({ ...defaultChainLayout, isSmileShown: true, isInspectorShown: false });
    const smile = screen.getByRole("button", { name: i18next.t("layout.smile") });
    const inspector = screen.getByRole("button", { name: i18next.t("layout.inspector") });

    expect(smile).toHaveAttribute("aria-pressed", "true");
    expect(inspector).toHaveAttribute("aria-pressed", "false");

    fireEvent.click(smile);
    fireEvent.click(inspector);

    expect(handlers.onToggleSmile).toHaveBeenCalledTimes(1);
    expect(handlers.onToggleInspector).toHaveBeenCalledTimes(1);
  });

  it("offers every signal threshold, names zero apart, and chooses the one the trader picks as a number", () => {
    const handlers = toolbarFor({
      ...defaultChainLayout,
      signalThresholdInTicks: signalThresholdsInTicks[1] as number,
    });
    const threshold = screen.getByRole("combobox", { name: i18next.t("signal.threshold") });

    expect(threshold.closest("label")).toHaveAttribute("title", i18next.t("signal.thresholdHelp"));
    expect(threshold.closest("label")).toHaveClass("chain-toolbar-threshold");
    expect(threshold).toHaveValue(String(signalThresholdsInTicks[1]));
    expect(
      within(threshold)
        .getAllByRole("option")
        .map((option) => [option.getAttribute("value"), option.textContent]),
    ).toEqual(
      signalThresholdsInTicks.map((ticks) => [
        String(ticks),
        ticks === 0 ? i18next.t("signal.ticks_zero") : i18next.t("signal.ticks", { count: ticks }),
      ]),
    );

    const last = signalThresholdsInTicks.at(-1) as number;
    fireEvent.change(threshold, { target: { value: String(last) } });

    expect(handlers.onChooseSignalThreshold).toHaveBeenCalledWith(last);
  });
});
