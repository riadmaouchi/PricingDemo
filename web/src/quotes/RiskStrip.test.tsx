import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { type QuoteRequestClient, QuoteRequestClientContext } from "./quoteRequestClient";
import type { DeskQuotingMessage } from "./quoteStreams";
import { RiskStrip } from "./RiskStrip";

function deskOf(overrides: Partial<DeskQuotingMessage>): DeskQuotingMessage {
  return {
    IsHalted: false,
    HaltedAtUnixMilliseconds: null,
    HaltedBy: null,
    Reason: null,
    Exposure: [],
    NetVegaPerVolatilityPoint: "0",
    MaximumNetDollarDeltaPerUnderlying: "5000000",
    MaximumNetVegaPerVolatilityPoint: "250000",
    ...overrides,
  };
}

function renderStrip(desk: DeskQuotingMessage) {
  const client = { describeDesk: vi.fn(async () => desk) } as unknown as QuoteRequestClient;
  render(
    <QuoteRequestClientContext.Provider value={client}>
      <RiskStrip />
    </QuoteRequestClientContext.Provider>,
  );
  return client;
}

describe("RiskStrip", () => {
  it("shows each underlying delta and the net vega against their limits, the closest first", async () => {
    renderStrip(
      deskOf({
        Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-4500000", VegaPerVolatilityPoint: "-200" }],
        NetVegaPerVolatilityPoint: "-1000",
      }),
    );

    const strip = await screen.findByRole("region", { name: i18next.t("riskStrip.title") });
    const limits = within(strip).getAllByRole("listitem");
    expect(limits.map((limit) => limit.dataset.level)).toEqual(["close", "comfortable"]);
    expect(limits[0]).toHaveTextContent(/BTC/);
    expect(limits[0]).toHaveTextContent(/90/);
    expect(within(strip).getByRole("status")).toHaveTextContent(i18next.t("riskStrip.quoting"));
    expect(within(limits[0] as HTMLElement).getByRole("meter")).toHaveAttribute("value", "0.9");
  });

  it("says when quoting is halted and when the desk holds nothing", async () => {
    renderStrip(deskOf({ IsHalted: true, HaltedBy: "alice", Reason: "venue outage" }));

    const strip = await screen.findByRole("region", { name: i18next.t("riskStrip.title") });
    expect(strip).toHaveAttribute("data-halted", "true");
    expect(within(strip).getByRole("status")).toHaveTextContent(i18next.t("riskStrip.halted"));
    expect(strip).toHaveTextContent(i18next.t("riskStrip.flat"));
  });

  it("shows nothing until the desk answers", () => {
    const client = {
      describeDesk: vi.fn(() => new Promise<DeskQuotingMessage>(() => {})),
    } as unknown as QuoteRequestClient;
    render(
      <QuoteRequestClientContext.Provider value={client}>
        <RiskStrip />
      </QuoteRequestClientContext.Provider>,
    );

    expect(screen.queryByRole("region")).toBeNull();
  });
});
