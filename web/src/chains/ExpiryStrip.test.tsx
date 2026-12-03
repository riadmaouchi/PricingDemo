// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { DeskClockContext } from "../shell/deskClock";
import { ExpiryStrip } from "./ExpiryStrip";

function stripAt(now: number, expiryDate: string, onSelect = vi.fn()) {
  render(
    <DeskClockContext value={{ now: () => now }}>
      <QueryClientProvider client={new QueryClient()}>
        <ExpiryStrip underlyingSymbol="BTC" expiryDate={expiryDate} onSelect={onSelect} />
      </QueryClientProvider>
    </DeskClockContext>,
  );
  return onSelect;
}

describe("the expiry strip", () => {
  beforeEach(() => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify(["2026-11-27", "2026-11-28", "2026-12-25"]), { status: 200 })),
    );
  });
  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
  });

  it("offers only the chains still trading, and keeps the expired ones behind a menu", async () => {
    const onSelect = stripAt(Date.UTC(2026, 10, 28, 16, 0), "2026-12-25");

    const group = await screen.findByRole("radiogroup", { name: "Échéance" });
    expect(
      within(group)
        .getAllByRole("radio")
        .map((radio) => radio.textContent),
    ).toEqual(["25 déc. 26J-27"]);
    fireEvent.click(screen.getByRole("button", { name: "Échues 2 échéances" }));
    const expired = await screen.findByRole("list", { name: "Échues" });
    expect(
      within(expired)
        .getAllByRole("button")
        .map((button) => button.textContent),
    ).toEqual(["27 nov. 26Échue", "28 nov. 26Échue"]);
    fireEvent.click(within(expired).getByRole("button", { name: /28 nov\./ }));
    expect(onSelect).toHaveBeenCalledWith("2026-11-28");
  });

  it("says today for the chain expiring this morning, and shows the expired chain being looked at", async () => {
    stripAt(Date.UTC(2026, 10, 28, 6, 0), "2026-11-27");

    const group = await screen.findByRole("radiogroup", { name: "Échéance" });
    expect(within(group).getByRole("radio", { name: /28 nov\./ })).toHaveTextContent("Aujourd'hui");
    expect(screen.getByRole("button", { name: "27 nov. 26 1 échéance" })).toBeInTheDocument();
  });
});
