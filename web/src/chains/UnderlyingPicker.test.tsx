// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { UnderlyingPicker, underlyingSuggestionsPath } from "./UnderlyingPicker";

const listedUnderlyings = ["AVAX", "BNB", "BTC", "DOGE", "ETH", "SOL", "XRP"];

function renderPicker(onPick: (symbol: string) => void) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <UnderlyingPicker underlyingSymbol="BTC" onPick={onPick} typingPauseInMilliseconds={0} />
    </QueryClientProvider>,
  );
}

function displayedSuggestions(): string[] {
  return screen.queryAllByRole("option").map((option) => option.textContent ?? "");
}

async function openAndType(text: string, expected: string[]) {
  fireEvent.click(screen.getByRole("combobox", { name: "Changer de sous-jacent" }));
  const search = await screen.findByRole("combobox", { name: "Sous-jacent" });
  fireEvent.change(search, { target: { value: text } });
  await waitFor(() => expect(displayedSuggestions()).toEqual(expected));
  return search;
}

describe("underlying picker", () => {
  beforeEach(() => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async (path: string) => {
        const prefix = new URL(path, "https://desk.test").searchParams.get("startingWith") ?? "";
        return new Response(JSON.stringify(listedUnderlyings.filter((symbol) => symbol.startsWith(prefix))), {
          status: 200,
        });
      }),
    );
  });

  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
  });

  it("asks the referential for underlyings starting with what the trader typed, in upper case", () => {
    expect(underlyingSuggestionsPath(" et ")).toBe("/api/instruments/underlyings?startingWith=ET&limit=10");
  });

  it("shows the underlying being priced on the trigger", () => {
    renderPicker(vi.fn());

    expect(screen.getByRole("combobox", { name: "Changer de sous-jacent" })).toHaveTextContent("BTC");
  });

  it("suggests the listed underlyings matching the typed prefix", async () => {
    renderPicker(vi.fn());

    await openAndType("b", ["BNB", "BTC"]);
  });

  it("picks the highlighted suggestion with Enter", async () => {
    const onPick = vi.fn();
    renderPicker(onPick);
    const search = await openAndType("e", ["ETH"]);

    fireEvent.keyDown(search, { key: "Enter" });

    expect(onPick).toHaveBeenCalledWith("ETH");
  });

  it("moves the highlight with the arrows before picking", async () => {
    const onPick = vi.fn();
    renderPicker(onPick);
    const search = await openAndType("", listedUnderlyings);

    for (const _ of ["BNB", "BTC", "DOGE"]) {
      fireEvent.keyDown(search, { key: "ArrowDown" });
    }
    fireEvent.keyDown(search, { key: "Enter" });

    expect(onPick).toHaveBeenCalledWith("DOGE");
  });

  it("picks a suggestion with the mouse", async () => {
    const onPick = vi.fn();
    renderPicker(onPick);
    await openAndType("so", ["SOL"]);

    fireEvent.click(screen.getByRole("option", { name: "SOL" }));

    expect(onPick).toHaveBeenCalledWith("SOL");
  });

  it("does not report the underlying already shown", async () => {
    const onPick = vi.fn();
    renderPicker(onPick);
    const search = await openAndType("bt", ["BTC"]);

    fireEvent.keyDown(search, { key: "Enter" });

    expect(onPick).not.toHaveBeenCalled();
  });

  it("says so when no listed underlying matches", async () => {
    renderPicker(vi.fn());

    await openAndType("zz", []);

    await waitFor(() => expect(screen.getByText(/Aucun sous-jacent listé ne commence par « ZZ »/)).toBeInTheDocument());
  });

  it("never picks a suggestion left over from what was typed before", async () => {
    const onPick = vi.fn();
    renderPicker(onPick);
    const search = await openAndType("", listedUnderlyings);

    fireEvent.change(search, { target: { value: "et" } });
    expect(displayedSuggestions()).toEqual(["ETH"]);
    fireEvent.keyDown(search, { key: "Enter" });

    expect(onPick).toHaveBeenCalledTimes(1);
    expect(onPick).toHaveBeenCalledWith("ETH");
  });

  it("picks nothing when no listed underlying matches what was typed", async () => {
    const onPick = vi.fn();
    renderPicker(onPick);
    const search = await openAndType("b", ["BNB", "BTC"]);

    fireEvent.change(search, { target: { value: "zz" } });
    fireEvent.keyDown(search, { key: "Enter" });

    expect(displayedSuggestions()).toEqual([]);
    expect(onPick).not.toHaveBeenCalled();
  });
});
