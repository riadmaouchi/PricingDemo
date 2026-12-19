import { act, render, screen, within } from "@testing-library/react";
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

  it("follows the desk as it changes, and keeps what it shows when a refresh fails", async () => {
    vi.useFakeTimers({ toFake: ["setInterval", "clearInterval"] });
    const describeDesk = vi
      .fn<() => Promise<DeskQuotingMessage>>()
      .mockResolvedValueOnce(deskOf({}))
      .mockResolvedValueOnce(
        deskOf({ Exposure: [{ UnderlyingSymbol: "ETH", DollarDelta: "5000000", VegaPerVolatilityPoint: "1" }] }),
      )
      .mockRejectedValueOnce(new Error("gateway down"))
      .mockResolvedValue(deskOf({ IsHalted: true }));
    render(
      <QuoteRequestClientContext.Provider value={{ describeDesk } as unknown as QuoteRequestClient}>
        <RiskStrip />
      </QuoteRequestClientContext.Provider>,
    );
    const strip = await screen.findByRole("region", { name: i18next.t("riskStrip.title") });
    expect(strip).toHaveTextContent(i18next.t("riskStrip.flat"));

    await act(async () => {
      vi.advanceTimersByTime(3_000);
    });
    expect(within(strip).getAllByRole("listitem")[0]?.dataset.level).toBe("beyond");

    await act(async () => {
      vi.advanceTimersByTime(3_000);
    });
    expect(within(strip).getAllByRole("listitem")[0]).toHaveTextContent(/ETH/);

    await act(async () => {
      vi.advanceTimersByTime(3_000);
    });
    expect(strip).toHaveAttribute("data-halted", "true");
    vi.useRealTimers();
  });

  it("speaks the trader's language once it changes", async () => {
    renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-1000000", VegaPerVolatilityPoint: "-200" }] }),
    );
    const strip = await screen.findByRole("region", { name: i18next.t("riskStrip.title") });

    await act(async () => {
      await i18next.changeLanguage("en");
    });
    expect(strip).toHaveAccessibleName("Desk risk");
    expect(strip).toHaveTextContent("Quoting");

    await act(async () => {
      await i18next.changeLanguage("fr");
    });
    expect(strip).toHaveTextContent("Cotation ouverte");
  });
});
