// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { describeCalibration, MarketDataProviders } from "./MarketDataProviders";
import { calibrationStatusOf, listingStatusOf, providersOf } from "./providerCatalog";

vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn() } }));

const reconciliation = {
  listedChains: 3,
  revisedChains: 1,
  addedContracts: 0,
  listedOnVenues: 0,
  revisedListings: 0,
  delistedListings: 0,
  unavailableVenues: ["okx"],
};
const calibration = [
  { underlyingSymbol: "BTC", isCalibrated: true, rejection: null, missingMarketData: null },
  { underlyingSymbol: "HYPE", isCalibrated: false, rejection: null, missingMarketData: "realized volatility" },
];

function gateway(path: string, init?: RequestInit): Response {
  if (path === "/api/instruments/option-chains/reconciliations" && init?.method === "POST") {
    return new Response(JSON.stringify(reconciliation), { status: 200 });
  }
  if (path.startsWith("/api/instruments/underlyings")) {
    return new Response(JSON.stringify(["BTC", "HYPE"]), { status: 200 });
  }
  if (path.endsWith("/calibrations") && init?.method === "POST") {
    return new Response(JSON.stringify(calibration), { status: 200 });
  }
  return new Response(null, { status: 404 });
}

describe("market data providers", () => {
  beforeEach(() =>
    vi.stubGlobal(
      "fetch",
      vi.fn(async (path: string, init?: RequestInit) => gateway(path, init)),
    ),
  );
  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
  });

  it("groups every source by what it provides to the desk", () => {
    expect(providersOf("listings").map((provider) => provider.id)).toEqual(["deribit", "okx", "bybit", "binance"]);
    expect(providersOf("spot")).toHaveLength(7);
    expect(providersOf("volatility").map((provider) => provider.id)).toEqual(["deribit", "binance"]);
    expect(providersOf("rates").map((provider) => provider.id)).toEqual(["fred"]);
  });

  it("knows the state of a source only once it was queried", () => {
    expect(listingStatusOf("okx", null)).toBe("unknown");
    expect(listingStatusOf("okx", reconciliation)).toBe("unavailable");
    expect(listingStatusOf("deribit", reconciliation)).toBe("answered");
    expect(calibrationStatusOf(null)).toBe("unknown");
    expect(calibrationStatusOf(calibration)).toBe("answered");
  });

  it("explains why an underlying could not be calibrated", () => {
    expect(describeCalibration(i18next.t, calibration[0] as (typeof calibration)[number])).toBe("calibré");
    expect(describeCalibration(i18next.t, calibration[1] as (typeof calibration)[number])).toBe(
      "donnée manquante : realized volatility",
    );
  });

  it("shows each venue that did not answer the last synchronization", async () => {
    render(
      <QueryClientProvider client={new QueryClient()}>
        <MarketDataProviders readVenueHealth={async () => []} />
      </QueryClientProvider>,
    );
    const listings = screen.getByRole("region", { name: "Listings" });
    expect(within(listings).getByRole("heading", { name: "Listings" })).toHaveAttribute(
      "title",
      i18next.t("providers.sections.listings.description"),
    );
    expect(listings.querySelector(".provider-section-header p")).toBeNull();
    expect(within(listings).getAllByTitle("Pas encore interrogé")).toHaveLength(4);

    fireEvent.click(within(listings).getByRole("button", { name: /Synchroniser/ }));

    await waitFor(() => expect(within(listings).getAllByTitle("A répondu")).toHaveLength(3));
    expect(within(listings).getAllByTitle("Indisponible")).toHaveLength(1);
    expect(within(listings).getByText(/Dernière exécution/)).toBeInTheDocument();
  });

  it("lists the calibration outcome of every underlying", async () => {
    render(
      <QueryClientProvider client={new QueryClient()}>
        <MarketDataProviders readVenueHealth={async () => []} />
      </QueryClientProvider>,
    );
    const volatility = screen.getByRole("region", { name: "Volatilité" });

    fireEvent.click(within(volatility).getByRole("button", { name: /Calibrer/ }));

    expect(await within(volatility).findByText(/donnée manquante : realized volatility/)).toBeInTheDocument();
    expect(within(volatility).getByText("BTC").parentElement).toHaveTextContent("BTC calibré");
    expect(
      within(screen.getByRole("region", { name: "Taux sans risque" })).getByRole("link", { name: /FRED/ }),
    ).toHaveAttribute("href", "https://fred.stlouisfed.org/series/DGS3MO");
  });
});
