import { addQuoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { ClientAtAGlance } from "./ClientAtAGlance";

addQuoteMessages();
addCockpitViewMessages();

const now = Date.parse("2026-12-20T10:00:00Z");
const leg = {
  OptionId: "near",
  Strike: "60000",
  Right: "Call",
  Ratio: 1,
  Direction: "Buy",
  ExpiryDate: "2026-12-25",
} as const;
const request = quoteStream({ RequestId: "now", ClientId: "gold-client", ClientName: "Acme", Legs: [leg] });
const tradedBefore = quoteStream({ RequestId: "old", ClientId: "gold-client", Status: "Accepted", Legs: [leg] });

const archived = {
  requestId: "old",
  legs: [{ optionId: "near", ratio: 1, direction: "Buy" }],
  quantity: 10,
  settledAt: "2026-12-20T07:00:00Z",
  outcome: "Traded",
  tradeSide: "Buy",
  tradePrice: 3_050,
  lastBid: null,
  lastAsk: 3_050,
};

function showTheClient(answer: () => Response) {
  vi.stubGlobal("fetch", async () => answer());
  const client = {
    describeAutoPricingRules: async () => ({ Rules: [], ClientTiers: [{ ClientId: "gold-client", Tier: "Gold" }] }),
  };
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client as unknown as QuoteRequestClient}>
        <ClientAtAGlance stream={request} streams={[request, tradedBefore]} now={now} />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return within(screen.getByRole("region", { name: i18next.t("blotter.lastPrices.client", { client: "Acme" }) }));
}

describe("the client of a request in the ticket", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("comes with its tier, its hit ratio and the last prices it was given on the option", async () => {
    const client = showTheClient(() => Response.json([archived]));

    const line = (await client.findAllByRole("row"))[1] as HTMLElement;
    expect(within(line).getByRole("rowheader").textContent).toMatch(/3\s?h/);
    expect(
      within(line)
        .getAllByRole("cell")
        .map((cell) => cell.textContent?.replaceAll(/\s/g, " ")),
    ).toEqual(["10", "—", "3 050,00", i18next.t("blotter.lastPrices.outcomes.bought")]);
    expect(await client.findByText("Gold")).toBeInTheDocument();
    expect(client.getByTitle(i18next.t("blotter.clientCard.hitRatio"))).toBeInTheDocument();
  });

  it("says when it was never given a price on the option", async () => {
    const client = showTheClient(() => Response.json([]));

    expect(await client.findByText(i18next.t("blotter.lastPrices.none"))).toBeInTheDocument();
    expect(client.queryByRole("table")).not.toBeInTheDocument();
  });

  it("says when the history does not answer, rather than that no price was given", async () => {
    const client = showTheClient(() => new Response(null, { status: 503 }));

    expect(await client.findByText(i18next.t("blotter.lastPrices.unavailable"))).toBeInTheDocument();
    expect(client.queryByText(i18next.t("blotter.lastPrices.none"))).not.toBeInTheDocument();
  });
});
