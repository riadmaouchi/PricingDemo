import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { SettingsHistory } from "../apps/cockpit/src/operations/SettingsHistory";
import { CompanionPanel } from "../apps/cockpit/src/shell/DeskCompanion";

const revision = {
  version: 4,
  volatility: 0.5512,
  riskFreeRate: 0.0412,
  dividendYield: 0,
  forcesVolatility: true,
  forcesCarry: true,
  origin: "Trader",
  changedBy: "alice",
  changedAt: "2026-12-03T09:45:00Z",
  reason: "Central bank tonight, the market has not moved yet",
};

const marks = {
  ExpiryDate: "2026-12-25",
  AtTheMoneyShift: 1.5,
  SkewShift: -0.5,
  Version: 1,
  Revisions: [
    {
      Version: 1,
      AtTheMoneyShift: 1.5,
      SkewShift: -0.5,
      ChangedBy: "bob",
      ChangedAtUnixMilliseconds: Date.parse("2026-12-03T09:30:00Z"),
      Reason: null,
    },
  ],
};

function answerOf(path: string) {
  if (path.endsWith("/expiries")) {
    return ["2026-12-25"];
  }
  if (path.includes("venue-announcements")) {
    const announcement = {
      venue: "Deribit",
      kind: "Maintenance",
      title: "Scheduled maintenance of the matching engine for all option products",
      publishedAt: "2026-12-03T08:00:00Z",
      link: null,
      underlyings: ["BTC"],
    };
    return { announcements: [announcement], unavailableVenues: [] };
  }
  if (path.includes("/revisions")) {
    return [revision];
  }
  if (path.includes("economic-events")) {
    return {
      events: [{ kind: "CentralBankDecision", scheduledAt: "2099-12-09T19:00:00Z", source: "FRED" }],
      unavailableKinds: [],
    };
  }
  return path.includes("underlying-pricing-parameters") ? { version: 4 } : [];
}

afterEach(() => vi.unstubAllGlobals());

function show(width: number, content: React.ReactNode) {
  vi.stubGlobal("fetch", async (path: string) => Response.json(answerOf(path)));
  document.body.style.width = `${width}px`;
  render(<QueryClientProvider client={new QueryClient()}>{content}</QueryClientProvider>);
}

it.each([1_280, 400])("shows the past settings without widening a page of %i px", async (width) => {
  show(width, <SettingsHistory underlyingSymbol="BTC" readMarks={async () => marks} />);

  await screen.findByText("bob");
  const history = screen.getByRole("region", { name: "Past parameters and marks" });

  expect(history.scrollWidth).toBeLessThanOrEqual(width);
});

it("shows the news whole in the panel beside the screen", async () => {
  show(1_280, <CompanionPanel shown="news" underlyingSymbol="BTC" chains={[]} onClose={() => {}} />);

  await screen.findByText(/Scheduled maintenance/);
  const content = document.querySelector(".desk-companion-content") as HTMLElement;

  expect(content.scrollWidth).toBeLessThanOrEqual(content.clientWidth);
});
