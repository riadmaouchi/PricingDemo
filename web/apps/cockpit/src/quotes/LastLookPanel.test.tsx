import { addQuoteMessages } from "@pricing/desk-kit/i18n/quoteMessages";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";
import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { LastLookPanel } from "./LastLookPanel";

addQuoteMessages();
addCockpitViewMessages();

const at = Date.UTC(2026, 11, 22, 9, 30, 0);

function hit(overrides: Partial<Wire.LastLookHitMessage>): Wire.LastLookHitMessage {
  return {
    AtUnixMilliseconds: at,
    Side: "Buy",
    SeenVersion: 1,
    SeenPrice: "3615",
    ServedVersion: 1,
    ServedPrice: "3615",
    Outcome: "AcceptedAtThePriceSeen",
    ImprovementForTheClient: null,
    Refusal: null,
    ...overrides,
  };
}

const lastLookOf = (hits: Wire.LastLookHitMessage[]): Wire.LastLookMessage => ({
  QuoteValidityMilliseconds: 2_000,
  MarketDataToleranceMilliseconds: 10_000,
  Hits: hits,
});

const panel = () => screen.getByRole("region", { name: i18next.t("blotter.lastLook.title") });

describe("last look of a request", () => {
  it("states the rule with the validity and the market data age the desk applies, and says when nothing was hit", () => {
    render(<LastLookPanel lastLook={lastLookOf([])} />);

    expect(panel()).toHaveTextContent(i18next.t("blotter.lastLook.rule", { validity: "2", tolerance: "10" }));
    expect(panel()).toHaveTextContent(i18next.t("blotter.lastLook.noHit"));
  });

  it("tells each hit, the latest first: accepted at the price seen, at a better price with the gain, or refused with its reason in words", () => {
    render(
      <LastLookPanel
        lastLook={lastLookOf([
          hit({}),
          hit({
            AtUnixMilliseconds: at + 2_000,
            Side: "Sell",
            SeenVersion: 2,
            SeenPrice: "3590",
            ServedVersion: 3,
            ServedPrice: "3600",
            Outcome: "AcceptedAtABetterPrice",
            ImprovementForTheClient: "10",
          }),
          hit({
            AtUnixMilliseconds: at + 1_000,
            SeenVersion: 1,
            ServedVersion: 2,
            ServedPrice: "3625",
            Outcome: "Refused",
            Refusal: "StaleQuote",
          }),
        ])}
      />,
    );

    const hits = within(panel()).getAllByRole("listitem");
    expect(hits.map((item) => item.dataset.outcome)).toEqual([
      "AcceptedAtABetterPrice",
      "Refused",
      "AcceptedAtThePriceSeen",
    ]);
    expect(hits[0]).toHaveTextContent(i18next.t("blotter.lastLook.sell"));
    expect(hits[0]).toHaveTextContent(/3\s?600.*v3.*10.*3\s?590.*v2/);
    expect(hits[1]).toHaveTextContent(i18next.t("quotes.rejection.StaleQuote"));
    expect(hits[1]).toHaveTextContent(/3\s?625.*v2/);
    expect(hits[2]).toHaveTextContent(/3\s?615.*v1/);
    expect(hits[2]?.querySelector("time")).toHaveAttribute("dateTime", new Date(at).toISOString());
  });

  it("names a refusal without a current price and a refusal it does not know", () => {
    render(
      <LastLookPanel
        lastLook={lastLookOf([
          hit({ Outcome: "Refused", Refusal: "MarketDataStale", ServedVersion: null, ServedPrice: null }),
          hit({
            AtUnixMilliseconds: at + 1,
            Outcome: "Refused",
            Refusal: "SomethingNew",
            ServedVersion: null,
            ServedPrice: null,
          }),
        ])}
      />,
    );

    const [unknown, stale] = within(panel()).getAllByRole("listitem");
    expect(stale).toHaveTextContent(i18next.t("quotes.rejection.MarketDataStale"));
    expect(stale?.querySelector(".last-look-current")).toBeNull();
    expect(unknown).toHaveTextContent("SomethingNew");
  });

  it("reads a refusal without its reason as a request no longer streaming, and a price it never had as a dash", () => {
    render(
      <LastLookPanel
        lastLook={lastLookOf([
          hit({ Outcome: "Refused", Refusal: null, SeenPrice: null, ServedVersion: 4, ServedPrice: null }),
        ])}
      />,
    );

    const [refused] = within(panel()).getAllByRole("listitem");
    expect(refused).toHaveTextContent(i18next.t("quotes.rejection.NotStreaming"));
    expect(refused).toHaveTextContent(/—.*v1/);
    expect(refused?.querySelector(".last-look-current")).toHaveTextContent(/—.*v4/);
  });

  it("follows the request as its hits arrive, and keeps what it shows while nothing changes", () => {
    const first = lastLookOf([hit({})]);
    const { rerender } = render(<LastLookPanel lastLook={first} />);
    rerender(<LastLookPanel lastLook={first} />);
    expect(within(panel()).getAllByRole("listitem")).toHaveLength(1);

    rerender(
      <LastLookPanel
        lastLook={{
          QuoteValidityMilliseconds: 3_000,
          MarketDataToleranceMilliseconds: 5_000,
          Hits: [
            hit({}),
            hit({
              AtUnixMilliseconds: at + 1_000,
              Side: "Sell",
              Outcome: "AcceptedAtABetterPrice",
              ImprovementForTheClient: "5",
            }),
            hit({ AtUnixMilliseconds: at + 2_000, Outcome: "Refused", Refusal: "StaleQuote", ServedVersion: null }),
          ],
        }}
      />,
    );
    expect(panel()).toHaveTextContent(i18next.t("blotter.lastLook.rule", { validity: "3", tolerance: "5" }));
    expect(
      within(panel())
        .getAllByRole("listitem")
        .map((item) => item.dataset.outcome),
    ).toEqual(["Refused", "AcceptedAtABetterPrice", "AcceptedAtThePriceSeen"]);

    rerender(<LastLookPanel lastLook={lastLookOf([])} />);
    expect(panel()).toHaveTextContent(i18next.t("blotter.lastLook.noHit"));

    rerender(<LastLookPanel lastLook={null} />);
    expect(screen.queryByRole("region", { name: i18next.t("blotter.lastLook.title") })).toBeNull();
  });

  it("shows nothing for a request the desk sent without its last look", () => {
    const { container } = render(<LastLookPanel lastLook={null} />);

    expect(container).toBeEmptyDOMElement();
  });
});
