// @vitest-environment jsdom

import type { TraderBoardMessage } from "@pricing/desk-kit/chains/traderBoard";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { FavouriteTabs, favouriteShortcutIndex } from "./FavouriteTabs";
import { dropExpiredFavourites, isFavourite, maximumFavouriteChains, toggleFavourite } from "./favouriteChains";
import { nextFavouriteSpot } from "./useFavouriteSpots";

const bitcoinChristmas = { underlyingSymbol: "BTC", expiryDate: "2026-12-25" };
const etherDecember = { underlyingSymbol: "ETH", expiryDate: "2026-12-11" };

describe("favourite chains", () => {
  it("pins a chain once and unpins it on the second toggle", () => {
    const pinned = toggleFavourite([], bitcoinChristmas);

    expect(isFavourite(pinned, { ...bitcoinChristmas })).toBe(true);
    expect(toggleFavourite(pinned, bitcoinChristmas)).toEqual([]);
  });

  it("keeps the most recently pinned chains when the bar is full", () => {
    const many = Array.from({ length: maximumFavouriteChains }, (_, index) => ({
      underlyingSymbol: `U${index}`,
      expiryDate: "2026-12-25",
    }));

    const pinned = toggleFavourite(many, etherDecember);

    expect(pinned).toHaveLength(maximumFavouriteChains);
    expect(pinned.at(-1)).toEqual(etherDecember);
    expect(isFavourite(pinned, { underlyingSymbol: "U0", expiryDate: "2026-12-25" })).toBe(false);
  });

  it("forgets chains that have expired", () => {
    expect(dropExpiredFavourites([bitcoinChristmas, etherDecember], Date.UTC(2026, 11, 13, 7))).toEqual([
      bitcoinChristmas,
    ]);
    expect(dropExpiredFavourites([bitcoinChristmas], Date.UTC(2026, 11, 25, 8))).toEqual([]);
    expect(dropExpiredFavourites([bitcoinChristmas], Date.UTC(2026, 11, 25, 7))).toEqual([bitcoinChristmas]);
  });

  it("opens a favourite with command or control and its position", () => {
    expect(favouriteShortcutIndex({ key: "1", metaKey: true, ctrlKey: false, altKey: false })).toBe(0);
    expect(favouriteShortcutIndex({ key: "9", metaKey: false, ctrlKey: true, altKey: false })).toBe(8);
    expect(favouriteShortcutIndex({ key: "1", metaKey: false, ctrlKey: false, altKey: false })).toBeNull();
    expect(favouriteShortcutIndex({ key: "0", metaKey: true, ctrlKey: false, altKey: false })).toBeNull();
  });

  it("colours a favourite spot by its last move", () => {
    const message = (spotPrice: number) => ({ SpotPrice: spotPrice, IsSpotStale: false }) as TraderBoardMessage;

    const first = nextFavouriteSpot(undefined, message(60_000));
    const up = nextFavouriteSpot(first, message(60_100));

    expect(first.direction).toBe("flat");
    expect(up.direction).toBe("up");
    expect(nextFavouriteSpot(up, message(60_100)).direction).toBe("up");
    expect(nextFavouriteSpot(up, message(59_000)).direction).toBe("down");
  });
});

describe("favourite tabs", () => {
  afterEach(cleanup);

  const spots = { "BTC|2026-12-25": { spotPrice: 60_250.5, isSpotStale: false, direction: "up" as const } };

  it("shows each favourite with its live spot and marks the chain being priced", () => {
    render(
      <FavouriteTabs
        favourites={[bitcoinChristmas, etherDecember]}
        current={bitcoinChristmas}
        spots={spots}
        onOpen={vi.fn()}
        onRemove={vi.fn()}
      />,
    );

    expect(screen.getByRole("button", { name: /^BTC 25 déc\./ })).toHaveAttribute("aria-current", "true");
    expect(screen.getByRole("button", { name: /^ETH 11 déc\./ })).not.toHaveAttribute("aria-current");
    expect(screen.getByTestId("favourite-spot-BTC|2026-12-25")).toHaveTextContent(/60\s250,50/);
    expect(screen.getByTestId("favourite-spot-ETH|2026-12-11")).toHaveTextContent("…");
  });

  it("opens a favourite on click and with its keyboard shortcut", () => {
    const onOpen = vi.fn();
    render(
      <FavouriteTabs
        favourites={[bitcoinChristmas, etherDecember]}
        current={bitcoinChristmas}
        spots={{}}
        onOpen={onOpen}
        onRemove={vi.fn()}
      />,
    );

    fireEvent.click(screen.getByRole("button", { name: /^ETH/ }));
    fireEvent.keyDown(window, { key: "1", ctrlKey: true });

    expect(onOpen).toHaveBeenNthCalledWith(1, etherDecember);
    expect(onOpen).toHaveBeenNthCalledWith(2, bitcoinChristmas);
  });

  it("removes a favourite with its cross", () => {
    const onRemove = vi.fn();
    render(
      <FavouriteTabs
        favourites={[bitcoinChristmas]}
        current={etherDecember}
        spots={{}}
        onOpen={vi.fn()}
        onRemove={onRemove}
      />,
    );

    fireEvent.click(screen.getByRole("button", { name: /Retirer BTC 25 déc\. 26 des favoris/ }));

    expect(onRemove).toHaveBeenCalledWith(bitcoinChristmas);
  });

  it("explains how to pin a chain when there is none", () => {
    render(<FavouriteTabs favourites={[]} current={bitcoinChristmas} spots={{}} onOpen={vi.fn()} onRemove={vi.fn()} />);

    expect(screen.getByText("Épinglez une chaîne avec l'étoile pour la retrouver ici.")).toBeInTheDocument();
  });
});
