import type { QuotedOptionRequest } from "@pricing/desk-kit/quotes/quoteStreams";
import { act, fireEvent, render, renderHook, screen } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, describe, expect, it, vi } from "vitest";
import { SimulateButton } from "./SimulateButton";
import {
  mostSimulatedOptions,
  readSimulatedOptions,
  type SimulatedOption,
  simulatedFrom,
  simulatedOptionsStorageKey,
  useSimulatedOptions,
} from "./simulatedOptions";

const option: QuotedOptionRequest = {
  optionId: "c-60",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: 60_000,
  right: "Call",
};
const kept = () => readSimulatedOptions(window.localStorage.getItem(simulatedOptionsStorageKey));
const optionsNumbered = (count: number): SimulatedOption[] =>
  Array.from({ length: count }, (_, index) => ({
    ...(simulatedFrom(option)[0] as SimulatedOption),
    optionId: `option-${index}`,
  }));

afterEach(() => {
  vi.restoreAllMocks();
  window.localStorage.clear();
});

describe("options a client tries in its portfolio", () => {
  it("are bought or sold as the ticket says, one contract at first", () => {
    expect(simulatedFrom(option)).toMatchObject([{ optionId: "c-60", netContracts: 1 }]);
    expect(simulatedFrom({ ...option, side: "Sell" })).toMatchObject([{ netContracts: -1 }]);
    expect(
      simulatedFrom({
        ...option,
        asked: { side: "Buy", contracts: 3 },
        strategy: {
          kind: "CallSpread",
          legs: [
            { optionId: "c-60", strike: 60_000, right: "Call", ratio: 1, direction: "Buy" },
            { optionId: "c-70", strike: 70_000, right: "Call", ratio: 2, direction: "Sell" },
          ],
        },
      }),
    ).toMatchObject([
      { optionId: "c-60", strike: 60_000, netContracts: 3 },
      { optionId: "c-70", strike: 70_000, netContracts: -6 },
    ]);
  });

  it("are read back whole, anything else in the browser left out", () => {
    const [whole] = simulatedFrom(option) as [SimulatedOption];
    const broken = [
      null,
      "text",
      { ...whole, optionId: 1 },
      { ...whole, underlyingSymbol: null },
      { ...whole, expiryDate: 2 },
      { ...whole, strike: "60000" },
      { ...whole, right: "Swap" },
      { ...whole, netContracts: 0 },
      { ...whole, netContracts: "1" },
    ];

    expect(readSimulatedOptions(JSON.stringify([...broken, whole, { ...whole, right: "Put" }]))).toEqual([
      whole,
      { ...whole, right: "Put" },
    ]);
    expect(readSimulatedOptions(JSON.stringify(optionsNumbered(12)))).toHaveLength(mostSimulatedOptions);
    expect(readSimulatedOptions("{}")).toEqual([]);
    expect(readSimulatedOptions("not json")).toEqual([]);
    expect(readSimulatedOptions(null)).toEqual([]);
  });

  it("follow a change made elsewhere on the site or in another tab, and only theirs", () => {
    const [first, second] = [renderHook(useSimulatedOptions), renderHook(useSimulatedOptions)];

    act(() => first.result.current[1]((current) => [...current, ...simulatedFrom(option)]));
    expect(second.result.current[0]).toEqual(simulatedFrom(option));

    act(() => void window.dispatchEvent(new StorageEvent("storage", { key: "another", newValue: "[]" })));
    expect(second.result.current[0]).toHaveLength(1);
    act(() => void window.dispatchEvent(new StorageEvent("storage", { key: simulatedOptionsStorageKey })));
    expect(second.result.current[0]).toEqual([]);
  });

  it("stay as they are when the browser keeps nothing", () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("refused");
    });
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("full");
    });
    const { result } = renderHook(useSimulatedOptions);

    act(() => result.current[1](() => simulatedFrom(option)));

    expect(result.current[0]).toEqual([]);
  });

  it("are added from the ticket and taken out by the same button", () => {
    render(<SimulateButton option={{ ...option, side: "Sell" }} />);
    const button = screen.getByRole("button", { name: i18next.t("simulator.try") });
    expect(button).toHaveAttribute("aria-pressed", "false");

    fireEvent.click(button);
    expect(kept()).toEqual(simulatedFrom({ ...option, side: "Sell" }));
    expect(button).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByText(i18next.t("simulator.tried"))).toBeInTheDocument();

    fireEvent.click(button);
    expect(kept()).toEqual([]);
  });

  it("stop at the most a client may try", () => {
    window.localStorage.setItem(simulatedOptionsStorageKey, JSON.stringify(optionsNumbered(mostSimulatedOptions)));

    render(<SimulateButton option={option} />);

    expect(screen.getByRole("button", { name: i18next.t("simulator.try") })).toBeDisabled();
  });
});
