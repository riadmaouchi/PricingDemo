import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { AutoPricingRulesEditor } from "./AutoPricingRulesEditor";

const configured = {
  Rules: [
    {
      ClientTier: null,
      UnderlyingSymbol: "BTC",
      MinimumQuantity: "10",
      HalfSpreadInTicks: 3,
      SkewInTicks: -1,
      MinimumEdgeInTicks: 0,
      MinimumAbsoluteDelta: null,
      MaximumAbsoluteDelta: null,
      MaximumInventorySkewInTicks: 0,
      MaximumVegaSkewInTicks: 0,
      EventWideningInTicks: 0,
    },
  ],
  IsFromConfiguration: true,
  ChangedBy: null,
  ChangedAtUnixMilliseconds: null,
  ClientTiers: [],
};

function renderEditor(setResult: string | null = null) {
  const client = {
    describeAutoPricingRules: vi
      .fn()
      .mockResolvedValueOnce(configured)
      .mockResolvedValue({
        ...configured,
        IsFromConfiguration: false,
        ChangedBy: "alice",
        ChangedAtUnixMilliseconds: 0,
      }),
    setAutoPricingRules: vi.fn(async () => setResult),
    setClientTier: vi.fn(async () => null),
    hedge: vi.fn(async () => ({ IsExecuted: false, Refusal: "NoVenuePrice", Hedge: null })),
  } as unknown as QuoteRequestClient;
  render(
    <QuoteRequestClientContext.Provider value={client}>
      <AutoPricingRulesEditor />
    </QuoteRequestClientContext.Provider>,
  );
  return client;
}

const editor = () => screen.findByRole("region", { name: i18next.t("autoPricingRules.title") });
const field = (label: string, row: number) => screen.getByLabelText(`${i18next.t(label)} ${row}`);

describe("AutoPricingRulesEditor", () => {
  it("edits, adds and saves the rules, then shows who changed them", async () => {
    const client = renderEditor();
    expect(await editor()).toHaveTextContent(i18next.t("autoPricingRules.fromConfiguration"));

    fireEvent.change(field("autoPricingRules.halfSpread", 1), { target: { value: "4" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("autoPricingRules.add") }));
    fireEvent.change(field("autoPricingRules.underlying", 2), { target: { value: "eth" } });
    fireEvent.change(field("autoPricingRules.minimumDelta", 2), { target: { value: "0,4" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("autoPricingRules.save") }));

    await waitFor(() => expect(client.setAutoPricingRules).toHaveBeenCalled());
    expect(vi.mocked(client.setAutoPricingRules).mock.calls[0]?.[0]).toEqual([
      { ...configured.Rules[0], HalfSpreadInTicks: 4 },
      {
        ClientTier: null,
        UnderlyingSymbol: "ETH",
        MinimumQuantity: "0",
        HalfSpreadInTicks: 1,
        SkewInTicks: 0,
        MinimumEdgeInTicks: 0,
        MinimumAbsoluteDelta: 0.4,
        MaximumAbsoluteDelta: null,
        MaximumInventorySkewInTicks: 0,
        MaximumVegaSkewInTicks: 0,
        EventWideningInTicks: 0,
      },
    ]);
    await waitFor(async () => expect(await editor()).toHaveTextContent(/alice/));
  });

  it("removes a rule and says when nothing is left", async () => {
    renderEditor();
    await editor();

    fireEvent.click(screen.getByRole("button", { name: i18next.t("autoPricingRules.remove", { index: 1 }) }));

    expect(await editor()).toHaveTextContent(i18next.t("autoPricingRules.empty"));
  });

  it("refuses to send a rule it cannot read, and shows the desk refusal", async () => {
    const client = renderEditor("InvalidAutoPricingRules");
    await editor();

    fireEvent.change(field("autoPricingRules.skew", 1), { target: { value: "x" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("autoPricingRules.save") }));
    expect(screen.getByRole("alert")).toHaveTextContent(i18next.t("autoPricingRules.unreadable"));
    expect(client.setAutoPricingRules).not.toHaveBeenCalled();

    fireEvent.change(field("autoPricingRules.skew", 1), { target: { value: "60" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("autoPricingRules.save") }));
    await waitFor(() => expect(screen.getByRole("alert")).toHaveTextContent(i18next.t("autoPricingRules.refused")));
    expect(within(await editor()).queryByText(/alice/)).toBeNull();
  });
});
