import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import type { DeskVolatilityMarks } from "../chains/pricingParameters";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { SettingsHistory } from "./SettingsHistory";

addCockpitViewMessages();

const parameters = "/api/pricing-parameters/underlying-pricing-parameters";
const revision = {
  version: 4,
  volatility: 0.55,
  riskFreeRate: 0.04,
  dividendYield: 0,
  forcesVolatility: true,
  forcesCarry: true,
  origin: "Trader",
  changedBy: "alice",
  changedAt: "2026-12-03T09:45:00Z",
  reason: "calm market",
};

const marksOf = (expiryDate: string, changedBy?: string): DeskVolatilityMarks => ({
  ExpiryDate: expiryDate,
  AtTheMoneyShift: 0,
  SkewShift: 0,
  Version: 1,
  Revisions: changedBy
    ? [
        {
          Version: 1,
          AtTheMoneyShift: 1.5,
          SkewShift: 0,
          ChangedBy: changedBy,
          ChangedAtUnixMilliseconds: Date.parse("2026-12-03T09:30:00Z"),
          Reason: null,
        },
      ]
    : [],
});

const everything: Record<string, unknown> = {
  "/api/instruments/underlyings?limit=100": ["ETH", "BTC"],
  "/api/instruments/underlyings/BTC/expiries": ["2026-12-25"],
  "/api/instruments/underlyings/ETH/expiries": [],
  [`${parameters}/BTC`]: { version: 4 },
  [`${parameters}/ETH`]: { version: 1 },
  [`${parameters}/BTC/revisions?count=10`]: [
    revision,
    { ...revision, version: 3, forcesVolatility: false, forcesCarry: false, reason: null },
  ],
  [`${parameters}/ETH/revisions?count=10`]: [],
};

function show(answers = everything, readMarks = async (_: string, expiry: string) => marksOf(expiry, "bob")) {
  vi.stubGlobal("fetch", async (path: string) =>
    path in answers ? Response.json(answers[path]) : new Response(null, { status: 502 }),
  );
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={queries}>
      <SettingsHistory underlyingSymbol="BTC" readMarks={readMarks} />
    </QueryClientProvider>,
  );
  return queries;
}

const without = (...paths: string[]) =>
  Object.fromEntries(Object.entries(everything).filter(([path]) => !paths.includes(path)));
const lines = () =>
  within(screen.getByRole("table"))
    .getAllByRole("row")
    .slice(1)
    .map((row) =>
      within(row)
        .getAllByRole("cell")
        .map((cell) => (cell.textContent ?? "").replace(/\s/g, " ")),
    );

describe("history of the settings", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("lists the changes of the parameters and of the marks of one underlying", async () => {
    const queries = show();

    await waitFor(() => expect(lines()).toHaveLength(3));
    expect(lines().map((line) => [line[1], line[2], line[4]])).toEqual([
      ["alice", "Paramètres", "calm market"],
      ["alice", "Paramètres", "—"],
      ["bob", expect.stringContaining("Marks du"), "—"],
    ]);
    expect(lines()[0]?.[3]).toContain(i18next.t("parametersView.forcedVolatility"));
    expect(lines()[0]?.[3]).toContain(i18next.t("parametersView.forcedCarry"));
    expect(lines()[1]?.[3]).not.toContain(i18next.t("parametersView.forcedCarry"));
    expect(lines()[2]?.[3]).toContain("1,5");
    await act(() => queries.invalidateQueries());
    expect(lines()).toHaveLength(3);
  });

  it("reads another underlying when it is chosen, and says when nothing was changed", async () => {
    show();
    await screen.findByRole("option", { name: "ETH" });

    fireEvent.change(screen.getByRole("combobox"), { target: { value: "ETH" } });

    expect(await screen.findByText(i18next.t("operations.history.none"))).toBeInTheDocument();
  });

  it("lists what it could read and says what is missing", async () => {
    show(without(`${parameters}/BTC`));

    expect(await screen.findByText(i18next.t("operations.history.withoutParameters"))).toBeInTheDocument();
    await waitFor(() => expect(lines()).toHaveLength(1));
  });

  it("says that the list is incomplete when the marks do not answer", async () => {
    show(everything, () => Promise.reject(new Error("engine restarting")));

    expect(await screen.findByText(i18next.t("operations.history.withoutMarks"))).toBeInTheDocument();
    await waitFor(() => expect(lines()).toHaveLength(2));
  });

  it("says when nothing can be read", async () => {
    show({});

    expect(await screen.findByText(i18next.t("operations.history.unavailable"))).toBeInTheDocument();
  });
});
