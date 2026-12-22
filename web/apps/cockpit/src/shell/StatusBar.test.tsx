import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { providersOf } from "@pricing/desk-kit/desk/providerCatalog";
import type { VenueHealthMessage } from "@pricing/desk-kit/desk/venueHealth";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import type { ReactNode } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import packageJson from "../../../../package.json";
import { deskVersion } from "./deskVersion";
import { StatusBar } from "./StatusBar";

const now = Date.UTC(2026, 11, 3, 10, 0, 0);
const board = { Sequence: 42, ValuedAtUnixMilliseconds: now - 1_250, PricingParametersVersion: 7 } as TraderBoard;

function withQueries(children: ReactNode) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return <QueryClientProvider client={client}>{children}</QueryClientProvider>;
}

function freshVenue(id: string): VenueHealthMessage {
  return {
    Venue: id,
    SpotPrice: 60_000,
    SpotQuotedAtUnixMilliseconds: now - 1_000,
    IsSpotFresh: true,
    OptionsQuotedAtUnixMilliseconds: now - 1_000,
    QuotedExpiries: 6,
    AreOptionsFresh: true,
  };
}

const everyVenue = [...new Set([...providersOf("spot"), ...providersOf("listings")].map((provider) => provider.id))];
const coverageOf = (fresh: number, optionsFresh: number) =>
  i18next.t("markets.coverage", {
    fresh,
    total: providersOf("spot").length,
    optionsFresh,
    optionsTotal: providersOf("listings").length,
  });

