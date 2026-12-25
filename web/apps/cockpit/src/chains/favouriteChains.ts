import { isStillTrading } from "@pricing/desk-kit/chains/expiryCalendar";
import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { readFromGateway, replaceOnGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import {
  deskPreferenceChannel,
  type PreferenceChannel,
  usePreferenceFromOtherTabs,
} from "@pricing/desk-kit/realtime/preferenceChannel";
import { useCallback, useEffect, useRef, useState } from "react";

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

const millisecondsPerHour = 3_600_000;

export function startOfTheHourAt(nowUnixMilliseconds: number): number {
  return nowUnixMilliseconds - (nowUnixMilliseconds % millisecondsPerHour);
}

export function dropExpiredFavourites(favourites: ChainSelection[], nowUnixMilliseconds: number): ChainSelection[] {
  return favourites.filter(({ underlyingSymbol, expiryDate }) =>
    isStillTrading(underlyingSymbol, expiryDate, nowUnixMilliseconds),
  );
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

function withChangesKept(
  known: ChainSelection[],
  current: ChainSelection[],
  changed: ChainSelection[],
): ChainSelection[] {
  return [
    ...known.filter((chain) => !isFavourite(changed, chain)),
    ...current.filter((chain) => isFavourite(changed, chain)),
  ].slice(-maximumFavouriteChains);
}

export function useFavouriteChains(
  startOfTheHour: number,
  store: FavouriteChainStore = gatewayFavouriteChainStore,
  channel: PreferenceChannel = deskPreferenceChannel,
) {
  const [favourites, setFavourites] = useState<ChainSelection[]>(() =>
    dropExpiredFavourites(readStoredFavourites(), startOfTheHour),
  );
  const changedBeforeTheAnswer = useRef<ChainSelection[] | null>(null);
  useEffect(() => {
    let isCurrent = true;
    changedBeforeTheAnswer.current = [];
    const settle = (saved: ChainSelection[] | null) => {
      if (!isCurrent) {
        return;
      }
      const changed = changedBeforeTheAnswer.current ?? [];
      changedBeforeTheAnswer.current = null;
      setFavourites((current) => {
        const known = saved?.length ? dropExpiredFavourites(saved, startOfTheHour) : current;
        const next = withChangesKept(known, current, changed);
        const isFirstCopy = saved?.length === 0 && next.length > 0;
        if (changed.length > 0 || isFirstCopy) {
          store.save(next).catch(() => {});
        }
        return next;
      });
    };
    store.read().then(settle, () => settle(null));
    return () => {
      isCurrent = false;
    };
  }, [store, startOfTheHour]);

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
        if (changedBeforeTheAnswer.current === null) {
          store.save(next).catch(() => {});
        } else {
          changedBeforeTheAnswer.current.push(chain);
        }
        channel.announce(favouriteChainsPreference, next);
        return next;
      }),
    [store, channel],
  );
  usePreferenceFromOtherTabs(favouriteChainsPreference, favouritesFromAnotherTab, setFavourites, channel);

  return { favourites, toggle };
}
