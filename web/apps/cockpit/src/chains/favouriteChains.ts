import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { readFromGateway, replaceOnGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import {
  deskPreferenceChannel,
  type PreferenceChannel,
  usePreferenceFromOtherTabs,
} from "@pricing/desk-kit/realtime/preferenceChannel";
import { useCallback, useEffect, useState } from "react";

export const favouriteChainsStorageKey = "pricing-desk.favourite-chains";
export const maximumFavouriteChains = 12;

export function favouriteKey(chain: ChainSelection): string {
  return `${chain.underlyingSymbol}|${chain.expiryDate}`;
}

export function isFavourite(favourites: ChainSelection[], chain: ChainSelection): boolean {
  return favourites.some((favourite) => favouriteKey(favourite) === favouriteKey(chain));
}

export function toggleFavourite(favourites: ChainSelection[], chain: ChainSelection): ChainSelection[] {
  if (isFavourite(favourites, chain)) {
    return favourites.filter((favourite) => favouriteKey(favourite) !== favouriteKey(chain));
  }
  return [...favourites, chain].slice(-maximumFavouriteChains);
}

export function dropExpiredFavourites(favourites: ChainSelection[], lastExpiredDate: string): ChainSelection[] {
  return favourites.filter((favourite) => favourite.expiryDate > lastExpiredDate);
}

function isChainSelection(value: unknown): value is ChainSelection {
  return (
    typeof value === "object" &&
    value !== null &&
    typeof (value as ChainSelection).underlyingSymbol === "string" &&
    /^\d{4}-\d{2}-\d{2}$/.test((value as ChainSelection).expiryDate ?? "")
  );
}

function readStoredFavourites(): ChainSelection[] {
  try {
    const stored: unknown = JSON.parse(window.localStorage.getItem(favouriteChainsStorageKey) ?? "[]");
    return Array.isArray(stored) ? stored.filter(isChainSelection).slice(-maximumFavouriteChains) : [];
  } catch {
    return [];
  }
}

export type FavouriteChainStore = {
  read: () => Promise<ChainSelection[]>;
  save: (favourites: ChainSelection[]) => Promise<void>;
};

export const favouriteChainsPath = "/bff/favourite-chains";

export const gatewayFavouriteChainStore: FavouriteChainStore = {
  read: async () => {
    const stored: unknown = await readFromGateway(favouriteChainsPath);
    return Array.isArray(stored) ? stored.filter(isChainSelection) : [];
  },
  save: (favourites) => replaceOnGateway(favouriteChainsPath, favourites),
};

export const favouriteChainsPreference = "favourite-chains";

const favouritesFromAnotherTab = (value: unknown): ChainSelection[] | null =>
  Array.isArray(value) ? value.filter(isChainSelection).slice(-maximumFavouriteChains) : null;

export function useFavouriteChains(
  lastExpiredDate: string,
  store: FavouriteChainStore = gatewayFavouriteChainStore,
  channel: PreferenceChannel = deskPreferenceChannel,
) {
  const [favourites, setFavourites] = useState<ChainSelection[]>(() =>
    dropExpiredFavourites(readStoredFavourites(), lastExpiredDate),
  );
  useEffect(() => {
    let isCurrent = true;
    store
      .read()
      .then((saved) => {
        if (!isCurrent) {
          return;
        }
        if (saved.length > 0) {
          setFavourites(dropExpiredFavourites(saved, lastExpiredDate).slice(-maximumFavouriteChains));
          return;
        }
        const local = dropExpiredFavourites(readStoredFavourites(), lastExpiredDate);
        if (local.length > 0) {
          store.save(local).catch(() => {});
        }
      })
      .catch(() => {});
    return () => {
      isCurrent = false;
    };
  }, [store, lastExpiredDate]);

  useEffect(() => {
    try {
      window.localStorage.setItem(favouriteChainsStorageKey, JSON.stringify(favourites));
    } catch {
      return;
    }
  }, [favourites]);

  const toggle = useCallback(
    (chain: ChainSelection) =>
      setFavourites((current) => {
        const next = toggleFavourite(current, chain);
        store.save(next).catch(() => {});
        channel.announce(favouriteChainsPreference, next);
        return next;
      }),
    [store, channel],
  );
  usePreferenceFromOtherTabs(favouriteChainsPreference, favouritesFromAnotherTab, setFavourites, channel);

  return { favourites, toggle };
}
