import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import type { VolatilityTermStructure as Structure } from "./termStructure";
import { VolatilityTermStructure } from "./VolatilityTermStructure";

type Marks = Awaited<ReturnType<NonNullable<Parameters<typeof VolatilityTermStructure>[0]["readMarks"]>>>;

const marksOf = (expiryDate: string, atTheMoneyShift: number): Marks => ({
  ExpiryDate: expiryDate,
  AtTheMoneyShift: atTheMoneyShift,
  SkewShift: 0,
  Version: 1,
  Revisions: [],
});

function structureOf(
  read: () => Promise<Structure | null>,
  {
    expiries = [] as string[],
    shifts = {} as Record<string, number>,
    onOpenChain = undefined as ((chain: { underlyingSymbol: string; expiryDate: string }) => void) | undefined,
  } = {},
) {
  const readTermStructure = vi.fn(read);
  const readMarks = vi.fn(async (_: string, expiryDate: string) => marksOf(expiryDate, shifts[expiryDate] ?? 0));
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <VolatilityTermStructure
        underlyingSymbol="BTC"
        readTermStructure={readTermStructure}
        readExpiries={async () => expiries}
        readMarks={readMarks}
        onOpenChain={onOpenChain}
      />
    </QueryClientProvider>,
  );
  return readTermStructure;
}

const region = () =>
  screen.getByRole("region", { name: i18next.t("parametersView.termStructure.title", { underlying: "BTC" }) });

describe("term structure in the cockpit", () => {
  it("lists each expiry with its at-the-money volatility, risk reversal and butterfly in points, and draws the curve", async () => {
    const formatters = formattersFor("fr");
    const read = structureOf(async () => ({
      ComparedAtUnixMilliseconds: 0,
      Points: [
        { YearsToExpiry: 7 / 365, AtTheMoneyVolatility: 0.55, RiskReversal25Delta: -0.042, Butterfly25Delta: 0.012 },
        { YearsToExpiry: 30 / 365, AtTheMoneyVolatility: 0.5, RiskReversal25Delta: null, Butterfly25Delta: null },
      ],
    }));

    const rows = await waitFor(() => within(region()).getAllByRole("row").slice(1));
    expect(rows.map((row) => Array.from(row.children, (cell) => cell.textContent))).toEqual([
      [
        i18next.t("parametersView.termStructure.days", { count: 7 }),
        formatters.volatility.format(0.55),
        "—",
        "—",
        formatters.volatilityPoints.format(-4.2),
        formatters.volatilityPoints.format(1.2),
      ],
      [
        i18next.t("parametersView.termStructure.days", { count: 30 }),
        formatters.volatility.format(0.5),
        "—",
        "—",
        "—",
        "—",
      ],
    ]);
    expect(
      within(region()).getByRole("img", { name: i18next.t("parametersView.termStructure.curve") }),
    ).toBeInTheDocument();
    expect(read).toHaveBeenCalledWith("BTC");
  });

  it("says when no surface exists yet", async () => {
    structureOf(async () => null);

    expect(await within(region()).findByText(i18next.t("parametersView.termStructure.empty"))).toBeInTheDocument();
    expect(within(region()).queryByRole("table")).toBeNull();
  });

  it("names each expiry, sets the desk marks beside the market and opens the chain of an expiry", async () => {
    const formatters = formattersFor("fr");
    const comparedAt = Date.parse("2026-12-22T10:00:00Z");
    const years = (expiryDate: string) => (Date.parse(`${expiryDate}T08:00:00Z`) - comparedAt) / (365 * 86_400_000);
    const onOpenChain = vi.fn();
    structureOf(
      async () => ({
        ComparedAtUnixMilliseconds: comparedAt,
        Points: [
          {
            YearsToExpiry: years("2026-12-25"),
            AtTheMoneyVolatility: 0.55,
            RiskReversal25Delta: null,
            Butterfly25Delta: null,
          },
          {
            YearsToExpiry: years("2027-01-01"),
            AtTheMoneyVolatility: 0.5,
            RiskReversal25Delta: null,
            Butterfly25Delta: null,
          },
        ],
      }),
      { expiries: ["2026-12-25", "2027-01-01"], shifts: { "2027-01-01": 3 }, onOpenChain },
    );

    const marked = await waitFor(() => {
      const row = within(region()).getAllByRole("row")[2];
      expect(row?.children[2]?.textContent).toBe(formatters.volatilityPoints.format(3));
      return row as HTMLElement;
    });
    expect(marked.children[3]?.textContent).toBe(formatters.volatility.format(0.53));
    expect(marked).toHaveClass("term-structure-row--marked");
    const unmarked = within(region()).getAllByRole("row")[1] as HTMLElement;
    expect(unmarked.children[2]?.textContent).toBe(formatters.volatilityPoints.format(0));
    expect(unmarked.children[3]?.textContent).toBe("—");

    within(marked).getByRole("button").click();
    expect(onOpenChain).toHaveBeenCalledWith({ underlyingSymbol: "BTC", expiryDate: "2027-01-01" });
    expect(within(marked).getByRole("button").textContent).toContain(
      formatters.expiry.format(new Date("2027-01-01T00:00:00Z")),
    );
  });

  it("names the expiries without a link when the view cannot open a chain", async () => {
    const comparedAt = Date.parse("2026-12-22T10:00:00Z");
    structureOf(
      async () => ({
        ComparedAtUnixMilliseconds: comparedAt,
        Points: [
          {
            YearsToExpiry: (Date.parse("2026-12-25T08:00:00Z") - comparedAt) / (365 * 86_400_000),
            AtTheMoneyVolatility: 0.55,
            RiskReversal25Delta: null,
            Butterfly25Delta: null,
          },
        ],
      }),
      { expiries: ["2026-12-25"] },
    );

    await waitFor(() => expect(within(region()).getAllByRole("row")).toHaveLength(2));
    expect(within(region()).queryByRole("button")).toBeNull();
  });
});
