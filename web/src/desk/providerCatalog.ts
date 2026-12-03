export type ProviderSection = "listings" | "spot" | "volatility" | "rates";

export type MarketDataProvider = {
  id: string;
  name: string;
  website: string;
  sections: ProviderSection[];
  feeds?: string[];
};

export const marketDataProviders: MarketDataProvider[] = [
  {
    id: "deribit",
    name: "Deribit",
    website: "https://www.deribit.com",
    sections: ["listings", "spot", "volatility"],
    feeds: ["dvol"],
  },
  { id: "okx", name: "OKX", website: "https://www.okx.com", sections: ["listings", "spot"] },
  { id: "bybit", name: "Bybit", website: "https://www.bybit.com", sections: ["listings", "spot"] },
  {
    id: "binance",
    name: "Binance",
    website: "https://www.binance.com",
    sections: ["listings", "spot", "volatility"],
    feeds: ["realizedVolatility"],
  },
  { id: "coinbase", name: "Coinbase", website: "https://www.coinbase.com", sections: ["spot"] },
  { id: "kraken", name: "Kraken", website: "https://www.kraken.com", sections: ["spot"] },
  { id: "bitstamp", name: "Bitstamp", website: "https://www.bitstamp.net", sections: ["spot"] },
  {
    id: "fred",
    name: "FRED · St. Louis Fed",
    website: "https://fred.stlouisfed.org/series/DGS3MO",
    sections: ["rates"],
    feeds: ["treasuryBill"],
  },
];

export const providerSections: ProviderSection[] = ["listings", "spot", "volatility", "rates"];

export function providersOf(section: ProviderSection): MarketDataProvider[] {
  return marketDataProviders.filter((provider) => provider.sections.includes(section));
}

export type OptionChainReconciliationSummary = {
  listedChains: number;
  revisedChains: number;
  addedContracts: number;
  listedOnVenues: number;
  revisedListings: number;
  delistedListings: number;
  unavailableVenues: string[];
};

export type CalibrationOutcome = {
  underlyingSymbol: string;
  isCalibrated: boolean;
  rejection: string | null;
  missingMarketData: string | null;
};

export type ProviderStatus = "answered" | "unavailable" | "unknown" | "streaming" | "stale";

export function listingStatusOf(
  providerId: string,
  lastReconciliation: OptionChainReconciliationSummary | null,
): ProviderStatus {
  if (lastReconciliation === null) {
    return "unknown";
  }
  return lastReconciliation.unavailableVenues.includes(providerId) ? "unavailable" : "answered";
}

export function calibrationStatusOf(lastCalibration: CalibrationOutcome[] | null): ProviderStatus {
  if (lastCalibration === null) {
    return "unknown";
  }
  return lastCalibration.some((outcome) => outcome.isCalibrated) ? "answered" : "unavailable";
}
