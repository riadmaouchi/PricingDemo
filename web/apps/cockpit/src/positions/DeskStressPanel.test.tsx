import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskStressMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { DeskStressPanel } from "./DeskStressPanel";

addCockpitViewMessages();

const formatters = formattersFor("fr");

const measured: DeskStressMessage = {
  MeasuredAtUnixMilliseconds: 1_800_000_000_000,
  SpotMovesInPercent: [-30, 0, 30],
  VolatilityMovesInPoints: [0, 25],
  Underlyings: [
    {
      UnderlyingSymbol: "BTC",
      ProfitAndLoss: [-1_000.4, 0, -4_000, -1_500, -300, -4_500],
      EstimatedExpiries: [],
      WorstMove: 5,
    },
    {
      UnderlyingSymbol: "ETH",
      ProfitAndLoss: [10, 0, 20, 30, 40, 50],
      EstimatedExpiries: ["2026-12-25", "9999-12-31"],
      WorstMove: null,
    },
  ],
  DeskProfitAndLoss: [-990.4, 0, -3_980, -1_470, -260, -4_450],
  WorstMove: 5,
};

function renderStress(describeDeskStress: () => Promise<DeskStressMessage>) {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={{ describeDeskStress } as unknown as QuoteRequestClient}>
        <DeskStressPanel />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
}

const worstLoss = (loss: number, spot: string, volatility: string) =>
  i18next.t("positions.stress.worst", { loss: formatters.amount.format(loss), spot, volatility });

describe("stress scenarios of the desk", () => {
  it("offers a hedge for one losing underlying at a time, never for the desk nor without a loss", async () => {
    renderStress(async () => measured);
    const offerFor = (underlying: string) =>
      screen.queryByRole("button", { name: i18next.t("positions.stress.hedges.propose", { underlying }) });
    fireEvent.click(await screen.findByRole("button", { name: "BTC" }));
    expect(offerFor("BTC")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "ETH" }));
    expect(offerFor("BTC")).toBeNull();
    expect(offerFor("ETH")).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: i18next.t("positions.stress.desk") }));
    expect(offerFor("BTC")).toBeNull();
  });

  it("shows the worst loss of the desk and every move of the market", async () => {
    renderStress(async () => measured);

    const table = await screen.findByRole("table", { name: i18next.t("positions.stress.grid") });
    expect(screen.getByRole("status").textContent).toBe(worstLoss(-4_450, `+${formatters.percent.format(0.3)}`, "+25"));
    expect(screen.getByRole("status")).toHaveAttribute("data-losing", "true");
    expect(
      within(table)
        .getAllByRole("columnheader")
        .map((header) => header.textContent),
    ).toEqual([formatters.percent.format(-0.3), formatters.percent.format(0), `+${formatters.percent.format(0.3)}`]);
    expect(
      within(table)
        .getAllByRole("rowheader")
        .map((header) => header.textContent),
    ).toEqual([
      i18next.t("positions.stress.volatilityMove", { move: "0" }),
      i18next.t("positions.stress.volatilityMove", { move: "+25" }),
    ]);
    const cells = [...table.querySelectorAll("tbody td")];
    expect(cells.map((cell) => cell.textContent)).toEqual(
      [-990, 0, -3_980, -1_470, -260, -4_450].map((value) => formatters.amount.format(value)),
    );
    expect(cells.map((cell) => cell.getAttribute("data-sign"))).toEqual([
      "negative",
      "flat",
      "negative",
      "negative",
      "negative",
      "negative",
    ]);
    expect(cells.map((cell) => cell.getAttribute("data-worst"))).toEqual([null, null, null, null, null, "true"]);
  });

  it("narrows to one underlying, which may lose nothing", async () => {
    renderStress(async () => measured);
    const scope = await screen.findByRole("group", { name: i18next.t("positions.stress.scope") });
    const choice = (name: string) => within(scope).getByRole("button", { name });
    expect(choice(i18next.t("positions.stress.desk"))).toHaveAttribute("aria-pressed", "true");

    fireEvent.click(choice("ETH"));

    expect(choice("ETH")).toHaveAttribute("aria-pressed", "true");
    expect(choice(i18next.t("positions.stress.desk"))).toHaveAttribute("aria-pressed", "false");
    expect(screen.getByRole("status")).toHaveTextContent(i18next.t("positions.stress.noLoss"));
    expect(screen.getByRole("status")).toHaveAttribute("data-losing", "false");
    expect(document.querySelector("[data-worst]")).toBeNull();
    expect(document.querySelectorAll('td[data-sign="positive"]')).toHaveLength(5);
  });

  it("tells which chains are only estimated, for the scope on screen", async () => {
    renderStress(async () => measured);
    const chains = `ETH ${formatters.expiry.format(new Date("2026-12-25T00:00:00Z"))}, ${i18next.t("positions.stress.hedge", { underlying: "ETH" })}`;
    const estimated = i18next.t("positions.stress.estimated", { chains });

    expect(await screen.findByText(estimated)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "BTC" }));

    expect(screen.queryByText(estimated)).toBeNull();
    expect(screen.getByRole("status").textContent).toBe(worstLoss(-4_500, `+${formatters.percent.format(0.3)}`, "+25"));
  });

  it("waits, then says when nothing is held", async () => {
    let answer: (stress: DeskStressMessage) => void = () => {};
    renderStress(() => new Promise((resolve) => (answer = resolve)));
    expect(screen.getByText(i18next.t("positions.stress.waiting"))).toBeInTheDocument();

    answer({ ...measured, Underlyings: [], DeskProfitAndLoss: [0, 0, 0, 0, 0, 0], WorstMove: null });

    expect(await screen.findByText(i18next.t("positions.stress.nothingHeld"))).toBeInTheDocument();
    expect(screen.queryByText(i18next.t("positions.stress.waiting"))).toBeNull();
    expect(screen.queryByRole("table")).toBeNull();
  });

  it("says when the scenarios cannot be read", async () => {
    renderStress(async () => {
      throw new Error("the hub is gone");
    });

    expect(await screen.findByText(i18next.t("positions.stress.unavailable"))).toBeInTheDocument();
  });
});
