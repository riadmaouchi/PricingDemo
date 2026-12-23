import type { ISubscription } from "@microsoft/signalr";
import { optionChainConnection, streamFromOptionChainHub } from "@pricing/desk-kit/chains/optionChainHub";
import type { SharedHubConnection } from "@pricing/desk-kit/chains/sharedHubConnection";
import type { TraderBoardMessage } from "@pricing/desk-kit/chains/traderBoard";
import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { useEffect, useState } from "react";
import { favouriteKey } from "./favouriteChains";

export type FavouriteSpot = { spotPrice: number; isSpotStale: boolean; direction: "up" | "down" | "flat" };

function directionOf(previous: FavouriteSpot | undefined, spotPrice: number): FavouriteSpot["direction"] {
  if (previous === undefined || previous.spotPrice === spotPrice) {
    return previous?.direction ?? "flat";
  }
  return spotPrice > previous.spotPrice ? "up" : "down";
}

export function nextFavouriteSpot(previous: FavouriteSpot | undefined, message: TraderBoardMessage): FavouriteSpot {
  return {
    spotPrice: message.SpotPrice,
    isSpotStale: message.IsSpotStale,
    direction: directionOf(previous, message.SpotPrice),
  };
}

type Spots = Record<string, FavouriteSpot>;

function followSpotOf(
  connection: Parameters<typeof streamFromOptionChainHub>[0],
  chain: ChainSelection,
  setSpots: (update: (current: Spots) => Spots) => void,
): ISubscription<TraderBoardMessage> {
  const key = favouriteKey(chain);
  const recordSpot = (message: TraderBoardMessage) =>
    setSpots((current) => ({ ...current, [key]: nextFavouriteSpot(current[key], message) }));
  return streamFromOptionChainHub(
    connection,
    "StreamTheoreticalValues",
    chain.underlyingSymbol,
    chain.expiryDate,
  ).subscribe({
    next: recordSpot,
    error: () => {},
    complete: () => {},
  });
}

export function useFavouriteSpots(
  favourites: ChainSelection[],
  hub: SharedHubConnection = optionChainConnection,
): Record<string, FavouriteSpot> {
  const [spots, setSpots] = useState<Record<string, FavouriteSpot>>({});
  const watchedKeys = favourites.map(favouriteKey).join(",");

  useEffect(() => {
    if (watchedKeys === "") {
      return;
    }
    const watched = watchedKeys.split(",").map((key) => {
      const [underlyingSymbol = "", expiryDate = ""] = key.split("|");
      return { underlyingSymbol, expiryDate };
    });
    let isWatched = true;
    let subscriptions: ISubscription<TraderBoardMessage>[] = [];
    const disposeSubscriptions = () => {
      for (const subscription of subscriptions) {
        subscription.dispose();
      }
      subscriptions = [];
    };
    const subscribeToFavourites = () => {
      hub
        .connected()
        .then((connection) => {
          if (!isWatched) {
            return;
          }
          disposeSubscriptions();
          subscriptions = watched.map((chain) => followSpotOf(connection, chain, setSpots));
        })
        .catch(() => {});
    };
    const stopListening = hub.onReconnected(subscribeToFavourites);
    subscribeToFavourites();
    return () => {
      isWatched = false;
      disposeSubscriptions();
      stopListening();
    };
  }, [watchedKeys, hub]);

  return spots;
}
