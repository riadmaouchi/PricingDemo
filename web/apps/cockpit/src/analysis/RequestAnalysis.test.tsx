import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, describe, expect, it, vi } from "vitest";
import { RequestAnalysis } from "./RequestAnalysis";
import type { SettledRequest } from "./settledRequests";

const formatters = formattersFor("fr");
const spaced = (text: string) => text.replace(/\s+/g, " ").trim();
const price = (value: number) => spaced(formatters.price.format(value));
const percent = (value: number) => spaced(formatters.percent.format(value));

let nextId = 0;

function settled(clientId: string, underlyingSymbol: string, overrides: Partial<SettledRequest> = {}): SettledRequest {
  nextId += 1;
  return {
    requestId: `r${nextId}`,
    clientId,
    strategyName: "Call",
    underlyingSymbol,
    legs: [{ expiryDate: "2027-01-29" }],
    quantity: 2,
    settledAt: "2026-12-24T15:30:00Z",
    outcome: "Traded",
    markOuts: [{ horizonInMilliseconds: 60_000, deskMarkOutPerPackage: 5 }],
    ...overrides,
  };
}

const history = [
  settled("bay", "SPX", { quantity: 3, markOuts: [] }),
  settled("acme-capital", "BTC"),
  settled("acme-capital", "BTC", { outcome: "Expired", markOuts: [] }),
  settled("acme-capital", "ETH", {
    quantity: 1,
    markOuts: [{ horizonInMilliseconds: 1_000, deskMarkOutPerPackage: -40 }],
  }),
];

function answering(requests: readonly SettledRequest[], status = 200) {
  const asked = vi.fn(async (_path: string) => new Response(JSON.stringify(requests), { status }));
  vi.stubGlobal("fetch", asked);
  return asked;
}

function opened() {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <RequestAnalysis />
    </QueryClientProvider>,
  );
  fireEvent.click(screen.getByRole("button", { name: i18next.t("requestAnalysis.title") }));
}

const rowsShown = () =>
  within(screen.getByRole("table"))
    .getAllByRole("row")
    .slice(1)
    .map((row) =>
      within(row)
        .getAllByRole("cell")
        .map((cell) => spaced(cell.textContent ?? "")),
    );

const rowLevels = () =>
  within(screen.getByRole("table"))
    .getAllByRole("row")
    .slice(1)
    .map((row) => row.getAttribute("data-level"));

const choose = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });

