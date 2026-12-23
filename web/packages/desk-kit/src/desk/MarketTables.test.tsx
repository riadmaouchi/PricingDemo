import { render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { formattersFor } from "../i18n/deskLanguage";
import { OptionQuotesTable, SpotIndexTable } from "./MarketTables";
import { providersOf } from "./providerCatalog";
import type { VenueHealthMessage } from "./venueHealth";

const now = Date.UTC(2026, 11, 3, 10, 0, 30);
const formatters = formattersFor("fr");
const basisPoints = new Intl.NumberFormat(formatters.price.resolvedOptions().locale, {
  maximumFractionDigits: 1,
  signDisplay: "exceptZero",
});

function venue(id: string, overrides: Partial<VenueHealthMessage> = {}): VenueHealthMessage {
  return {
    Venue: id,
    SpotPrice: 60_000,
    SpotQuotedAtUnixMilliseconds: now - 2_000,
    IsSpotFresh: true,
    OptionsQuotedAtUnixMilliseconds: now - 11_000,
    QuotedExpiries: 8,
    AreOptionsFresh: true,
    ...overrides,
  };
}

function bodyRowNamed(table: HTMLElement, name: string): HTMLElement {
  const row = within(table)
    .getAllByRole("row")
    .find((candidate) => within(candidate).queryAllByRole("cell")[0]?.textContent === name);
  if (!row) {
    throw new Error(`no row ${name}`);
  }
  return row;
}

const cellsOf = (row: HTMLElement) => within(row).getAllByRole("cell");
const nameOf = (id: string) =>
  providersOf("spot")
    .concat(providersOf("listings"))
    .find((provider) => provider.id === id)?.name ?? id;

describe("spot index table", () => {
  const health = [
    venue("binance", { SpotPrice: 60_030 }),
    venue("okx", { SpotPrice: 59_990 }),
    venue("bybit", { SpotPrice: 60_010 }),
    venue("kraken", { SpotPrice: 60_100, IsSpotFresh: false, SpotQuotedAtUnixMilliseconds: now - 95_400 }),
    venue("bitstamp", { SpotPrice: 0, SpotQuotedAtUnixMilliseconds: null }),
  ];

  it("lists every spot venue with its headers, under the name of the spot index", () => {
    render(<SpotIndexTable health={health} now={now} />);
    const table = screen.getByRole("table", { name: i18next.t("markets.spotIndex") });

    expect(table).toHaveClass("desk-table", "market-table");
    expect(
      within(table)
        .getAllByRole("columnheader")
        .map((header) => header.textContent),
    ).toEqual([
      i18next.t("markets.venue"),
      i18next.t("markets.spot"),
      i18next.t("markets.gap"),
      i18next.t("markets.age"),
      i18next.t("markets.status"),
    ]);
    for (const provider of providersOf("spot")) {
      const link = within(table).getByRole("link", { name: provider.name });
      expect(link).toHaveAttribute("href", provider.website);
      expect(link).toHaveAttribute("target", "_blank");
      expect(link).toHaveAttribute("rel", "noreferrer");
      expect(link).toHaveClass("provider-name");
    }
  });

  it("shows the spot, the gap to the composite in basis points and the age of a venue that contributes", () => {
    render(<SpotIndexTable health={health} now={now} />);
    const table = screen.getByRole("table", { name: i18next.t("markets.spotIndex") });
    const row = bodyRowNamed(table, nameOf("binance"));
    const [, spot, gap, age, status] = cellsOf(row);

    expect(row).toHaveAttribute("data-state", "contributes");
    expect(spot?.textContent).toBe(formatters.price.format(60_030));
    expect(gap).toHaveTextContent(
      i18next.t("markets.basisPoints", { value: basisPoints.format(((60_030 - 60_010) / 60_010) * 10_000) }),
    );
    expect(gap).toHaveClass("pnl-gain");
    expect(gap).not.toHaveClass("pnl-loss");
    expect(age).toHaveTextContent(i18next.t("markets.seconds", { seconds: 2 }));
    expect(status?.querySelector(".state-badge")).toHaveClass("state-badge--positive");
    expect(status).toHaveTextContent(i18next.t("markets.spotState.contributes"));
    expect(status?.querySelector(".status-dot")).toHaveAttribute("aria-hidden", "true");
  });

  it("colours a venue below the composite as a loss and the venue on it as neither", () => {
    render(<SpotIndexTable health={health} now={now} />);
    const table = screen.getByRole("table", { name: i18next.t("markets.spotIndex") });

    const below = cellsOf(bodyRowNamed(table, nameOf("okx")))[2];
    expect(below).toHaveClass("pnl-loss");
    expect(below).not.toHaveClass("pnl-gain");

    const on = cellsOf(bodyRowNamed(table, nameOf("bybit")))[2];
    expect(on).toHaveTextContent(i18next.t("markets.basisPoints", { value: basisPoints.format(0) }));
    expect(on).not.toHaveClass("pnl-gain");
    expect(on).not.toHaveClass("pnl-loss");
  });

  it("marks a stale venue as a warning and a silent one with dashes", () => {
    render(<SpotIndexTable health={health} now={now} />);
    const table = screen.getByRole("table", { name: i18next.t("markets.spotIndex") });

    const stale = bodyRowNamed(table, nameOf("kraken"));
    expect(stale).toHaveAttribute("data-state", "stale");
    expect(cellsOf(stale)[3]).toHaveTextContent(i18next.t("markets.seconds", { seconds: 95 }));
    expect(cellsOf(stale)[4]?.querySelector(".state-badge")).toHaveClass("state-badge--warning");
    expect(cellsOf(stale)[4]).toHaveTextContent(i18next.t("markets.spotState.stale"));

    const silent = bodyRowNamed(table, nameOf("bitstamp"));
    const [, spot, gap, age, status] = cellsOf(silent);
    expect(silent).toHaveAttribute("data-state", "silent");
    expect(spot).toHaveTextContent("—");
    expect(gap).toHaveTextContent("—");
    expect(gap).toHaveClass("text-right");
    expect(gap).not.toHaveClass("pnl-gain");
    expect(gap).not.toHaveClass("pnl-loss");
    expect(age).toHaveTextContent("—");
    expect(status?.querySelector(".state-badge")).toHaveClass("state-badge--muted");
    expect(status).toHaveTextContent(i18next.t("markets.spotState.silent"));
  });

  it("closes with the composite spot and how many venues make it", () => {
    render(<SpotIndexTable health={health} now={now} />);
    const table = screen.getByRole("table", { name: i18next.t("markets.spotIndex") });
    const footer = table.querySelector("tfoot") as HTMLElement;
    const [label, price, contributors] = within(footer).getAllByRole("cell");

    expect(label).toHaveTextContent(i18next.t("markets.composite"));
    expect(price?.textContent).toBe(formatters.price.format(60_010));
    expect(contributors).toHaveTextContent(i18next.t("markets.contributors", { count: 3 }));
    expect(contributors).toHaveAttribute("colspan", "3");
  });

  it("says there is no composite spot when no venue is fresh", () => {
    render(<SpotIndexTable health={[venue("binance", { IsSpotFresh: false })]} now={now} />);
    const footer = screen
      .getByRole("table", { name: i18next.t("markets.spotIndex") })
      .querySelector("tfoot") as HTMLElement;
    const [, price, contributors] = within(footer).getAllByRole("cell");

    expect(price).toHaveTextContent("—");
    expect(contributors).toHaveTextContent(i18next.t("markets.noComposite"));
  });
});

describe("option quotes table", () => {
  const health = [
    venue("okx", { QuotedExpiries: 12 }),
    venue("bybit", { AreOptionsFresh: false, OptionsQuotedAtUnixMilliseconds: now - 300_000, QuotedExpiries: 5 }),
    venue("binance", { OptionsQuotedAtUnixMilliseconds: null, QuotedExpiries: 0 }),
  ];

  it("lists every listing venue under the name of the option quotes, with its headers", () => {
    render(<OptionQuotesTable health={health} now={now} />);
    const table = screen.getByRole("table", { name: i18next.t("markets.optionQuotes") });

    expect(table).toHaveClass("desk-table", "market-table");
    expect(
      within(table)
        .getAllByRole("columnheader")
        .map((header) => header.textContent),
    ).toEqual([
      i18next.t("markets.venue"),
      i18next.t("markets.quotedExpiries"),
      i18next.t("markets.age"),
      i18next.t("markets.status"),
    ]);
    expect(within(table).getAllByRole("row")).toHaveLength(providersOf("listings").length + 1);
  });

  it("shows how many expiries a venue quotes, since when, and whether its quotes are fresh, stale or missing", () => {
    render(<OptionQuotesTable health={health} now={now} />);
    const table = screen.getByRole("table", { name: i18next.t("markets.optionQuotes") });

    const fresh = bodyRowNamed(table, nameOf("okx"));
    expect(fresh).toHaveAttribute("data-state", "fresh");
    expect(cellsOf(fresh).map((cell) => cell.textContent)).toEqual([
      nameOf("okx"),
      "12",
      i18next.t("markets.seconds", { seconds: 11 }),
      i18next.t("markets.optionsState.fresh"),
    ]);
    expect(cellsOf(fresh)[3]?.querySelector(".state-badge")).toHaveClass("state-badge--positive");

    const stale = bodyRowNamed(table, nameOf("bybit"));
    expect(stale).toHaveAttribute("data-state", "stale");
    expect(cellsOf(stale)[2]).toHaveTextContent(i18next.t("markets.seconds", { seconds: 300 }));
    expect(cellsOf(stale)[3]?.querySelector(".state-badge")).toHaveClass("state-badge--warning");
    expect(cellsOf(stale)[3]).toHaveTextContent(i18next.t("markets.optionsState.stale"));

    const missing = bodyRowNamed(table, nameOf("binance"));
    expect(missing).toHaveAttribute("data-state", "none");
    expect(cellsOf(missing)[2]).toHaveTextContent("—");
    expect(cellsOf(missing)[3]?.querySelector(".state-badge")).toHaveClass("state-badge--muted");
    expect(cellsOf(missing)[3]).toHaveTextContent(i18next.t("markets.optionsState.none"));
  });
});
