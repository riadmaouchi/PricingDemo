import { useQuery } from "@tanstack/react-query";
import { invokeOnOptionChainHub, optionChainConnection } from "../chains/optionChainHub";
import type * as Wire from "../wire/deskWire.generated";
import type { ProviderStatus } from "./providerCatalog";

export type VenueHealthMessage = Wire.VenueHealthMessage;

const venueHealthRefreshInMilliseconds = 5_000;
export const venueHealthUnderlying = "BTC";

export async function describeVenues(underlyingSymbol: string): Promise<VenueHealthMessage[]> {
  return invokeOnOptionChainHub(await optionChainConnection.connected(), "DescribeVenues", underlyingSymbol);
}

export function useVenueHealth(underlyingSymbol = venueHealthUnderlying, readVenueHealth = describeVenues) {
  return useQuery({
    queryKey: ["venue-health", underlyingSymbol],
    queryFn: () => readVenueHealth(underlyingSymbol),
    refetchInterval: venueHealthRefreshInMilliseconds,
  });
}

export function spotStatusOf(venue: string, health: readonly VenueHealthMessage[] | undefined): ProviderStatus {
  const line = health?.find((candidate) => candidate.Venue === venue);
  if (!health) {
    return "unknown";
  }
  if (!line || line.SpotQuotedAtUnixMilliseconds === null) {
    return "unavailable";
  }
  return line.IsSpotFresh ? "streaming" : "stale";
}

export function secondsSince(unixMilliseconds: number | null, nowUnixMilliseconds: number): number | null {
  return unixMilliseconds === null ? null : Math.max(0, Math.round((nowUnixMilliseconds - unixMilliseconds) / 1000));
}
