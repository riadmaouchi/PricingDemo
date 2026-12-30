import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import { page, userEvent } from "vitest/browser";
import { PricingSheetView } from "../apps/cockpit/src/sheets/PricingSheetView";
import type { PricingSheet, SheetRow } from "../apps/cockpit/src/sheets/pricingSheet";

const row = (overrides: Partial<SheetRow> = {}): SheetRow => ({
  id: crypto.randomUUID(),
  underlyingSymbol: "BTC",
  expiryDate: "2099-12-25",
  strike: "60000",
  right: "Call",
  quantity: "1",
  side: "Buy",
  volatility: "",
  ...overrides,
});

const valuedAt = ({ Strike, Volatility }: Wire.PricingSheetRowMessage): Wire.PricingSheetValueMessage => ({
  Source: "Listed",
  Refusal: null,
  TheoreticalValue: Strike / 20,
  DeskFairValue: Volatility === null ? Strike / 20 : Strike * Volatility,
  Delta: 0.5,
  Gamma: 0.0001,
  Vega: 70,
  Theta: -90,
  BidPrice: Strike / 20 - 10,
  AskPrice: Strike / 20 + 10,
  ModelVolatility: 0.55,
  Forward: 60_100,
  DeskVolatility: Volatility ?? 0.55,
});

async function sheetOf(rows: SheetRow[]) {
  await page.viewport(1440, 760);
  const saved: PricingSheet[][] = [];
  const onCalculate = vi.fn();
  render(
    <QueryClientProvider client={new QueryClient()}>
      <div style={{ height: 700 }}>
        <PricingSheetView
          valueRows={async (asked) => asked.map(valuedAt)}
          store={{ read: async () => [{ name: "desk", rows }], save: async (sheets) => void saved.push(sheets) }}
          saveDelayInMilliseconds={0}
          onCalculate={onCalculate}
        />
      </div>
    </QueryClientProvider>,
  );
  await waitFor(() => expect(cell("Strike", 1)).toHaveValue(rows[0]?.strike ?? ""));
  return { saved, onCalculate };
}

const cell = (column: string, line: number) => screen.getByLabelText<HTMLInputElement>(`${column}, row ${line}`);
const columnOf = (column: string) =>
  screen.getAllByLabelText<HTMLInputElement>(new RegExp(`^${column}, row \\d+$`)).map((input) => input.value);

async function goTo(column: string, line: number) {
  await userEvent.click(cell(column, line).closest(".dsg-cell") as HTMLElement);
  await waitFor(() => expect(document.querySelector(".dsg-active-cell")).toBeInTheDocument());
}

function paste(data: Record<string, string>) {
  const clipboardData = new DataTransfer();
  for (const [type, text] of Object.entries(data)) {
    clipboardData.setData(type, text);
  }
  document.body.dispatchEvent(new ClipboardEvent("paste", { clipboardData, bubbles: true, cancelable: true }));
}

describe("the pricing sheet used as a spreadsheet", () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it("types over a cell, goes down with Enter and moves with the arrows, without a shortcut of the desk hearing it", async () => {
    const { saved } = await sheetOf([row(), row({ strike: "70000" })]);
    await goTo("Strike", 1);

    await userEvent.keyboard("61000{Enter}");
    await waitFor(() => expect(cell("Strike", 1)).toHaveValue("61000"));
    await userEvent.keyboard("{ArrowRight}p{Enter}");

    await waitFor(() => expect(columnOf("Right")).toContain("Put"));
    await waitFor(() => expect(saved.at(-1)?.[0]?.rows[0]?.strike).toBe("61000"));
  });

  it("pastes the cells Excel copied, its formatted copy left aside, adds the rows they need and undoes it at once", async () => {
    await sheetOf([row()]);
    await goTo("Underlying", 1);

    paste({
      "text/html": "<table><tr><td>never read</td></tr></table>",
      "text/plain": "eth\t12/25/2099\t3,000\tput\tsell\t10\t62.5\neth\t12/25/2099\t3,200\tcall\tbuy\t5\t\r\n",
    });

    await waitFor(() => expect(columnOf("Strike")).toEqual(["3000", "3200", ""]));
    expect(columnOf("Expiry").slice(0, 2)).toEqual(["2099-12-25", "2099-12-25"]);
    expect([columnOf("Right")[0], columnOf("Side")[0], columnOf("Quantity")[0], columnOf("Vol %")[0]]).toEqual([
      "Put",
      "Sell",
      "10",
      "62.5",
    ]);
    await waitFor(() => expect(screen.getByLabelText("Desk fair, row 1")).toHaveTextContent("1,875.00"));

    await userEvent.keyboard("{Control>}z{/Control}");
    await waitFor(() => expect(columnOf("Strike")).toEqual(["60000", ""]));
    await userEvent.keyboard("{Control>}y{/Control}");
    await waitFor(() => expect(columnOf("Strike")).toEqual(["3000", "3200", ""]));
  });

  it("fills the selected cells down and copies them as Excel reads them", async () => {
    await sheetOf([row({ volatility: "61.5" }), row(), row()]);
    await goTo("Quantity", 1);
    await userEvent.keyboard("{Shift>}{ArrowRight}{ArrowDown}{ArrowDown}{/Shift}");
    await userEvent.keyboard("{Control>}d{/Control}");
    await waitFor(() => expect(columnOf("Vol %").slice(0, 3)).toEqual(["61.5", "61.5", "61.5"]));

    const clipboardData = new DataTransfer();
    document.body.dispatchEvent(new ClipboardEvent("copy", { clipboardData, bubbles: true, cancelable: true }));
    await waitFor(() => expect(clipboardData.getData("text/plain")).toBe("1\t61.5\n1\t61.5\n1\t61.5"));
  });

  it("shows every typed cell and every price at 1440 pixels, and the total of the package", async () => {
    const { onCalculate } = await sheetOf([row(), row({ strike: "70000", side: "Sell", quantity: "2" })]);
    await waitFor(() => expect(screen.getByLabelText("Theta, row 1")).toHaveTextContent("-90.00"));
    const sheet = screen.getByRole("region", { name: "Pricing sheet" });
    const grid = sheet.querySelector(".dsg-container") as HTMLElement;

    await waitFor(() => expect(grid.scrollWidth).toBeLessThanOrEqual(grid.clientWidth + 1));
    const total = sheet.querySelector(".pricing-sheet-totals") as HTMLElement;
    expect(within(total).getByText("Premium").nextElementSibling).toHaveTextContent("-4,000.00");
    await userEvent.click(within(total).getByRole("button", { name: "Send the package to the ticket" }));
    expect(onCalculate.mock.calls[0]?.[0]).toHaveLength(2);
  });
});
