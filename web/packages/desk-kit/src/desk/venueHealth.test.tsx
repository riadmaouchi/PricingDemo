// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { startDeskTranslations } from "../i18n/deskLanguage";
import { MarketDataProviders } from "./MarketDataProviders";
import { secondsSince, spotStatusOf, type VenueHealthMessage } from "./venueHealth";

startDeskTranslations();

const now = Date.UTC(2026, 10, 27, 18, 0, 0);

function venue(overrides: Partial<VenueHealthMessage>): VenueHealthMessage {
  return {
    Venue: "okx",
    SpotPrice: 60_010,
    SpotQuotedAtUnixMilliseconds: now - 3_000,
    IsSpotFresh: true,
    OptionsQuotedAtUnixMilliseconds: now - 5_000,
    QuotedExpiries: 12,
    AreOptionsFresh: true,
    ...overrides,
  };
}

describe("venue health", () => {
  afterEach(() => {
    cleanup();
    vi.useRealTimers();
  });

  it("tells a contributing venue from a silent one and from one never heard of", () => {
    const health = [
      venue({}),
      venue({ Venue: "kraken", IsSpotFresh: false }),
      venue({ Venue: "deribit", SpotQuotedAtUnixMilliseconds: null }),
    ];

    expect(spotStatusOf("okx", health)).toBe("streaming");
    expect(spotStatusOf("kraken", health)).toBe("stale");
    expect(spotStatusOf("deribit", health)).toBe("unavailable");
    expect(spotStatusOf("bitstamp", health)).toBe("unavailable");
    expect(spotStatusOf("okx", undefined)).toBe("unknown");
  });

  it("counts whole seconds since a quote and never a negative age", () => {
    expect(secondsSince(now - 2_400, now)).toBe(2);
    expect(secondsSince(now + 1_000, now)).toBe(0);
    expect(secondsSince(null, now)).toBeNull();
  });

  it("shows in the providers how long ago each venue quoted its spot and its options", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(now);
    render(
      <QueryClientProvider client={new QueryClient()}>
        <MarketDataProviders
          readVenueHealth={async () => [
            venue({}),
            venue({
              Venue: "kraken",
              IsSpotFresh: false,
              SpotQuotedAtUnixMilliseconds: now - 40_000,
              OptionsQuotedAtUnixMilliseconds: null,
            }),
            venue({
              Venue: "deribit",
              AreOptionsFresh: false,
              OptionsQuotedAtUnixMilliseconds: now - 300_000,
              QuotedExpiries: 3,
            }),
          ]}
        />
      </QueryClientProvider>,
    );
    const spot = screen.getByRole("region", { name: "Indice spot composite" });

    expect(await within(spot).findByTestId("venue-health-okx")).toHaveTextContent(
      "spot il y a 3 s · options il y a 5 s (12 échéances)",
    );
    expect(within(spot).getByTestId("venue-health-kraken")).toHaveTextContent(/^spot il y a 40 s$/);
    expect(within(spot).getByTestId("venue-health-deribit")).toHaveTextContent(
      "options il y a 300 s (3 échéances) (périmées)",
    );
    expect(within(spot).getAllByTitle("Ne cote plus")).toHaveLength(1);
    expect(within(spot).getAllByTitle("Indisponible")).toHaveLength(4);
  });
});
