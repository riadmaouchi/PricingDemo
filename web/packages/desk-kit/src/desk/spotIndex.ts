import type { MarketDataProvider } from "./providerCatalog";
import type { VenueHealthMessage } from "./venueHealth";

export type VenueSpotState = "contributes" | "stale" | "silent";

export type VenueSpotLine = {
  venue: string;
  name: string;
  website: string;
  spotPrice: number | null;
  ageInSeconds: number | null;
  gapInBasisPoints: number | null;
  state: VenueSpotState;
};

export type CompositeSpot = { price: number; contributors: number };

export type VenueOptionQuotesState = "fresh" | "stale" | "none";

export type VenueOptionQuotesLine = {
  venue: string;
  name: string;
  quotedExpiries: number;
  ageInSeconds: number | null;
  state: VenueOptionQuotesState;
};

function ageOf(quotedAtUnixMilliseconds: number | null, nowUnixMilliseconds: number): number | null {
  return quotedAtUnixMilliseconds === null
    ? null
    : Math.max(0, Math.floor((nowUnixMilliseconds - quotedAtUnixMilliseconds) / 1000));
}

export function compositeSpotOf(health: readonly VenueHealthMessage[]): CompositeSpot | null {
  const fresh = health
    .filter((line) => line.IsSpotFresh && line.SpotPrice > 0)
    .map((line) => line.SpotPrice)
    .sort((left, right) => left - right);
  if (fresh.length === 0) {
    return null;
  }
  const middle = Math.floor(fresh.length / 2);
  const price =
    fresh.length % 2 === 1 ? (fresh[middle] ?? Number.NaN) : ((fresh[middle - 1] ?? 0) + (fresh[middle] ?? 0)) / 2;
  return { price, contributors: fresh.length };
}

function spotStateOf(spotPrice: number | null, isFresh: boolean): VenueSpotLine["state"] {
  if (spotPrice === null) {
    return "silent";
  }
  return isFresh ? "contributes" : "stale";
}

function optionQuotesStateOf(ageInSeconds: number | null, isFresh: boolean): VenueOptionQuotesLine["state"] {
  if (ageInSeconds === null) {
    return "none";
  }
  return isFresh ? "fresh" : "stale";
}

export function venueSpotLinesOf(
  providers: readonly MarketDataProvider[],
  health: readonly VenueHealthMessage[],
  nowUnixMilliseconds: number,
): VenueSpotLine[] {
  const composite = compositeSpotOf(health);
  return providers.map((provider) => {
    const line = health.find((candidate) => candidate.Venue === provider.id);
    const spotPrice = line && line.SpotPrice > 0 ? line.SpotPrice : null;
    return {
      venue: provider.id,
      name: provider.name,
      website: provider.website,
      spotPrice,
      ageInSeconds: line ? ageOf(line.SpotQuotedAtUnixMilliseconds, nowUnixMilliseconds) : null,
      gapInBasisPoints:
        spotPrice !== null && composite ? ((spotPrice - composite.price) / composite.price) * 10_000 : null,
      state: spotStateOf(spotPrice, line?.IsSpotFresh === true),
    };
  });
}

export function venueOptionQuotesLinesOf(
  providers: readonly MarketDataProvider[],
  health: readonly VenueHealthMessage[],
  nowUnixMilliseconds: number,
): VenueOptionQuotesLine[] {
  return providers.map((provider) => {
    const line = health.find((candidate) => candidate.Venue === provider.id);
    const ageInSeconds = line ? ageOf(line.OptionsQuotedAtUnixMilliseconds, nowUnixMilliseconds) : null;
    return {
      venue: provider.id,
      name: provider.name,
      quotedExpiries: line?.QuotedExpiries ?? 0,
      ageInSeconds,
      state: optionQuotesStateOf(ageInSeconds, line?.AreOptionsFresh === true),
    };
  });
}
