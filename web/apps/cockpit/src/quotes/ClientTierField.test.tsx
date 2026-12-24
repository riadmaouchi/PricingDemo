import { QuoteRequestClientContext } from "@pricing/desk-kit/quotes/clientQuoteRequests";
import type { QuoteRequestClient } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { AutoPricingRulesMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { describe, expect, it, vi } from "vitest";
import { ClientTierField, tiersKnownTo } from "./ClientTierField";

const rules: AutoPricingRulesMessage = {
  Rules: [
    {
      ClientTier: "Gold",
      UnderlyingSymbol: null,
      MinimumQuantity: "0",
      HalfSpreadInTicks: 1,
      SkewInTicks: 0,
      MinimumEdgeInTicks: 0,
      MinimumAbsoluteDelta: null,
      MaximumAbsoluteDelta: null,
      MaximumInventorySkewInTicks: 0,
      MaximumVegaSkewInTicks: 0,
      EventWideningInTicks: 0,
    },
  ],
  IsFromConfiguration: false,
  ChangedBy: "alice",
  ChangedAtUnixMilliseconds: null,
  ClientTiers: [{ ClientId: "client-1", Tier: "Silver" }],
};

function fieldFor(
  clientId: string,
  setClientTier = vi.fn(async (_clientId: string, _tier: string | null) => null as string | null),
) {
  const client = { describeAutoPricingRules: vi.fn(async () => rules), setClientTier } as unknown as QuoteRequestClient;
  render(
    <QuoteRequestClientContext.Provider value={client}>
      <ClientTierField clientId={clientId} />
    </QuoteRequestClientContext.Provider>,
  );
  return setClientTier;
}

describe("pricing tier of a client", () => {
  it("offers the tiers the rules and the desk already name", () => {
    expect(tiersKnownTo(rules)).toEqual(["Gold", "Silver"]);
  });

  it("shows the tier of the client and saves the one the trader types, trimmed", async () => {
    const setClientTier = fieldFor("client-1");
    const input = screen.getByLabelText(i18next.t("blotter.clientCard.tier"));
    await waitFor(() => expect(input).toHaveValue("Silver"));

    fireEvent.change(input, { target: { value: " Gold " } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.clientCard.saveTier") }));

    await waitFor(() => expect(screen.getByText(i18next.t("blotter.clientCard.tierSaved"))).toBeInTheDocument());
    expect(setClientTier).toHaveBeenCalledWith("client-1", "Gold");
  });

  it("takes a client out of any tier when the field is emptied, and says when the desk refuses", async () => {
    const setClientTier = fieldFor(
      "client-2",
      vi.fn(async () => "InvalidClientTier"),
    );
    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.clientCard.saveTier") }));

    await waitFor(() => expect(screen.getByText(i18next.t("blotter.clientCard.tierRefused"))).toBeInTheDocument());
    expect(setClientTier).toHaveBeenCalledWith("client-2", null);
  });
});