describe("analysis of the settled requests", () => {
  beforeAll(async () => {
    await import("./RequestPivot");
  });
  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
  });

  it("asks for nothing until the trader opens it", () => {
    const asked = answering(history);
    render(
      <QueryClientProvider client={new QueryClient()}>
        <RequestAnalysis />
      </QueryClientProvider>,
    );

    expect(asked).not.toHaveBeenCalled();
    expect(screen.getAllByRole("button").map((toggle) => [toggle.textContent, toggle.ariaExpanded])).toEqual([
      [i18next.t("dayReport.title"), "false"],
      [i18next.t("requestAnalysis.title"), "false"],
      [i18next.t("clientProfits.title"), "false"],
    ]);
  });

  it("adds up the requests of each client then of each underlying, the most requested first", async () => {
    answering(history);
    opened();
    await screen.findByRole("table");

    expect(rowsShown()).toEqual([
      ["acme-cap", "3", "2", percent(2 / 3), "3", price(-30)],
      ["BTC", "2", "1", percent(1 / 2), "2", price(10)],
      ["ETH", "1", "1", percent(1), "1", price(-40)],
      ["bay", "1", "1", percent(1), "3", "—"],
      ["SPX", "1", "1", percent(1), "3", "—"],
    ]);
    expect(rowLevels()).toEqual(["0", "1", "1", "0", "1"]);
    expect(screen.getByRole("columnheader", { name: "Client › Sous-jacent" })).toBeInTheDocument();
    expect(screen.queryByText(i18next.t("requestAnalysis.empty"))).toBeNull();
    expect(screen.queryByRole("status")).toBeNull();
    const [btcMarkOut, ethMarkOut] = [price(10), price(-40)].map((amount) =>
      screen.getAllByRole("cell").find((cell) => spaced(cell.textContent ?? "") === amount),
    );
    expect(btcMarkOut?.className).not.toBe(ethMarkOut?.className);
  });

  it("groups by what the trader chooses, by one dimension when the second is the first", async () => {
    answering(history);
    opened();
    await screen.findByRole("table");

    choose(i18next.t("requestAnalysis.groupBy"), "underlying");
    expect(rowsShown().map(([name]) => name)).toEqual(["BTC", "SPX", "ETH"]);
    const second = screen.getByLabelText<HTMLSelectElement>(i18next.t("requestAnalysis.thenBy"));
    expect(second).toHaveValue("");
    expect([...second.options].map((option) => option.value)).toEqual(["", "client", "expiry", "strategy", "outcome"]);

    choose(i18next.t("requestAnalysis.groupBy"), "outcome");
    choose(i18next.t("requestAnalysis.thenBy"), "expiry");
    const expiry = formatters.expiry.format(new Date("2027-01-29T00:00:00Z"));
    expect(rowsShown().map(([name]) => name)).toEqual([
      i18next.t("requestAnalysis.outcomes.Traded"),
      expiry,
      i18next.t("requestAnalysis.outcomes.Expired"),
      expiry,
    ]);
  });

  it("sorts by the measure the trader clicks, then the other way round", async () => {
    answering(history);
    opened();
    await screen.findByRole("table");
    choose(i18next.t("requestAnalysis.groupBy"), "underlying");
    const byContracts = screen.getByRole("button", { name: i18next.t("requestAnalysis.measures.contracts") });
    const header = screen.getByRole("columnheader", { name: i18next.t("requestAnalysis.measures.contracts") });
    expect(header).toHaveAttribute("aria-sort", "none");

    fireEvent.click(byContracts);
    expect(rowsShown().map(([name]) => name)).toEqual(["SPX", "BTC", "ETH"]);
    expect(header).toHaveAttribute("aria-sort", "descending");

    fireEvent.click(byContracts);
    expect(rowsShown().map(([name]) => name)).toEqual(["ETH", "BTC", "SPX"]);
    expect(header).toHaveAttribute("aria-sort", "ascending");
  });

  it("reads the period the trader chooses", async () => {
    const asked = answering(history);
    opened();
    await screen.findByRole("table");

    choose(i18next.t("requestAnalysis.period"), "30");

    await waitFor(() => expect(asked).toHaveBeenCalledTimes(2));
    const days = asked.mock.calls.map(
      ([path]) =>
        (Date.now() - Date.parse(new URL(path, "https://desk").searchParams.get("settledFrom") ?? "")) / 86_400_000,
    );
    expect(days.map(Math.round)).toEqual([7, 30]);
  });

  it("opens the free exploration beside the table when the trader asks, and closes it", async () => {
    answering(history);
    opened();
    await screen.findByRole("table");
    const explore = screen.getByRole("button", { name: i18next.t("requestAnalysis.explore") });
    expect(screen.queryByTitle(i18next.t("requestAnalysis.exploration"))).toBeNull();

    fireEvent.click(explore);
    expect(explore).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByTitle(i18next.t("requestAnalysis.exploration"))).toBeInTheDocument();
    expect(screen.getByRole("table")).toBeInTheDocument();

    fireEvent.click(explore);
    expect(screen.queryByTitle(i18next.t("requestAnalysis.exploration"))).toBeNull();
  });

  it("says when nothing settled, when the history does not answer, and when it only counts the latest requests", async () => {
    answering([]);
    opened();
    expect(await screen.findByText(i18next.t("requestAnalysis.empty"))).toBeInTheDocument();
    expect(screen.getByText(i18next.t("requestAnalysis.emptyHint"))).toBeInTheDocument();
    expect(screen.queryByRole("table")).toBeNull();
    cleanup();

    answering([], 503);
    opened();
    expect(await screen.findByText(i18next.t("requestAnalysis.unavailable"))).toBeInTheDocument();
    expect(screen.getByText(i18next.t("requestAnalysis.unavailableHint"))).toBeInTheDocument();
    expect(screen.queryByText(i18next.t("requestAnalysis.empty"))).toBeNull();
    cleanup();

    answering(Array.from({ length: 500 }, () => settled("acme", "BTC")));
    opened();
    expect(await screen.findByText(i18next.t("requestAnalysis.onlyTheLatest", { count: 500 }))).toBeInTheDocument();
    cleanup();

    answering(Array.from({ length: 499 }, () => settled("acme", "BTC")));
    opened();
    await screen.findByRole("table");
    expect(screen.queryByText(i18next.t("requestAnalysis.onlyTheLatest", { count: 500 }))).toBeNull();
  });
});
