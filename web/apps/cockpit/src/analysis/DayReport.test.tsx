import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, describe, expect, it, vi } from "vitest";
import { DayReport } from "./DayReport";

const desk: DeskQuotingMessage = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  HaltedBy: null,
  Reason: null,
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "4500000", VegaPerVolatilityPoint: "0" }],
  NetVegaPerVolatilityPoint: "0",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "150000",
  AbsenceHaltAtUnixMilliseconds: null,
  LiftedHalts: [],
  LimitRaises: [],
  Hedges: [],
  WorstStressLoss: "0",
  MaximumStressLoss: "1000000",
  LargestExpiryVega: { UnderlyingSymbol: "ETH", ExpiryDate: "2027-01-29", VegaPerVolatilityPoint: "15000" },
  MaximumNetVegaPerExpiry: "150000",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100000",
  AwaitedHedges: null,
  PresentTraders: null,
  SignsAs: null,
};

const profit = {
  clientId: "ada",
  trades: 2,
  measuredTrades: 1,
  marginAtTrade: 120,
  marketMove: -20,
  tradedDollarDelta: 0,
};

const bitcoin = { underlyingSymbol: "BTC", result: 1500, optionsMeasured: 3, optionsNotMeasured: 1 };

type Answers = {
  results?: unknown[] | null;
  requests?: unknown[];
  profits?: unknown[];
  status?: number;
  desk?: object;
  hedgeResult?: string | null;
};

function shown({
  results = [bitcoin],
  requests = [],
  profits = [],
  status = 200,
  desk: overrides = {},
  hedgeResult = "-300",
}: Answers = {}) {
  const asked = vi.fn(async (path: string) => {
    if (path.includes("client-profits")) {
      return new Response(JSON.stringify(profits), { status });
    }
    if (path.includes("positions/result")) {
      return new Response(JSON.stringify(results), { status: results ? status : 502 });
    }
    return new Response(JSON.stringify(path.includes("request-history") ? requests : []), { status });
  });
  vi.stubGlobal("fetch", asked);
  const client = {
    describeDesk: async () => ({ ...desk, ...overrides }),
    describeValueAtRisk: () => Promise.reject(new Error("engine restarting")),
    describeHedgeResult: async () => ({ Result: hedgeResult, UnderlyingsNotMeasured: [] }),
  } as unknown as QuoteRequestClient;
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>
        <DayReport />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return asked;
}

async function figuresOf(section: "requests" | "result" | "hedges" | "risk" | "incidents") {
  const region = await screen.findByRole("region", { name: i18next.t(`dayReport.sections.${section}`) });
  return within(region)
    .getAllByRole("term")
    .map((term) => [term.textContent, (term.nextElementSibling?.textContent ?? "").replace(/\s/g, " ")]);
}

const line = (name: string) => i18next.t(`dayReport.lines.${name}`);

describe("DayReport", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("shows the requests, the result and the risk of the day, and what is not measured as such", async () => {
    shown({ requests: [{ outcome: "Traded" }, { outcome: "Rejected" }], profits: [profit] });

    expect(await figuresOf("requests")).toEqual([
      [line("settled"), "2"],
      [line("traded"), "1"],
      [line("hitRatio"), "50 %"],
    ]);
    expect(await figuresOf("result")).toEqual([
      [line("withHedges"), "1 200"],
      [line("sinceTheMorning"), "1 500"],
      [line("hedgeResult"), "-300"],
      [line("optionsMeasured"), "3 / 4"],
      [line("margin"), "120"],
      [line("marketMove"), "-20"],
      [line("measured"), "1 / 2"],
      [line("realized"), "0"],
    ]);
    const risk = await figuresOf("risk");
    expect(risk[0]).toEqual([i18next.t("riskStrip.delta", { underlying: "BTC" }), "4 500 000 / 5 000 000 (90 %)"]);
    expect(risk.map(([label]) => label)).toContainEqual(expect.stringMatching(/^Vega ETH du 29/));
    expect(risk.at(-1)).toEqual([line("valueAtRisk"), i18next.t("dayReport.unknown")]);
    expect(await figuresOf("incidents")).toEqual([
      [line("rejected"), "1"],
      [line("limitsClose"), "1"],
    ]);
  });

  it("names a desk that is halted, a quiet day and a day cut short", async () => {
    shown({
      requests: Array.from({ length: 500 }, () => ({ outcome: "Expired" })),
      desk: { IsHalted: true, HaltedAtUnixMilliseconds: Date.now() },
    });

    expect((await figuresOf("incidents")).map(([label]) => label)).toContain(line("halted"));
    expect(await figuresOf("result")).toContainEqual([line("margin"), i18next.t("dayReport.unknown")]);
    expect(screen.getByText(i18next.t("dayReport.truncated", { count: 500 }))).toBeInTheDocument();
  });

  it("tells when the desk was halted during the day, why, and who resumed it", async () => {
    const haltedAt = Date.now() - 600_000;
    shown({
      desk: {
        LiftedHalts: [
          {
            HaltedAtUnixMilliseconds: haltedAt,
            HaltedBy: "ada",
            Reason: "venue outage",
            LiftedAtUnixMilliseconds: haltedAt + 60_000,
            LiftedBy: "grace",
          },
        ],
      },
    });

    const [label, value] = (await figuresOf("incidents")).at(-1) ?? [];
    expect(label?.match(/\d{2}:\d{2}:\d{2}/g)).toHaveLength(2);
    for (const told of ["venue outage", "ada", "grace"]) {
      expect(value).toContain(told);
    }
  });

  it("still draws up the rest of the day when the result cannot be read", async () => {
    shown({ results: null, profits: [profit] });

    expect((await figuresOf("result")).slice(0, 5)).toEqual([
      [line("withHedges"), i18next.t("dayReport.unknown")],
      [line("sinceTheMorning"), i18next.t("dayReport.unknown")],
      [line("hedgeResult"), "-300"],
      [line("optionsMeasured"), i18next.t("dayReport.unknown")],
      [line("margin"), "120"],
    ]);
  });

  it("downloads what it shows and reads the day again when asked", async () => {
    const asked = shown();
    expect((await figuresOf("requests")).at(-1)).toEqual([line("hitRatio"), "—"]);
    const saved: Blob[] = [];
    vi.stubGlobal(
      "URL",
      Object.assign(URL, {
        createObjectURL: (blob: Blob) => {
          saved.push(blob);
          return "blob:report";
        },
        revokeObjectURL: vi.fn(),
      }),
    );
    const names: string[] = [];
    const click = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) {
      names.push(this.download);
    });

    fireEvent.click(screen.getByRole("button", { name: i18next.t("dayReport.download") }));
    const readOnce = asked.mock.calls.length;
    fireEvent.click(screen.getByRole("button", { name: i18next.t("dayReport.renew") }));

    expect(names).toEqual([expect.stringMatching(/^desk-report-\d{4}-\d{2}-\d{2}\.csv$/)]);
    expect(saved[0]?.size).toBeGreaterThan(100);
    await waitFor(() => expect(asked.mock.calls.length).toBe(2 * readOnce));
    click.mockRestore();
  });

  it("says when the report cannot be drawn up", async () => {
    shown({ status: 503 });

    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("dayReport.unavailable"));
  });
});
