// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { DeskClockContext } from "../shell/deskClock";
import { countdownLabel, ExpiryStrip } from "./ExpiryStrip";

function stripAt(now: number, expiryDate: string, onSelect = vi.fn(), onNearestExpiry?: (expiryDate: string) => void) {
  render(
    <DeskClockContext value={{ now: () => now }}>
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <ExpiryStrip
          underlyingSymbol="BTC"
          expiryDate={expiryDate}
          onSelect={onSelect}
          {...(onNearestExpiry ? { onNearestExpiry } : {})}
        />
      </QueryClientProvider>
    </DeskClockContext>,
  );
  return onSelect;
}

const lateNovember = Date.UTC(2026, 10, 28, 16, 0);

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
    const menu = () => screen.getByRole("button", { name: "Échues 2 échéances" });
    await waitFor(() => expect(menu()).toHaveAttribute("aria-expanded"));
    fireEvent.click(menu());
    const expired = await screen.findByRole("list", { name: "Échues" });
    expect(
      within(expired)
        .getAllByRole("button")
        .map((button) => button.textContent),
    ).toEqual(["27 nov. 26Échue", "28 nov. 26Échue"]);
    fireEvent.click(within(expired).getByRole("button", { name: /28 nov\./ }));
    expect(onSelect).toHaveBeenCalledWith("2026-11-28");
  });

  it("marks the expiries that have a note, and only those", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify(["2026-12-04", "2026-12-25", "2027-01-29"]), { status: 200 })),
    );
    render(
      <DeskClockContext value={{ now: () => lateNovember }}>
        <QueryClientProvider client={new QueryClient()}>
          <ExpiryStrip
            underlyingSymbol="BTC"
            expiryDate="2026-12-25"
            onSelect={vi.fn()}
            noteOf={(expiry, trading) => (expiry === trading[1] ? "Fed · Inflation" : undefined)}
          />
        </QueryClientProvider>
      </DeskClockContext>,
    );

    const christmas = await screen.findByRole("radio", { name: "25 déc. 26" });
    expect(christmas).toHaveAttribute("title", "Fed · Inflation");
    expect(christmas.querySelectorAll(".expiry-tab-event")).toHaveLength(1);
    expect(document.querySelectorAll(".expiry-tab-event")).toHaveLength(1);
    expect(screen.getByRole("radio", { name: "04 déc. 26" })).not.toHaveAttribute("title");
  });

  it("says today for the chain expiring this morning, and shows the expired chain being looked at", async () => {
    stripAt(Date.UTC(2026, 10, 28, 6, 0), "2026-11-27");

    const group = await screen.findByRole("radiogroup", { name: "Échéance" });
    expect(within(group).getByRole("radio", { name: /28 nov\./ })).toHaveTextContent("Aujourd'hui");
    expect(screen.getByRole("button", { name: "27 nov. 26 1 échéance" })).toBeInTheDocument();
  });

  it("reads the expiries of the underlying and says it while it waits", async () => {
    stripAt(lateNovember, "2026-12-25");

    expect(screen.getByText(i18next.t("expiries.loading"))).toHaveClass("expiry-strip-hint");
    expect(screen.getByRole("navigation", { name: i18next.t("expiries.label") })).toHaveClass("expiry-strip");
    expect((fetch as unknown as { mock: { calls: unknown[][] } }).mock.calls[0]?.[0]).toBe(
      "/api/instruments/underlyings/BTC/expiries",
    );
    await screen.findByRole("radiogroup");
    expect(screen.queryByText(i18next.t("expiries.loading"))).toBeNull();
  });

  it("says when the expiries cannot be read and when there is none", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 503 })),
    );
    stripAt(lateNovember, "");

    expect(await screen.findByText(i18next.t("expiries.unavailable"))).toHaveClass(
      "expiry-strip-hint",
      "expiry-strip-hint--alert",
    );
    expect(screen.queryByText(i18next.t("expiries.none"))).toBeNull();
    cleanup();

    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response("[]", { status: 200 })),
    );
    stripAt(lateNovember, "");

    expect(await screen.findByText(i18next.t("expiries.none"))).toHaveClass("expiry-strip-hint");
    expect(screen.queryByRole("radiogroup")).toBeNull();
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("shows the chain on screen as chosen, picks another one and ignores a click on the chosen one", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(JSON.stringify(["2026-12-25", "2027-01-29"]), { status: 200 })),
    );
    const onSelect = stripAt(lateNovember, "2026-12-25");

    const group = await screen.findByRole("radiogroup", { name: i18next.t("expiries.group") });
    const christmas = within(group).getByRole("radio", { name: /25 déc\./ });
    const january = within(group).getByRole("radio", { name: /29 janv\./ });
    expect(christmas).toHaveAttribute("aria-checked", "true");
    expect(january).toHaveAttribute("aria-checked", "false");
    expect(january).toHaveClass("expiry-tab");
    expect(january.querySelector(".expiry-tab-countdown")).toHaveTextContent(
      i18next.t("expiries.daysLeft", { days: 62 }),
    );

    fireEvent.click(christmas);
    expect(onSelect).not.toHaveBeenCalled();

    fireEvent.click(january);
    expect(onSelect).toHaveBeenCalledWith("2027-01-29");
    expect(screen.queryByRole("button", { name: /Échues/ })).toBeNull();
  });

  it("opens the nearest chain still trading when none is chosen yet, through the selection by default", async () => {
    const onSelect = stripAt(lateNovember, "");

    await screen.findByRole("radiogroup");
    expect(onSelect).toHaveBeenCalledWith("2026-12-25");
  });

  it("tells the board which chain is nearest instead of selecting it, and only when none is chosen", async () => {
    const onNearestExpiry = vi.fn();
    const onSelect = stripAt(lateNovember, "", vi.fn(), onNearestExpiry);

    await screen.findByRole("radiogroup");
    expect(onNearestExpiry).toHaveBeenCalledWith("2026-12-25");
    expect(onSelect).not.toHaveBeenCalled();
    cleanup();

    const onNearestWhileChosen = vi.fn();
    stripAt(lateNovember, "2026-12-25", vi.fn(), onNearestWhileChosen);
    await screen.findByRole("radiogroup");
    expect(onNearestWhileChosen).not.toHaveBeenCalled();
  });

  it("marks the expired chain on screen as current in the menu and chooses no trading chain", async () => {
    stripAt(lateNovember, "2026-11-28");

    const group = await screen.findByRole("radiogroup");
    expect(within(group).getByRole("radio")).toHaveAttribute("aria-checked", "false");
    const menu = screen.getByRole("button", { name: /28 nov\./ });
    expect(menu).toHaveClass("expiry-tab", "expiry-tab--expired", "expiry-tab--active");
    fireEvent.click(menu);
    const expired = await screen.findByRole("list", { name: i18next.t("expiries.expiredTitle") });
    const [november27, november28] = within(expired).getAllByRole("button");
    expect(november28).toHaveAttribute("aria-current", "true");
    expect(november27).toHaveAttribute("aria-current", "false");
    expect(november28?.querySelector(".expired-expiry-label")).toHaveTextContent(i18next.t("expiries.expired"));
  });

  it("keeps the expired menu inactive while a trading chain is on screen", async () => {
    stripAt(lateNovember, "2026-12-25");

    const menu = await screen.findByRole("button", { name: /Échues/ });
    expect(menu).not.toHaveClass("expiry-tab--active");
    expect(menu.querySelector(".expiry-tab-date")).toHaveTextContent(i18next.t("expiries.expiredTitle"));
    expect(menu.querySelector(".expiry-tab-countdown")).toHaveTextContent(
      i18next.t("expiries.expiredCount", { count: 2 }),
    );
  });

  it("labels the countdown of an expired, an expiring and a later chain", () => {
    const t = i18next.t.bind(i18next);

    expect(countdownLabel(t, { kind: "expired" } as Parameters<typeof countdownLabel>[1])).toBe(
      i18next.t("expiries.expired"),
    );
    expect(countdownLabel(t, { kind: "today" } as Parameters<typeof countdownLabel>[1])).toBe(
      i18next.t("expiries.today"),
    );
    expect(countdownLabel(t, { kind: "days", days: 3 } as Parameters<typeof countdownLabel>[1])).toBe(
      i18next.t("expiries.daysLeft", { days: 3 }),
    );
  });
});