describe("status bar", () => {
  afterEach(cleanup);

  it("shows the version of the desk, a development build when it is not a release", () => {
    render(<StatusBar status="streaming" board={null} now={0} />);

    expect(deskVersion).toBe(`${packageJson.version}-dev`);
    expect(screen.getByText(`Desk ${deskVersion}`)).toBeTruthy();
  });

  it("says no chain is followed, never offline, on a view that follows none", () => {
    const { container } = render(<StatusBar status="noChain" board={null} now={0} />);

    expect(screen.getByText(i18next.t("stream.noChain"))).toBeTruthy();
    expect(screen.queryByText(i18next.t("stream.disconnected"))).toBeNull();
    expect(container.querySelector(".status-bar-item--noChain")).not.toBeNull();
  });

  it("shows the state of the stream with its colour, the model, and nothing about a board not received yet", () => {
    const { container } = render(<StatusBar status="reconnecting" board={null} now={now} />);

    expect(container.querySelector("footer")).toHaveClass("status-bar");
    const stream = screen.getByText(i18next.t("stream.reconnecting"));
    expect(stream).toHaveClass("status-bar-item", "status-bar-item--reconnecting");
    expect(stream.querySelector(".status-dot")).toHaveAttribute("aria-hidden", "true");
    expect(screen.getByText(i18next.t("statusBar.model"))).toHaveClass("status-bar-item");
    expect(container.querySelector(".status-bar-spacer")).not.toBeNull();
    expect(screen.queryByText(i18next.t("statusBar.sequence", { sequence: 42 }))).toBeNull();
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("shows the sequence of the board, how long ago it was valued and the parameters it was valued with", () => {
    render(<StatusBar status="streaming" board={board} now={now} />);

    expect(screen.getByText(i18next.t("statusBar.sequence", { sequence: 42 }))).toHaveClass("status-bar-item");
    expect(screen.getByText(i18next.t("statusBar.valuedAgo", { milliseconds: 1_250 }))).toHaveClass("status-bar-item");
    expect(screen.getByText(i18next.t("statusBar.parameters", { version: 7 }))).toHaveClass("status-bar-item");
  });

  it("never shows a board valued in the future as valued a negative time ago", () => {
    render(<StatusBar status="streaming" board={{ ...board, ValuedAtUnixMilliseconds: now + 500 }} now={now} />);

    expect(screen.getByText(i18next.t("statusBar.valuedAgo", { milliseconds: 0 }))).toBeInTheDocument();
  });

  it("offers the venue coverage only with an underlying and a way to open the markets", () => {
    render(
      withQueries(
        <StatusBar status="streaming" board={null} now={now} underlyingSymbol="BTC" readVenueHealth={async () => []} />,
      ),
    );
    expect(screen.queryByRole("button")).toBeNull();

    cleanup();
    render(
      withQueries(
        <StatusBar
          status="streaming"
          board={null}
          now={now}
          onOpenMarkets={vi.fn()}
          readVenueHealth={async () => []}
        />,
      ),
    );
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("counts the venues that contribute a spot and quote options, and opens the markets on a click", async () => {
    const onOpenMarkets = vi.fn();
    const readVenueHealth = vi.fn(async () => [
      freshVenue(providersOf("spot")[0]?.id ?? ""),
      freshVenue(providersOf("listings")[1]?.id ?? ""),
    ]);
    render(
      withQueries(
        <StatusBar
          status="streaming"
          board={null}
          now={now}
          underlyingSymbol="ETH"
          onOpenMarkets={onOpenMarkets}
          readVenueHealth={readVenueHealth}
        />,
      ),
    );

    const coverage = await screen.findByRole("button", { name: coverageOf(2, 2) });
    expect(readVenueHealth).toHaveBeenCalledWith("ETH");
    expect(coverage).toHaveAttribute("title", i18next.t("markets.openMarkets"));
    expect(coverage).toHaveAttribute("type", "button");
    expect(coverage).toHaveClass("status-bar-item", "status-bar-link", "status-bar-item--reconnecting");
    expect(coverage).not.toHaveClass("status-bar-item--streaming");
    expect(coverage.querySelector(".status-dot")).toHaveAttribute("aria-hidden", "true");

    fireEvent.click(coverage);

    expect(onOpenMarkets).toHaveBeenCalledTimes(1);
  });

  it("shows a complete coverage as streaming once every venue is fresh", async () => {
    render(
      withQueries(
        <StatusBar
          status="streaming"
          board={null}
          now={now}
          underlyingSymbol="BTC"
          onOpenMarkets={vi.fn()}
          readVenueHealth={async () => everyVenue.map(freshVenue)}
        />,
      ),
    );

    const complete = coverageOf(providersOf("spot").length, providersOf("listings").length);
    await waitFor(() => expect(screen.getByRole("button")).toHaveAccessibleName(complete));
    expect(screen.getByRole("button")).toHaveClass("status-bar-item--streaming");
    expect(screen.getByRole("button")).not.toHaveClass("status-bar-item--reconnecting");
  });

  it("is not complete while the option quotes of a venue are missing, even with every spot fresh", async () => {
    const withoutOptions = everyVenue.map((id, index) =>
      index === 0 ? { ...freshVenue(id), OptionsQuotedAtUnixMilliseconds: null } : freshVenue(id),
    );
    render(
      withQueries(
        <StatusBar
          status="streaming"
          board={null}
          now={now}
          underlyingSymbol="BTC"
          onOpenMarkets={vi.fn()}
          readVenueHealth={async () => withoutOptions}
        />,
      ),
    );

    await waitFor(() =>
      expect(screen.getByRole("button")).toHaveAccessibleName(
        coverageOf(providersOf("spot").length, providersOf("listings").length - 1),
      ),
    );
    expect(screen.getByRole("button")).toHaveClass("status-bar-item--reconnecting");
  });

  it("is not complete while a spot is stale, even with every option venue fresh", async () => {
    const withAStaleSpot = everyVenue.map((id, index) =>
      index === 0 ? { ...freshVenue(id), IsSpotFresh: false } : freshVenue(id),
    );
    render(
      withQueries(
        <StatusBar
          status="streaming"
          board={null}
          now={now}
          underlyingSymbol="BTC"
          onOpenMarkets={vi.fn()}
          readVenueHealth={async () => withAStaleSpot}
        />,
      ),
    );

    await waitFor(() =>
      expect(screen.getByRole("button")).toHaveAccessibleName(
        coverageOf(providersOf("spot").length - 1, providersOf("listings").length),
      ),
    );
    expect(screen.getByRole("button")).toHaveClass("status-bar-item--reconnecting");
  });

  it("counts nothing before the venues answer", () => {
    render(
      withQueries(
        <StatusBar
          status="streaming"
          board={null}
          now={now}
          underlyingSymbol="BTC"
          onOpenMarkets={vi.fn()}
          readVenueHealth={() => new Promise(() => {})}
        />,
      ),
    );

    expect(screen.getByRole("button")).toHaveAccessibleName(coverageOf(0, 0));
  });
});
