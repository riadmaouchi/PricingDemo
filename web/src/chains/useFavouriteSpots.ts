import type { ISubscription } from "@microsoft/signalr";
import { useEffect, useState } from "react";
import { favouriteKey } from "./favouriteChains";
import { optionChainConnection, streamFromOptionChainHub } from "./optionChainHub";
import type { SharedHubConnection } from "./sharedHubConnection";
import type { TraderBoardMessage } from "./traderBoard";
import type { ChainSelection } from "./useOptionChainStream";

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
          subscriptions = watched.map((chain) =>
            streamFromOptionChainHub(
              connection,
              "StreamTheoreticalValues",
              chain.underlyingSymbol,
              chain.expiryDate,
            ).subscribe({
              next: (message) =>
                setSpots((current) => ({
                  ...current,
                  [favouriteKey(chain)]: nextFavouriteSpot(current[favouriteKey(chain)], message),
                })),
              error: () => {},
              complete: () => {},
            }),
          );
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
