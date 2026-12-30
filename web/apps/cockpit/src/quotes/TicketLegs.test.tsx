import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { act, fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { packagePricedInVolatility } from "./quoteUnits.testkit";
import { TicketLegs } from "./TicketLegs";

addCockpitViewMessages();

const now = Date.UTC(2026, 11, 1);
const spread = packagePricedInVolatility(
  [
    { optionId: "low", direction: "Buy" },
    { optionId: "high", direction: "Sell" },
  ],
  { ExpiryDate: "2026-12-25", HalfSpreadInTicks: 2 },
);

function shownFor(stream: QuoteStreamMessage, priceByLeg = vi.fn(async () => {})) {
  const onFailure = vi.fn();
  render(
    <QuoteRequestClientContext.Provider value={{ priceByLeg } as unknown as QuoteRequestClient}>
      <TicketLegs stream={stream} now={now} onFailure={onFailure} />
    </QuoteRequestClientContext.Provider>,
  );
  return { priceByLeg, onFailure };
}

const plain = (text: string | null | undefined) => (text ?? "").replace(/\s/g, " ");
const form = () => plain(document.querySelector(".ticket-legs")?.textContent);
const input = (side: "bid" | "ask", leg: string) => screen.getByLabelText(i18next.t(`blotter.byLeg.${side}`, { leg }));
const type = (side: "bid" | "ask", leg: string, value: string) =>
  fireEvent.change(input(side, leg), { target: { value } });
const quote = () => screen.getByRole("button", { name: i18next.t("blotter.byLeg.apply") });
const [low, high] = ["+1 60 000 C", "−1 60 000 C"];

describe("options of a package in the ticket", () => {
  it("shows the volatility, the fair value and the market of every option, and the net risk", () => {
    shownFor({
      ...spread,
      DeskPricing: spread.DeskPricing && {
        ...spread.DeskPricing,
        DeskDollarDeltaIfClientBuys: "-12000",
        DeskVegaIfClientBuys: "340.4",
      },
    });
    const rows = screen.getAllByRole("row").slice(1);

    expect(rows).toHaveLength(4);
    expect(within(rows[0] as HTMLElement).getByRole("rowheader").textContent).toContain("+1");
    expect(plain(rows[0]?.textContent)).toContain("50,003 393,98");
    expect(plain(rows[1]?.textContent)).toMatch(/^Marché49,6\d50,5\d$/);
    expect(form()).toContain("Risque net si le client achète : delta -12 000 $, vega +340 $ par point.");
    expect(form()).toContain("Paquet — / —");
    expect(quote()).toBeDisabled();
  });

  it("quotes the package from prices typed in volatility, once every option has both sides", async () => {
    const { priceByLeg } = shownFor(spread);
    type("bid", low, "49,8");
    type("ask", low, "50,2");
    type("bid", high, "49,8");
    expect(quote()).toBeDisabled();
    type("ask", high, "50,2");
    expect(form()).toContain("Paquet -30,00 / 30,00");

    await act(async () => fireEvent.click(quote()));
    expect(priceByLeg).toHaveBeenCalledExactlyOnceWith("request-1", [
      { OptionId: "low", Bid: "3380.00", Ask: "3410.00" },
      { OptionId: "high", Bid: "3380.00", Ask: "3410.00" },
    ]);
  });

  it("keeps the same prices when the unit changes", () => {
    shownFor(spread);
    type("bid", low, "49,8");
    fireEvent.click(screen.getByRole("radio", { name: i18next.t("station.prices.units.dollars") }));

    expect(input("bid", low)).toHaveValue("3380,00");
    expect(input("ask", low)).toHaveValue("");
  });

  it("starts from the market or from the fair value, option by option", () => {
    shownFor(spread);
    fireEvent.click(screen.getByRole("radio", { name: i18next.t("station.prices.units.dollars") }));
    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.shortcuts.joinTheMarket") }));
    expect([input("bid", high), input("ask", high)].map((side) => (side as HTMLInputElement).value)).toEqual([
      "3370,00",
      "3430,00",
    ]);
    expect(form()).toContain("Paquet -60,00 / 60,00");

    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.shortcuts.aroundTheFair", { ticks: 2 }) }));
    expect(form()).toContain("Paquet -25,00 / 25,00");
  });

  it("does not join a market that misses a side", () => {
    shownFor({
      ...spread,
      DeskPricing: spread.DeskPricing && {
        ...spread.DeskPricing,
        PricedWith: spread.DeskPricing.PricedWith.map((leg) => ({ ...leg, ScreenAsk: null })),
      },
    });

    expect(screen.getByRole("button", { name: i18next.t("blotter.shortcuts.joinTheMarket") })).toBeDisabled();
  });

  it("refuses a package bid above its fair value, and marks a text it cannot read", () => {
    shownFor({ ...spread, TheoreticalValue: -40 });
    type("bid", low, "49,8");
    type("ask", low, "50,2");
    type("bid", high, "49,8");
    type("ask", high, "50,2");
    expect(form()).toContain(i18next.t("station.prices.crossesTheFair"));
    expect(quote()).toBeDisabled();

    type("ask", high, "abc");
    expect(input("ask", high)).toHaveAttribute("aria-invalid", "true");
    expect(form()).toContain("Paquet — / ");
  });

  it("starts from the prices already applied, tells a refusal, and only reads once the request is closed", async () => {
    const applied = {
      ...spread,
      ManualLegQuotes: [
        { OptionId: "low", Bid: "3380", Ask: "3410" },
        { OptionId: "high", Bid: "3380", Ask: "3410" },
      ],
    };
    const { onFailure } = shownFor(
      applied,
      vi.fn(async () => Promise.reject(new Error("closed"))),
    );
    expect(quote()).toBeEnabled();
    await act(async () => fireEvent.click(quote()));
    expect(onFailure).toHaveBeenCalledExactlyOnceWith("closed");

    document.body.replaceChildren();
    shownFor({ ...applied, Actions: [] });
    expect(screen.queryByRole("textbox")).toBeNull();
    expect(screen.queryByRole("button")).toBeNull();
    expect(plain(screen.getAllByRole("row")[1]?.textContent)).toMatch(/49,7\d|49,8\d/);
  });

  it("names the expiry of each option when the package spans several", () => {
    shownFor(
      packagePricedInVolatility([
        { optionId: "near", direction: "Sell", expiryDate: "2026-12-25" },
        { optionId: "far", direction: "Buy", expiryDate: "2027-01-29" },
      ]),
    );
    const names = screen.getAllByRole("rowheader").map((name) => name.textContent);

    expect(names[0]).toMatch(/25/);
    expect(names[2]).toMatch(/29/);
  });
});
