import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { LegQuotes, legQuotesToWire } from "./LegQuotes";

const spread = quoteStream({
  StrategyName: "Call spread",
  Legs: [
    { OptionId: "low", Strike: "60000", Right: "Call", Ratio: 1, Direction: "Buy", ExpiryDate: null },
    { OptionId: "high", Strike: "65000", Right: "Call", Ratio: 2, Direction: "Sell", ExpiryDate: null },
  ],
});

function form(stream = spread, priceByLeg = vi.fn(async () => {})) {
  const onFailure = vi.fn();
  render(
    <QuoteRequestClientContext.Provider value={{ priceByLeg } as unknown as QuoteRequestClient}>
      <LegQuotes stream={stream} onFailure={onFailure} />
    </QuoteRequestClientContext.Provider>,
  );
  return { priceByLeg, onFailure };
}

const input = (side: "bid" | "ask", leg: string) => screen.getByLabelText(i18next.t(`blotter.byLeg.${side}`, { leg }));

describe("price by leg", () => {
  it("reads a two-way price for every leg, positive and the bid below the ask, or none", () => {
    const toWire = (text: string) => (text === "" ? null : text);

    expect(
      legQuotesToWire(spread, { low: { bid: "2980", ask: "3020" }, high: { bid: "1190", ask: "1215" } }, toWire),
    ).toEqual([
      { OptionId: "low", Bid: "2980", Ask: "3020" },
      { OptionId: "high", Bid: "1190", Ask: "1215" },
    ]);
    expect(legQuotesToWire(spread, { low: { bid: "2980", ask: "3020" } }, toWire)).toBeNull();
    expect(
      legQuotesToWire(spread, { low: { bid: "3020", ask: "2980" }, high: { bid: "1190", ask: "1215" } }, toWire),
    ).toBeNull();
    expect(
      legQuotesToWire(spread, { low: { bid: "0", ask: "2980" }, high: { bid: "1190", ask: "1215" } }, toWire),
    ).toBeNull();
  });

  it("quotes the package by leg once every leg has its prices, in the trader's language", async () => {
    const { priceByLeg } = form();
    const apply = screen.getByRole("button", { name: i18next.t("blotter.byLeg.apply") });
    expect(apply).toBeDisabled();

    fireEvent.change(input("bid", "+1 60 000 C"), { target: { value: "2 980,5" } });
    fireEvent.change(input("ask", "+1 60 000 C"), { target: { value: "3 020" } });
    fireEvent.change(input("bid", "−2 65 000 C"), { target: { value: "1 190" } });
    fireEvent.change(input("ask", "−2 65 000 C"), { target: { value: "1 215" } });
    fireEvent.click(apply);

    await waitFor(() =>
      expect(priceByLeg).toHaveBeenCalledWith("request-1", [
        { OptionId: "low", Bid: "2980.5", Ask: "3020" },
        { OptionId: "high", Bid: "1190", Ask: "1215" },
      ]),
    );
  });

  it("starts from the leg prices already applied and reports a refusal", async () => {
    const refused = vi.fn(async () =>
      Promise.reject(new Error("HubException: A manual bid cannot cross the desk fair.")),
    );
    const { onFailure } = form(
      {
        ...spread,
        ManualLegQuotes: [
          { OptionId: "low", Bid: "2980", Ask: "3020" },
          { OptionId: "high", Bid: "1190", Ask: "1215" },
        ],
      },
      refused,
    );

    expect(input("ask", "−2 65 000 C")).toHaveValue("1215");
    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.byLeg.apply") }));

    await waitFor(() => expect(onFailure).toHaveBeenCalledWith("A manual bid cannot cross the desk fair."));
  });
});
